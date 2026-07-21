using System.Globalization;
using System.Text.Json;

namespace BATL2.Core.Domain;

public static class StudentCostMechanicInterpreter
{
    public static StudentCostMechanicRecognition Recognize(string? json)
    {
        var routed = StudentMechanicRuleRouter.Route(json);
        if (!string.IsNullOrWhiteSpace(routed.Error))
        {
            return new([], routed.Error);
        }

        var effects = new List<StudentCostMechanicEffect>();
        for (var index = 0; index < routed.GlobalCostRules.Count; index++)
        {
            var parameters = routed.GlobalCostRules[index].Parameters;
            if (!TryString(parameters, "effect", out var effect))
            {
                if (parameters.Count > 0)
                {
                    return new([], $"机制识别失败：rules[{index}].parameters 缺少 effect");
                }
                continue;
            }
            if (!TryString(parameters, "activation", out var activation) ||
                !TryString(parameters, "target", out var target) ||
                !TryString(parameters, "operation", out var operation) ||
                !TryNumber(parameters, "value", out var value))
            {
                return new([], $"机制识别失败：rules[{index}].parameters 缺少 activation、target、operation 或数值 value");
            }

            var stacking = TryString(parameters, "stacking", out var stackingValue) ? stackingValue : "sum";
            var stackGroup = TryString(parameters, "stack_group", out var groupValue) ? groupValue : string.Empty;
            var exOptionId = TryString(parameters, "ex_option_id", out var exOptionValue) ? exOptionValue : string.Empty;
            if (!IsSupported(effect, activation, target, operation, stacking))
            {
                return new([], $"机制识别失败：rules[{index}].parameters 包含暂不支持的参数组合");
            }

            effects.Add(new StudentCostMechanicEffect(
                effect,
                activation,
                target,
                operation,
                value,
                stacking,
                stackGroup,
                exOptionId));
        }

        return new(effects, string.Empty);
    }

    public static string Describe(string? json)
    {
        var routed = StudentMechanicRuleRouter.Route(json);
        if (!string.IsNullOrWhiteSpace(routed.Error))
        {
            return routed.Error;
        }
        var recognition = Recognize(json);
        if (!string.IsNullOrWhiteSpace(recognition.Error))
        {
            return recognition.Error;
        }
        var descriptions = recognition.Effects.Select(Describe)
            .Concat(routed.ExCardOrderCharacters.Select(character => $"特殊机制：EX牌序 / {character}（用于牌序模拟）"))
            .Concat(routed.ExCostRules.Select(DescribeExCostRule));
        return string.Join("\n", descriptions);
    }

    private static string DescribeExCostRule(StudentMechanicRule rule)
    {
        if (TryNumber(rule.Parameters, "ex_index", out var exIndex) &&
            TryNumber(rule.Parameters, "max_extra_cost", out var maxExtraCost))
        {
            return $"\u7279\u6B8A\u673A\u5236\uFF1AEX\u8D39\u7528 / EX {exIndex:0} \u6700\u591A\u989D\u5916\u6D88\u8017 {maxExtraCost:0} cost";
        }

        if (LooksLikeExCostChangeRule(rule.Parameters))
        {
            return "特殊机制：EX费用 / EX技能cost变更（减费 buff，按费用轴自动结算）";
        }

        if (!TryString(rule.Parameters, "character", out var character))
        {
            return "\u7279\u6B8A\u673A\u5236\uFF1AEX\u8D39\u7528 / \u673A\u5236\u8BC6\u522B\u5931\u8D25";
        }

        return DescribeExCostCharacter(character);
    }

    private static bool LooksLikeExCostChangeRule(IReadOnlyDictionary<string, JsonElement> parameters) =>
        parameters.ContainsKey("buff_category") ||
        parameters.ContainsKey("category") ||
        parameters.ContainsKey("target_selector") ||
        parameters.ContainsKey("effect_type") ||
        parameters.ContainsKey("trigger_type") ||
        parameters.TryGetValue("effect", out var effect) && effect.ValueKind == JsonValueKind.Object;

    private static string DescribeExCostCharacter(string character)
    {
        if (character is StudentSpecialMechanics.NagisaSwimsuit or "水渚")
        {
            return "特殊机制：EX费用 / 水渚：EX Buff期间，目标前排学生可费用超载，透支上限5cost";
        }

        return $"特殊机制：EX费用 / {character}（预留，暂未启用）";
    }

    private static string Describe(StudentCostMechanicEffect effect)
    {
        if (effect.Effect == "direct_cost")
        {
            return $"特殊机制：开场直接获得 {effect.Value:0.###} cost";
        }

        var activation = effect.Activation == "ex_buff" ? "EX Buff 生效期间" : "存活时";
        var target = effect.Target == "all_students" ? "全体学生" : "自身";
        var value = effect.Operation == "ratio"
            ? effect.Value.ToString("0.###%", CultureInfo.InvariantCulture)
            : effect.Value.ToString("+0.###;-0.###;0", CultureInfo.InvariantCulture);
        var stacking = effect.Stacking == "max" ? "（同组取最高，不叠加）" : string.Empty;
        var exOption = effect.Activation == "ex_buff" && !string.IsNullOrWhiteSpace(effect.ExOptionId)
            ? $"（{effect.ExOptionId}）"
            : string.Empty;
        return $"特殊机制：{activation}{exOption}，{target}回费率 {value}{stacking}";
    }

    private static bool IsSupported(string effect, string activation, string target, string operation, string stacking) =>
        effect switch
        {
            "recovery_rate" =>
                activation is "always" or "ex_buff" &&
                target is "self" or "all_students" &&
                operation is "flat" or "ratio" &&
                stacking is "sum" or "max",
            "direct_cost" =>
                activation == "battle_start" &&
                target == "self" &&
                operation == "flat" &&
                stacking is "sum" or "max",
            _ => false
        };

    private static bool TryString(
        IReadOnlyDictionary<string, JsonElement> parameters,
        string key,
        out string value)
    {
        if (parameters.TryGetValue(key, out var element) && element.ValueKind == JsonValueKind.String)
        {
            value = element.GetString()?.Trim().ToLowerInvariant() ?? string.Empty;
            return value.Length > 0;
        }
        value = string.Empty;
        return false;
    }

    private static bool TryNumber(
        IReadOnlyDictionary<string, JsonElement> parameters,
        string key,
        out double value)
    {
        if (parameters.TryGetValue(key, out var element) && element.TryGetDouble(out value) && double.IsFinite(value))
        {
            return true;
        }
        value = 0;
        return false;
    }
}

public sealed record StudentCostMechanicRecognition(
    IReadOnlyList<StudentCostMechanicEffect> Effects,
    string Error);

public sealed record StudentCostMechanicEffect(
    string Effect,
    string Activation,
    string Target,
    string Operation,
    double Value,
    string Stacking,
    string StackGroup,
    string ExOptionId = "");
