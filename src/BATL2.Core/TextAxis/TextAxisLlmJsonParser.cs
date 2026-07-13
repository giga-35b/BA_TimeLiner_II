using System.Text.Json;
using BATL2.Core.Domain;

namespace BATL2.Core.TextAxis;

public sealed partial class TextAxisLlmJsonParser
{
    private readonly MissionPlan _plan;

    public TextAxisLlmJsonParser(MissionPlan plan)
    {
        _plan = plan;
    }

    public bool TryParse(
        string json,
        out TextAxisImportResult result,
        out string error,
        string sourceText = "")
    {
        result = new TextAxisImportResult { RawModelResponse = json };
        error = string.Empty;

        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            var sequence = 0;
            var sourceLines = TextAxisTextNormalizer.Normalize(sourceText)
                .Split('\n')
                .Select(line => line.Trim())
                .Where(line => line.Length > 0)
                .ToArray();

            if (root.TryGetProperty("a", out var compactActions) && compactActions.ValueKind == JsonValueKind.Array)
            {
                ParseCompactActions(compactActions, sourceLines, result, ref sequence);
            }
            else if (root.TryGetProperty("actions", out var actions) && actions.ValueKind == JsonValueKind.Array)
            {
                var lineNumber = 0;
                var triggerOccurrenceByLine = new Dictionary<int, int>();
                foreach (var actionElement in actions.EnumerateArray())
                {
                    lineNumber++;
                    var reportedLineNumber = GetInt(actionElement, "line_number", lineNumber);
                    var sourceLine = GetString(actionElement, "source_line");
                    var trigger = ParseTrigger(actionElement.TryGetProperty("trigger", out var triggerElement) ? triggerElement : default);
                    trigger = TextAxisCountdownParser.CorrectFromSource(trigger, sourceLine);
                    if (trigger.Kind == TextAxisTriggerKind.Cost)
                    {
                        var triggerOccurrence = triggerOccurrenceByLine.GetValueOrDefault(reportedLineNumber);
                        triggerOccurrenceByLine[reportedLineNumber] = triggerOccurrence + 1;
                        trigger = CorrectFullCostFromSource(trigger, sourceLine, triggerOccurrence);
                    }
                    if (!actionElement.TryGetProperty("operations", out var operations) || operations.ValueKind != JsonValueKind.Array)
                    {
                        continue;
                    }

                    var operationIndex = 0;
                    foreach (var operation in operations.EnumerateArray())
                    {
                        var kind = GetString(operation, "kind").Equals("ns", StringComparison.OrdinalIgnoreCase)
                            ? SkillKind.Normal
                            : SkillKind.Ex;
                        var studentText = GetString(operation, "student_id");
                        var student = ResolveStudent(studentText) ?? ResolveStudent(GetString(operation, "student_name"));
                        var confidence = GetDouble(operation, "confidence", 0.8);
                        var needsReview = GetBool(operation, "needs_user_confirm", false);
                        if (student is null)
                        {
                            result.Diagnostics.Add($"LLM 返回了无法匹配的学生：{studentText}");
                            continue;
                        }
                        if (confidence <= 0 && IsExactStudentReference(student, studentText))
                        {
                            confidence = 0.86;
                        }

                        var exOptionId = kind == SkillKind.Ex ? GetString(operation, "ex_option") : string.Empty;
                        var exOptionLabel = ResolveExOptionLabel(student, exOptionId);
                        var target = ParseTarget(operation.TryGetProperty("target", out var targetElement) ? targetElement : default);
                        if (target.Kind != TextAxisTargetKind.Unknown &&
                            !RequiresExOptionReview(student, kind, exOptionId))
                        {
                            needsReview = false;
                        }
                        if (target.Kind == TextAxisTargetKind.Unknown)
                        {
                            needsReview = true;
                        }

                        var operationTrigger = operationIndex > 0
                            ? new TextAxisTrigger(TextAxisTriggerKind.AfterPrevious, 1.0, "p:1")
                            : trigger;
                        result.Actions.Add(new TextAxisParsedAction(
                            ++sequence,
                            reportedLineNumber,
                            operationIndex++,
                            sourceLine,
                            operationTrigger,
                            student.Id,
                            student.DisplayName,
                            kind,
                            exOptionId,
                            exOptionLabel,
                            Math.Clamp(GetInt(operation, "repeat", 1), 1, 9),
                            target,
                            GetString(operation, "note"),
                            Math.Clamp(confidence, 0, 1),
                            needsReview,
                            GetNullableBool(operation, "is_copied_card") ??
                            GetNullableBool(operation, "copied_card") ??
                            GetNullableBool(operation, "cp")));
                    }
                }
            }

            if (root.TryGetProperty("e", out var compactEvents) && compactEvents.ValueKind == JsonValueKind.Array)
            {
                ParseCompactEvents(compactEvents, sourceLines, result, ref sequence);
            }
            else if (root.TryGetProperty("events", out var events) && events.ValueKind == JsonValueKind.Array)
            {
                var lineNumber = result.Actions.Count;
                foreach (var eventElement in events.EnumerateArray())
                {
                    lineNumber++;
                    var reportedLineNumber = GetInt(eventElement, "line_number", lineNumber);
                    var trigger = ParseTrigger(eventElement.TryGetProperty("trigger", out var triggerElement) ? triggerElement : default);
                    var sourceLine = GetString(eventElement, "source_line");
                    trigger = TextAxisCountdownParser.CorrectFromSource(trigger, sourceLine);
                    result.Events.Add(new TextAxisParsedEvent(
                        ++sequence,
                        reportedLineNumber,
                        sourceLine,
                        trigger,
                        GetString(eventElement, "text"),
                        GetBool(eventElement, "needs_user_confirm", trigger.Kind != TextAxisTriggerKind.CountdownTime)));
                }
            }

            var hasDiagnostics = root.TryGetProperty("d", out var diagnostics) ||
                                 root.TryGetProperty("diagnostics", out diagnostics);
            if (hasDiagnostics && diagnostics.ValueKind == JsonValueKind.Array)
            {
                foreach (var diagnostic in diagnostics.EnumerateArray())
                {
                    if (diagnostic.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(diagnostic.GetString()))
                    {
                        result.Diagnostics.Add(diagnostic.GetString()!);
                    }
                }
            }

            if (result.Actions.Count == 0 && result.Events.Count == 0)
            {
                error = "LLM JSON 中没有 a/actions 或 e/events。";
                return false;
            }

            return true;
        }
        catch (JsonException ex)
        {
            error = ex.Message;
            return false;
        }
    }

    private void ParseCompactActions(
        JsonElement actions,
        IReadOnlyList<string> sourceLines,
        TextAxisImportResult result,
        ref int sequence)
    {
        var fallbackLineNumber = 0;
        var triggerOccurrenceByLine = new Dictionary<int, int>();
        foreach (var actionElement in actions.EnumerateArray())
        {
            fallbackLineNumber++;
            var lineNumber = GetInt(actionElement, "l", fallbackLineNumber);
            var sourceLine = ResolveSourceLine(sourceLines, lineNumber);
            var trigger = TextAxisCountdownParser.CorrectFromSource(
                ParseCompactTrigger(GetString(actionElement, "tr")),
                sourceLine);
            if (trigger.Kind == TextAxisTriggerKind.Cost)
            {
                var triggerOccurrence = triggerOccurrenceByLine.GetValueOrDefault(lineNumber);
                triggerOccurrenceByLine[lineNumber] = triggerOccurrence + 1;
                trigger = CorrectFullCostFromSource(trigger, sourceLine, triggerOccurrence);
            }
            if (!actionElement.TryGetProperty("o", out var operations) || operations.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            var operationIndex = 0;
            foreach (var operation in operations.EnumerateArray())
            {
                var studentId = GetString(operation, "s");
                var student = ResolveStudent(studentId);
                if (student is null)
                {
                    result.Diagnostics.Add($"LLM 返回了无法匹配的学生：{studentId}");
                    continue;
                }

                var kind = GetString(operation, "k").Equals("ns", StringComparison.OrdinalIgnoreCase)
                    ? SkillKind.Normal
                    : SkillKind.Ex;
                var exOptionId = kind == SkillKind.Ex ? GetString(operation, "x") : string.Empty;
                var target = ParseCompactTarget(GetString(operation, "to"));
                var needsReview = GetBool(operation, "q", false) ||
                                  target.Kind == TextAxisTargetKind.Unknown ||
                                  RequiresExOptionReview(student, kind, exOptionId);
                var previousDelay = GetNullableDouble(operation, "p");
                var operationTrigger = previousDelay is not null || operationIndex > 0
                    ? new TextAxisTrigger(
                        TextAxisTriggerKind.AfterPrevious,
                        Math.Clamp(previousDelay ?? 1.0, 0, 60),
                        $"p:{previousDelay ?? 1.0:0.###}")
                    : trigger;
                result.Actions.Add(new TextAxisParsedAction(
                    ++sequence,
                    lineNumber,
                    operationIndex++,
                    sourceLine,
                    operationTrigger,
                    student.Id,
                    student.DisplayName,
                    kind,
                    exOptionId,
                    ResolveExOptionLabel(student, exOptionId),
                    Math.Clamp(GetInt(operation, "r", 1), 1, 9),
                    target,
                    GetString(operation, "n"),
                    1,
                    needsReview,
                    GetNullableBool(operation, "cp")));
            }
        }
    }

    private void ParseCompactEvents(
        JsonElement events,
        IReadOnlyList<string> sourceLines,
        TextAxisImportResult result,
        ref int sequence)
    {
        var fallbackLineNumber = result.Actions.Count;
        foreach (var eventElement in events.EnumerateArray())
        {
            fallbackLineNumber++;
            var lineNumber = GetInt(eventElement, "l", fallbackLineNumber);
            var sourceLine = ResolveSourceLine(sourceLines, lineNumber);
            var trigger = TextAxisCountdownParser.CorrectFromSource(
                ParseCompactTrigger(GetString(eventElement, "tr")),
                sourceLine);
            result.Events.Add(new TextAxisParsedEvent(
                ++sequence,
                lineNumber,
                sourceLine,
                trigger,
                GetString(eventElement, "x"),
                GetBool(eventElement, "q", trigger.Kind != TextAxisTriggerKind.CountdownTime)));
        }
    }

    private static TextAxisTrigger ParseCompactTrigger(string value)
    {
        var trigger = value.Trim();
        if (trigger.StartsWith("c:", StringComparison.OrdinalIgnoreCase) &&
            TryParseCompactNumber(trigger[2..], out var cost))
        {
            return new TextAxisTrigger(TextAxisTriggerKind.Cost, cost, trigger);
        }
        if (trigger.StartsWith("t:", StringComparison.OrdinalIgnoreCase) &&
            TryParseCompactNumber(trigger[2..], out var countdown))
        {
            return new TextAxisTrigger(TextAxisTriggerKind.CountdownTime, countdown, trigger);
        }

        return trigger.ToLowerInvariant() switch
        {
            "fast" or "immediate" => new TextAxisTrigger(TextAxisTriggerKind.Immediate, null, trigger),
            "auto" => new TextAxisTrigger(TextAxisTriggerKind.Auto, null, trigger),
            _ when trigger.StartsWith("p:", StringComparison.OrdinalIgnoreCase) &&
                   TryParseCompactNumber(trigger[2..], out var delay) =>
                new TextAxisTrigger(TextAxisTriggerKind.AfterPrevious, Math.Clamp(delay, 0, 60), trigger),
            _ => TextAxisTrigger.Unknown
        };
    }

    private TextAxisTrigger CorrectFullCostFromSource(
        TextAxisTrigger trigger,
        string sourceLine,
        int triggerOccurrence)
    {
        if (trigger.Kind != TextAxisTriggerKind.Cost)
        {
            return trigger;
        }

        var markers = FullOrNumericCostRegex().Matches(sourceLine);
        if (triggerOccurrence < markers.Count && markers[triggerOccurrence].Groups["full"].Success)
        {
            return new TextAxisTrigger(TextAxisTriggerKind.Cost, _plan.MaxCost, trigger.Raw);
        }

        return trigger;
    }

    [System.Text.RegularExpressions.GeneratedRegex(
        @"(?<full>满费|滿費)|(?<numeric>\d{1,2}(?:\.\d+)?\s*(?:[cC]|费))")]
    private static partial System.Text.RegularExpressions.Regex FullOrNumericCostRegex();

    private TextAxisTarget ParseCompactTarget(string value)
    {
        var target = value.Trim();
        if (string.IsNullOrWhiteSpace(target) || target.Equals("default", StringComparison.OrdinalIgnoreCase))
        {
            return TextAxisTarget.Default;
        }
        if (target.StartsWith("student:", StringComparison.OrdinalIgnoreCase))
        {
            var studentId = target["student:".Length..];
            return ResolveStudent(studentId) is { } student
                ? new TextAxisTarget(TextAxisTargetKind.Student, student.Id, student.DisplayName)
                : new TextAxisTarget(TextAxisTargetKind.Unknown, DisplayName: studentId, NeedsReview: true);
        }
        if (target.StartsWith("unknown:", StringComparison.OrdinalIgnoreCase))
        {
            return new TextAxisTarget(
                TextAxisTargetKind.Unknown,
                DisplayName: target["unknown:".Length..],
                NeedsReview: true);
        }

        return target.ToLowerInvariant() switch
        {
            "self" => new TextAxisTarget(TextAxisTargetKind.Self, DisplayName: "自身"),
            "enemy" => new TextAxisTarget(TextAxisTargetKind.MainEnemy, DisplayName: "主敌人"),
            "all" => new TextAxisTarget(TextAxisTargetKind.AllAllies, DisplayName: "全体我方"),
            "all_except_self" => new TextAxisTarget(TextAxisTargetKind.AllAlliesExceptSelf, DisplayName: "除自身外全体我方"),
            _ => new TextAxisTarget(TextAxisTargetKind.Unknown, DisplayName: target, NeedsReview: true)
        };
    }

    private static bool TryParseCompactNumber(string value, out double number) =>
        double.TryParse(
            value,
            System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture,
            out number);

    private static string ResolveSourceLine(IReadOnlyList<string> sourceLines, int lineNumber) =>
        lineNumber > 0 && lineNumber <= sourceLines.Count ? sourceLines[lineNumber - 1] : string.Empty;

    private TextAxisTrigger ParseTrigger(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            return TextAxisTrigger.Unknown;
        }

        var type = GetString(element, "type").Trim().ToLowerInvariant();
        var raw = GetString(element, "raw");
        var value = GetNullableDouble(element, "value");
        return type switch
        {
            "cost" or "c" => new TextAxisTrigger(TextAxisTriggerKind.Cost, value, raw),
            "time" or "countdown" or "countdown_time" => new TextAxisTrigger(TextAxisTriggerKind.CountdownTime, value, raw),
            "immediate" or "fastest" or "即" or "最速" => new TextAxisTrigger(TextAxisTriggerKind.Immediate, value, raw),
            "auto" => new TextAxisTrigger(TextAxisTriggerKind.Auto, value, raw),
            _ => TextAxisTrigger.Unknown
        };
    }

    private TextAxisTarget ParseTarget(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            return TextAxisTarget.Default;
        }

        var type = GetString(element, "type").Trim().ToLowerInvariant();
        var studentId = GetString(element, "student_id");
        if (type is "unknown" or "未知" &&
            string.IsNullOrWhiteSpace(studentId) &&
            string.IsNullOrWhiteSpace(GetString(element, "text")))
        {
            return TextAxisTarget.Default;
        }

        return type switch
        {
            "" or "default" => TextAxisTarget.Default,
            "self" or "自身" => new TextAxisTarget(TextAxisTargetKind.Self, DisplayName: "自身"),
            "main_enemy" or "mainenemy" or "主敌人" => new TextAxisTarget(TextAxisTargetKind.MainEnemy, DisplayName: "主敌人"),
            "all_allies" or "allallies" or "全体我方" => new TextAxisTarget(TextAxisTargetKind.AllAllies, DisplayName: "全体我方"),
            "all_allies_except_self" or "allalliesexceptself" or "除自身外全体我方" => new TextAxisTarget(TextAxisTargetKind.AllAlliesExceptSelf, DisplayName: "除自身外全体我方"),
            "student" => ResolveStudent(studentId) is { } student
                ? new TextAxisTarget(TextAxisTargetKind.Student, student.Id, student.DisplayName)
                : new TextAxisTarget(TextAxisTargetKind.Unknown, DisplayName: studentId, NeedsReview: true),
            _ => new TextAxisTarget(TextAxisTargetKind.Unknown, DisplayName: GetString(element, "text"), NeedsReview: true)
        };
    }

    private static bool IsExactStudentReference(StudentSnapshot student, string text) =>
        string.Equals(student.Id, text, StringComparison.Ordinal) ||
        string.Equals(student.FileName, text, StringComparison.Ordinal) ||
        string.Equals(student.DisplayName, text, StringComparison.Ordinal);

    private static bool RequiresExOptionReview(StudentSnapshot student, SkillKind kind, string exOptionId) =>
        kind == SkillKind.Ex &&
        string.IsNullOrWhiteSpace(exOptionId) &&
        StudentSkillEffectResolver.GetExOptions(student).Count > 1;

    private StudentSnapshot? ResolveStudent(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var simple = TextAxisTextNormalizer.SimplifyName(text);
        return _plan.Students.FirstOrDefault(student =>
            string.Equals(student.Id, text, StringComparison.Ordinal) ||
            string.Equals(student.FileName, text, StringComparison.Ordinal) ||
            string.Equals(student.DisplayName, text, StringComparison.Ordinal) ||
            TextAxisTextNormalizer.SimplifyName(student.DisplayName) == simple ||
            TextAxisTextNormalizer.SimplifyName(student.FileName) == simple);
    }

    private static string ResolveExOptionLabel(StudentSnapshot student, string optionId)
    {
        if (string.IsNullOrWhiteSpace(optionId))
        {
            return string.Empty;
        }

        return StudentSkillEffectResolver.GetExOptions(student).FirstOrDefault(option => option.OptionId == optionId) is { } option
            ? option.Label
            : string.Empty;
    }

    private static string GetString(JsonElement element, string propertyName) =>
        element.ValueKind == JsonValueKind.Object &&
        element.TryGetProperty(propertyName, out var property) &&
        property.ValueKind != JsonValueKind.Null
            ? property.ToString()
            : string.Empty;

    private static int GetInt(JsonElement element, string propertyName, int fallback) =>
        element.ValueKind == JsonValueKind.Object &&
        element.TryGetProperty(propertyName, out var property) &&
        property.TryGetInt32(out var value)
            ? value
            : fallback;

    private static bool GetBool(JsonElement element, string propertyName, bool fallback) =>
        GetNullableBool(element, propertyName) ?? fallback;

    private static bool? GetNullableBool(JsonElement element, string propertyName) =>
        element.ValueKind == JsonValueKind.Object &&
        element.TryGetProperty(propertyName, out var property) &&
        property.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? property.GetBoolean()
            : null;

    private static double GetDouble(JsonElement element, string propertyName, double fallback) =>
        GetNullableDouble(element, propertyName) ?? fallback;

    private static double? GetNullableDouble(JsonElement element, string propertyName)
    {
        if (element.ValueKind != JsonValueKind.Object ||
            !element.TryGetProperty(propertyName, out var property))
        {
            return null;
        }

        if (property.ValueKind == JsonValueKind.Number && property.TryGetDouble(out var value))
        {
            return value;
        }

        return double.TryParse(property.ToString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : null;
    }
}
