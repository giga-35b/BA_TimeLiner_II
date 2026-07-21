using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using BATL2.Core.Domain;
using BATL2.Core.TextAxis;

namespace BATL2.Desktop.Services;

public enum DeepSeekTextAxisProgressStage
{
    Submitting,
    WaitingForModel,
    ReceivingOutput
}

public sealed record DeepSeekTextAxisResponse(
    string SystemPrompt,
    string UserPrompt,
    string ModelOutput,
    string FinishReason);

public sealed record DeepSeekTextAxisPrompt(string SystemPrompt, string UserPrompt);

public sealed class DeepSeekTextAxisClient
{
    private static readonly Uri Endpoint = new("https://api.deepseek.com/chat/completions");
    private readonly HttpClient _httpClient;

    public DeepSeekTextAxisClient(HttpClient? httpClient = null)
    {
        _httpClient = httpClient ?? new HttpClient { Timeout = TimeSpan.FromMinutes(6) };
    }

    public async Task<DeepSeekTextAxisResponse> ParseAsync(
        string apiKey,
        string model,
        MissionPlan plan,
        string text,
        string preprocessHints = "",
        IProgress<DeepSeekTextAxisProgressStage>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(apiKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(model);

        var prompt = CreatePrompt(plan, text, preprocessHints);
        var systemPrompt = prompt.SystemPrompt;
        var userPrompt = prompt.UserPrompt;
        using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey.Trim());
        var body = new Dictionary<string, object?>
        {
            ["model"] = model,
            ["temperature"] = 0.1,
            ["max_tokens"] = 32768,
            ["thinking"] = new { type = "disabled" },
            ["response_format"] = new { type = "json_object" },
            ["stream"] = true,
            ["messages"] = new[]
            {
                new { role = "system", content = systemPrompt },
                new { role = "user", content = userPrompt }
            }
        };
        request.Content = new StringContent(
            JsonSerializer.Serialize(body),
            Encoding.UTF8,
            "application/json");

        progress?.Report(DeepSeekTextAxisProgressStage.Submitting);
        using var response = await _httpClient.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var responseText = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new InvalidOperationException($"DeepSeek 请求失败：{(int)response.StatusCode} {response.ReasonPhrase} {responseText}");
        }

        progress?.Report(DeepSeekTextAxisProgressStage.WaitingForModel);
        await using var responseStream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var reader = new StreamReader(responseStream);
        var (content, finishReason) = await ExtractStreamingContentAsync(reader, progress, cancellationToken);
        if (string.IsNullOrWhiteSpace(content))
        {
            throw new InvalidOperationException("DeepSeek 返回内容为空。");
        }

        return new DeepSeekTextAxisResponse(systemPrompt, userPrompt, content, finishReason);
    }

    public static DeepSeekTextAxisPrompt CreatePrompt(MissionPlan plan, string text, string preprocessHints = "") =>
        new(BuildSystemPrompt(), BuildUserPrompt(plan, text, preprocessHints));

    private static async Task<(string Content, string FinishReason)> ExtractStreamingContentAsync(
        StreamReader reader,
        IProgress<DeepSeekTextAxisProgressStage>? progress,
        CancellationToken cancellationToken)
    {
        var builder = new StringBuilder();
        var hasReportedOutput = false;
        var finishReason = string.Empty;
        while (await reader.ReadLineAsync(cancellationToken) is { } line)
        {
            if (!line.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var data = line["data:".Length..].Trim();
            if (data == "[DONE]")
            {
                break;
            }

            using var document = JsonDocument.Parse(data);
            var choice = document.RootElement.GetProperty("choices")[0];
            if (choice.TryGetProperty("finish_reason", out var finishReasonElement) &&
                finishReasonElement.ValueKind == JsonValueKind.String)
            {
                finishReason = finishReasonElement.GetString() ?? string.Empty;
            }
            if (!choice.TryGetProperty("delta", out var delta) ||
                !delta.TryGetProperty("content", out var contentElement))
            {
                continue;
            }

            var chunk = contentElement.GetString();
            if (string.IsNullOrEmpty(chunk))
            {
                continue;
            }

            if (!hasReportedOutput)
            {
                progress?.Report(DeepSeekTextAxisProgressStage.ReceivingOutput);
                hasReportedOutput = true;
            }

            builder.Append(chunk);
        }

        return (builder.ToString(), finishReason);
    }

    private static string BuildSystemPrompt() =>
        """
        你是《蔚蓝档案》作业文字轴解析器。你的任务是把非规范中文作业文本转成严格 JSON。
        只输出 json，不输出 Markdown 或解释。
        必须只使用用户提供的当前队伍学生，不要凭空添加学生。
        不确定别名、目标或触发器时，用 needs_user_confirm=true 标记。
        文本中“auto xxx”在本系统中等价于“最速 xxx”：表示费用允许后尽快按顺序释放。
        “最速/即”表示费用允许后立刻释放，不代表固定时间点。
        括号/方括号通常表示目标，例如 满[佳代子]、渚(局)。
        连字符不一定表示目标；如 渚-桃 通常表示连续释放两个技能，除非文本明确“给/对/向”。
        空格、中文/英文逗号、分号、连字符，以及行内再次出现的“auto/最速/即”都可能分隔连续技能操作。
        费用可以直接与简称相连，例如“3.1水渚”表示费用达到 3.1c 时释放“水渚”对应的技能；同一行后续的“4.9妃咲”是下一项独立操作。
        简称后的括号可能是技能目标，也可能是操作条件或备注；结合用户确认的简称映射和上下文判断，不要把整段括号并入简称。
        用户确认的简称映射及额外说明优先级高于你自行猜测的别名和断句。
        输出使用紧凑 JSON：根对象仅使用 a（技能动作组）、e（事件）、d（可选诊断）。
        待解析原文的每个非空行都有 L001、L002 等显式编号；l 必须复制该 L 编号的整数部分，不得按候选项重新计数。
        a 中每项：l=原文 L 编号，tr=触发器，o=同一触发条件下按顺序执行的技能数组。一行有多个独立触发条件时，拆成多个同 l 的 a 项。
        tr 使用字符串：c:9.9=费用触发，t:225.3=倒计时秒数，fast=最速/即，auto=AUTO，?=未知。
        原文中“满费/滿費”表示费用达到当前作战计划的 max_cost，tr 必须填 c:max_cost 的实际数值，不要固定填 c:10。
        时间必须换算为完整倒计时秒数，不能丢失分钟。示例：2:56=t:176；2:55:25 中最后一个冒号等价于小数点，表示 2:55.250=t:175.25；1:58:8 表示 1:58.800=t:118.8。
        o 中每项：s=学生id；k 仅NS时填 ns（省略即EX）；x 仅多EX时填 option_id；to 仅明确写出目标时填写；r 仅重复时填写；n 仅备注时填写；cp 仅明确表示本次使用复制牌/莉音复制出的超链接牌时填 true；q 仅确需用户确认时填 true。
        同一触发条件下连续释放多个技能时，第一项不填 p，第二项起填写 p=相对上一个技能的延迟秒数；没有更精确信息时统一填 1。例如“8c 美咲-蕾娜”应为同一个 a，tr="c:8"，o 中美咲无 p、蕾娜 p=1，不能拆成两个 c:8。
        to 使用 self、enemy、all、all_except_self、student:学生id 或 unknown:原文。没有明确目标时省略 to，由程序采用学生文件默认目标。
        不要输出 confidence，不要重复 source_line，不要输出空字符串、默认值或值为 false 的可选字段。
        e 中每项：l=非空原文行号，tr=同上，x=事件/备注文字，q=确需确认时才填 true。
        注释性内容、NS命中提示、装置出现/破坏、撤退等放入 e。
        """;

    private static string BuildUserPrompt(MissionPlan plan, string text, string preprocessHints)
    {
        var students = plan.Students.Select(student => new
        {
            id = student.Id,
            name = student.DisplayName,
            file_name = student.FileName,
            position = StudentMetadataLabels.ToLabel(student.Position),
            role = StudentMetadataLabels.ToLabel(student.Role),
            llm_hint = string.IsNullOrWhiteSpace(student.LlmHint) ? null : student.LlmHint.Trim(),
            ex_default_target = StudentMetadataLabels.ToLabel(student.ExDefaultTarget),
            ns_default_target = StudentMetadataLabels.ToLabel(student.NormalDefaultTarget),
            ex_cost = student.ExCost,
            ex_options = StudentSkillEffectResolver.GetExOptions(student).Count > 1
                ? StudentSkillEffectResolver.GetExOptions(student).Select(option => new
                {
                    option_id = option.OptionId,
                    label = option.Label,
                    cost = option.Cost,
                    default_target = option.DefaultTarget.ToString()
                })
                : []
        });

        var context = JsonSerializer.Serialize(new
        {
            battle_type = plan.IsUnrestrictedBattle ? "制约解除决战" : "一般战斗",
            duration_seconds = plan.Duration.TotalSeconds,
            max_cost = plan.MaxCost,
            students,
            output_schema = new
            {
                a = new[]
                {
                    new
                    {
                        l = 1,
                        tr = "c:9.9|t:225.3|fast|auto|?",
                        o = new object[]
                        {
                            new
                            {
                                s = "必须使用当前队伍中的id"
                            },
                            new
                            {
                                s = "后续连续技能的学生id",
                                cp = true,
                                p = 1
                            }
                        }
                    }
                },
                e = new[]
                {
                    new
                    {
                        l = 1,
                        tr = "?",
                        x = "事件或备注",
                        q = true
                    }
                },
                d = new[] { "可选诊断" }
            }
        }, new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        });

        var hintsSection = string.IsNullOrWhiteSpace(preprocessHints)
            ? string.Empty
            : $"\n\n本地预处理/用户确认信息（优先遵循；alias_mappings 中 meaning=ex 表示该词代表指定 EX，meaning=non_ex 表示不是 EX，meaning=segmentation_error 表示该处断句可能错误，meaning=custom 表示用户用 label/custom_text 解释了该词含义；additional_instructions 是用户给本次作业的额外说明）：\n{preprocessHints}";
        var numberedText = string.Join(
            "\n",
            TextAxisTextNormalizer.Normalize(text)
                .Split('\n')
                .Select(line => line.Trim())
                .Where(line => line.Length > 0)
                .Select((line, index) => $"L{index + 1:000}: {line}"));
        return $"当前作战计划上下文：\n{context}{hintsSection}\n\n待解析作业原文（l 必须复制行首 L 编号）：\n{numberedText}";
    }
}
