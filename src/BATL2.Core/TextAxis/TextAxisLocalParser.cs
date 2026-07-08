using System.Text.RegularExpressions;
using BATL2.Core.Domain;

namespace BATL2.Core.TextAxis;

public sealed partial class TextAxisLocalParser
{
    private readonly MissionPlan _plan;
    private readonly Dictionary<string, StudentSnapshot> _studentsById;
    private readonly List<StudentAlias> _studentAliases;
    private readonly List<ExOptionAlias> _exOptionAliases;
    private readonly Dictionary<string, TextAxisLocalAliasOverride> _aliasOverrides;
    private int _sequence;

    public TextAxisLocalParser(
        MissionPlan plan,
        IEnumerable<TextAxisLocalAliasOverride>? aliasOverrides = null)
    {
        _plan = plan;
        _studentsById = plan.Students.ToDictionary(student => student.Id, StringComparer.Ordinal);
        _studentAliases = BuildStudentAliases(plan.Students).ToList();
        _exOptionAliases = BuildExOptionAliases(plan.Students).ToList();
        _aliasOverrides = (aliasOverrides ?? [])
            .Where(item => !string.IsNullOrWhiteSpace(item.Term) &&
                           !string.IsNullOrWhiteSpace(item.StudentId) &&
                           _studentsById.ContainsKey(item.StudentId))
            .GroupBy(item => TextAxisTextNormalizer.SimplifyName(item.Term), StringComparer.Ordinal)
            .Where(group => !string.IsNullOrWhiteSpace(group.Key))
            .ToDictionary(group => group.Key, group => group.Last(), StringComparer.Ordinal);
    }

    public TextAxisImportResult Parse(string text)
    {
        var result = new TextAxisImportResult
        {
            NormalizedText = TextAxisTextNormalizer.Normalize(text)
        };

        if (string.IsNullOrWhiteSpace(result.NormalizedText))
        {
            result.Diagnostics.Add("作业文本为空。");
            return result;
        }

        var lines = result.NormalizedText
            .Split('\n')
            .Select((line, index) => (Line: CleanLine(line), LineNumber: index + 1))
            .Where(item => !string.IsNullOrWhiteSpace(item.Line))
            .ToArray();

        foreach (var (line, lineNumber) in lines)
        {
            ParseLine(line, lineNumber, result);
        }

        if (result.Actions.Count == 0)
        {
            result.Diagnostics.Add("没有识别到可导入的技能动作；可以先检查学生列表、别名或作业格式。");
        }

        return result;
    }

    private void ParseLine(string line, int lineNumber, TextAxisImportResult result)
    {
        var working = line;
        var trigger = ExtractTrigger(ref working);
        var lineNote = ExtractLeadingParentheticalNotes(ref working);
        var tokens = SplitOperationTokens(working).ToArray();
        var operationIndex = 0;
        var activeTrigger = trigger;
        var matchedAnyAction = false;
        var unmatchedTokens = new List<string>();

        foreach (var rawToken in tokens)
        {
            var tokenText = rawToken.Trim();
            var tokenTrigger = activeTrigger;
            var triggerProbe = LeadingContinuationWordRegex().Replace(tokenText, string.Empty, 1).TrimStart();
            var inlineTrigger = ExtractTrigger(ref triggerProbe);
            var tokenOperationIndex = operationIndex;
            if (inlineTrigger.Kind != TextAxisTriggerKind.Unknown)
            {
                tokenText = triggerProbe;
                activeTrigger = inlineTrigger;
                tokenTrigger = activeTrigger;
                operationIndex = 0;
                tokenOperationIndex = operationIndex;
                if (string.IsNullOrWhiteSpace(tokenText))
                {
                    continue;
                }
            }

            if (TryParseActionToken(tokenText, line, lineNumber, tokenOperationIndex, tokenTrigger, lineNote, out var action))
            {
                result.Actions.Add(action);
                matchedAnyAction = true;
                operationIndex++;
            }
            else if (!IsIgnorableToken(rawToken))
            {
                unmatchedTokens.Add(rawToken);
            }
        }

        if (!matchedAnyAction)
        {
            if (!string.IsNullOrWhiteSpace(lineNote) || LooksLikeEventLine(line, trigger))
            {
                result.Events.Add(new TextAxisParsedEvent(
                    ++_sequence,
                    lineNumber,
                    line,
                    trigger,
                    string.Join(" ", new[] { lineNote, working }.Where(item => !string.IsNullOrWhiteSpace(item))).Trim(),
                    trigger.Kind != TextAxisTriggerKind.CountdownTime));
            }
        }
        else if (unmatchedTokens.Count > 0)
        {
            result.Diagnostics.Add($"第 {lineNumber} 行有未识别片段：{string.Join(" / ", unmatchedTokens)}");
        }
    }

    private bool TryParseActionToken(
        string rawToken,
        string sourceLine,
        int lineNumber,
        int operationIndex,
        TextAxisTrigger trigger,
        string lineNote,
        out TextAxisParsedAction action)
    {
        action = default!;
        var token = rawToken.Trim();
        if (string.IsNullOrWhiteSpace(token) || IsLikelyNoteToken(token))
        {
            return false;
        }

        var repeat = ExtractRepeat(ref token);
        var target = ExtractInlineTarget(ref token);
        var skillKind = ContainsNormalSkillMarker(token) ? SkillKind.Normal : SkillKind.Ex;

        var aliasOverride = ResolveAliasOverride(token);
        var overriddenStudent = aliasOverride is null
            ? null
            : _studentsById.GetValueOrDefault(aliasOverride.StudentId);
        var overriddenOption = overriddenStudent is null || string.IsNullOrWhiteSpace(aliasOverride?.ExOptionId)
            ? null
            : StudentSkillEffectResolver.GetExOptions(overriddenStudent)
                .FirstOrDefault(option => option.OptionId == aliasOverride.ExOptionId);
        var exOption = aliasOverride is null ? ResolveExOptionToken(token) : null;
        var student = overriddenStudent ?? exOption?.Student ?? ResolveStudentToken(token);
        var option = overriddenOption ?? exOption?.Option;
        var confidence = aliasOverride is null ? exOption?.Confidence ?? 0d : 1d;
        var needsReview = false;

        if (student is null)
        {
            var maybeStudent = ResolveStudentToken(RemoveSkillWords(token));
            student = maybeStudent;
            confidence = maybeStudent is null ? 0 : 0.58;
        }

        if (student is null)
        {
            return false;
        }

        if (confidence <= 0)
        {
            confidence = ScoreStudentToken(token, student);
        }

        needsReview = confidence < 0.72 || HasAmbiguousStudentToken(token, student);
        var resolvedTarget = target ?? TextAxisTarget.Default;
        if (target is { Kind: TextAxisTargetKind.Unknown })
        {
            needsReview = true;
        }

        action = new TextAxisParsedAction(
            ++_sequence,
            lineNumber,
            operationIndex,
            sourceLine,
            operationIndex > 0
                ? new TextAxisTrigger(TextAxisTriggerKind.AfterPrevious, 1.0, "p:1")
                : trigger,
            student.Id,
            student.DisplayName,
            skillKind,
            skillKind == SkillKind.Ex ? option?.OptionId ?? string.Empty : string.Empty,
            skillKind == SkillKind.Ex ? option?.Label ?? string.Empty : string.Empty,
            repeat,
            resolvedTarget,
            lineNote,
            Math.Clamp(confidence, 0, 1),
            needsReview);
        return true;
    }

    private TextAxisLocalAliasOverride? ResolveAliasOverride(string token)
    {
        var simple = TextAxisTextNormalizer.SimplifyName(RemoveSkillWords(token));
        return _aliasOverrides.GetValueOrDefault(simple);
    }

    private TextAxisTrigger ExtractTrigger(ref string line)
    {
        var trimmed = line.Trim();
        var fullCost = FullCostTriggerRegex().Match(trimmed);
        if (fullCost.Success)
        {
            line = trimmed[fullCost.Length..].Trim();
            return new TextAxisTrigger(TextAxisTriggerKind.Cost, _plan.MaxCost, fullCost.Value);
        }

        var auto = AutoTriggerRegex().Match(trimmed);
        if (auto.Success)
        {
            line = trimmed.Remove(auto.Index, auto.Length).Trim();
            return new TextAxisTrigger(TextAxisTriggerKind.Auto, null, auto.Value);
        }

        var immediate = ImmediateTriggerRegex().Match(trimmed);
        if (immediate.Success && immediate.Index <= 2)
        {
            line = trimmed.Remove(immediate.Index, immediate.Length).Trim();
            return new TextAxisTrigger(TextAxisTriggerKind.Immediate, null, immediate.Value);
        }

        if (TextAxisCountdownParser.TryParseLeading(trimmed, out var countdown, out var countdownLength))
        {
            var raw = trimmed[..countdownLength].Trim();
            line = trimmed[countdownLength..].Trim();
            return new TextAxisTrigger(
                TextAxisTriggerKind.CountdownTime,
                countdown,
                raw);
        }

        var dottedTime = DottedTimeTriggerRegex().Match(trimmed);
        if (dottedTime.Success)
        {
            line = trimmed[dottedTime.Length..].Trim();
            return new TextAxisTrigger(
                TextAxisTriggerKind.CountdownTime,
                ParseCountdown(dottedTime.Groups["min"].Value, dottedTime.Groups["sec"].Value, dottedTime.Groups["frac"].Value),
                dottedTime.Value);
        }

        var cost = CostTriggerRegex().Match(trimmed);
        if (cost.Success)
        {
            line = trimmed[cost.Length..].Trim();
            return new TextAxisTrigger(TextAxisTriggerKind.Cost, ParseDouble(cost.Groups["cost"].Value), cost.Value);
        }

        var bareCost = BareCostTriggerRegex().Match(trimmed);
        if (bareCost.Success && ParseDouble(bareCost.Groups["cost"].Value) <= Math.Max(22, _plan.MaxCost))
        {
            line = trimmed[bareCost.Length..].Trim();
            return new TextAxisTrigger(TextAxisTriggerKind.Cost, ParseDouble(bareCost.Groups["cost"].Value), bareCost.Value);
        }

        line = trimmed;
        return TextAxisTrigger.Unknown;
    }

    private static string CleanLine(string line)
    {
        var cleaned = line.Trim();
        cleaned = LeadingBulletRegex().Replace(cleaned, string.Empty).Trim();
        cleaned = cleaned.Trim('-', '―', '—', ' ');
        return cleaned;
    }

    private static IEnumerable<string> SplitOperationTokens(string text)
    {
        var content = text.Trim();
        if (string.IsNullOrWhiteSpace(content))
        {
            yield break;
        }

        foreach (var token in OperationSeparatorRegex().Split(content))
        {
            var trimmed = token.Trim();
            if (!string.IsNullOrWhiteSpace(trimmed))
            {
                yield return trimmed;
            }
        }
    }

    private string ExtractLeadingParentheticalNotes(ref string line)
    {
        var notes = new List<string>();
        while (true)
        {
            var match = LeadingParentheticalRegex().Match(line);
            if (!match.Success)
            {
                break;
            }

            notes.Add(match.Groups["note"].Value.Trim());
            line = line[match.Length..].Trim();
        }

        return string.Join("；", notes);
    }

    private TextAxisTarget? ExtractInlineTarget(ref string token)
    {
        var match = InlineTargetRegex().Match(token.Trim());
        if (!match.Success)
        {
            return null;
        }

        token = match.Groups["actor"].Value.Trim();
        var targetText = match.Groups["target"].Value.Trim();
        if (ResolveStudentToken(targetText) is { } targetStudent)
        {
            return new TextAxisTarget(
                TextAxisTargetKind.Student,
                targetStudent.Id,
                targetStudent.DisplayName,
                HasAmbiguousStudentToken(targetText, targetStudent));
        }

        return TextAxisTextNormalizer.SimplifyName(targetText) switch
        {
            "自身" or "自己" => new TextAxisTarget(TextAxisTargetKind.Self, DisplayName: "自身"),
            "主敌人" or "敌人" => new TextAxisTarget(TextAxisTargetKind.MainEnemy, DisplayName: "主敌人"),
            "全体我方" => new TextAxisTarget(TextAxisTargetKind.AllAllies, DisplayName: "全体我方"),
            "除自身外全体我方" => new TextAxisTarget(TextAxisTargetKind.AllAlliesExceptSelf, DisplayName: "除自身外全体我方"),
            _ => new TextAxisTarget(TextAxisTargetKind.Unknown, DisplayName: targetText, NeedsReview: true)
        };
    }

    private int ExtractRepeat(ref string token)
    {
        var repeat = 1;
        var match = RepeatRegex().Match(token);
        if (match.Success)
        {
            repeat = Math.Clamp((int)ParseDouble(match.Groups["count"].Value), 1, 9);
            token = RepeatRegex().Replace(token, string.Empty).Trim();
        }
        else if (token.Contains("两次", StringComparison.Ordinal))
        {
            repeat = 2;
            token = token.Replace("两次", string.Empty, StringComparison.Ordinal).Trim();
        }
        else if (token.Contains("二次", StringComparison.Ordinal))
        {
            repeat = 2;
            token = token.Replace("二次", string.Empty, StringComparison.Ordinal).Trim();
        }

        return repeat;
    }

    private ResolvedExOption? ResolveExOptionToken(string token)
    {
        var simple = TextAxisTextNormalizer.SimplifyName(RemoveSkillWords(token));
        if (string.IsNullOrWhiteSpace(simple))
        {
            return null;
        }

        var exact = _exOptionAliases
            .Where(alias => alias.SimpleAlias == simple)
            .OrderByDescending(alias => alias.Confidence)
            .ToList();
        if (exact.Count == 1)
        {
            return new ResolvedExOption(exact[0].Student, exact[0].Option, exact[0].Confidence);
        }

        foreach (var studentAlias in _studentAliases.OrderByDescending(alias => alias.SimpleAlias.Length))
        {
            if (!simple.StartsWith(studentAlias.SimpleAlias, StringComparison.Ordinal) || simple.Length <= studentAlias.SimpleAlias.Length)
            {
                continue;
            }

            var rest = simple[studentAlias.SimpleAlias.Length..];
            var option = _exOptionAliases.FirstOrDefault(alias =>
                alias.Student.Id == studentAlias.Student.Id &&
                alias.SimpleAlias == rest);
            if (option is not null)
            {
                return new ResolvedExOption(studentAlias.Student, option.Option, Math.Min(studentAlias.Confidence, option.Confidence));
            }
        }

        foreach (var optionAlias in _exOptionAliases.OrderByDescending(alias => alias.SimpleAlias.Length))
        {
            if (!simple.Contains(optionAlias.SimpleAlias, StringComparison.Ordinal))
            {
                continue;
            }

            var actorPart = simple.Replace(optionAlias.SimpleAlias, string.Empty, StringComparison.Ordinal);
            if (string.IsNullOrWhiteSpace(actorPart) || ResolveStudentToken(actorPart)?.Id == optionAlias.Student.Id)
            {
                return new ResolvedExOption(optionAlias.Student, optionAlias.Option, optionAlias.Confidence * 0.9);
            }
        }

        return null;
    }

    private StudentSnapshot? ResolveStudentToken(string token)
    {
        var simple = TextAxisTextNormalizer.SimplifyName(RemoveSkillWords(token));
        if (string.IsNullOrWhiteSpace(simple))
        {
            return null;
        }

        return _studentAliases
            .Where(alias => alias.SimpleAlias == simple || (simple.Length >= 2 && alias.SimpleAlias.Contains(simple, StringComparison.Ordinal)))
            .OrderByDescending(alias => alias.SimpleAlias == simple ? alias.Confidence + 0.2 : alias.Confidence)
            .ThenByDescending(alias => alias.SimpleAlias.Length)
            .Select(alias => alias.Student)
            .FirstOrDefault();
    }

    private double ScoreStudentToken(string token, StudentSnapshot student)
    {
        var simple = TextAxisTextNormalizer.SimplifyName(RemoveSkillWords(token));
        var aliases = _studentAliases.Where(alias => alias.Student.Id == student.Id).ToArray();
        if (aliases.Any(alias => alias.SimpleAlias == simple && alias.Confidence >= 0.95))
        {
            return 0.96;
        }

        if (aliases.Any(alias => alias.SimpleAlias == simple))
        {
            return 0.72;
        }

        return 0.6;
    }

    private bool HasAmbiguousStudentToken(string token, StudentSnapshot chosen)
    {
        var simple = TextAxisTextNormalizer.SimplifyName(RemoveSkillWords(token));
        if (string.IsNullOrWhiteSpace(simple))
        {
            return true;
        }

        return _studentAliases
            .Where(alias => alias.SimpleAlias == simple || (simple.Length >= 2 && alias.SimpleAlias.Contains(simple, StringComparison.Ordinal)))
            .Select(alias => alias.Student.Id)
            .Distinct(StringComparer.Ordinal)
            .Take(2)
            .Count() > 1;
    }

    private static IEnumerable<StudentAlias> BuildStudentAliases(IEnumerable<StudentSnapshot> students)
    {
        foreach (var student in students)
        {
            foreach (var alias in DistinctAliases(
                student.DisplayName,
                student.FileName,
                student.Id,
                TextAxisTextNormalizer.SimplifyName(student.DisplayName),
                FirstCharacterAlias(student.DisplayName),
                LastCharacterAlias(student.DisplayName)))
            {
                if (!string.IsNullOrWhiteSpace(alias))
                {
                    yield return new StudentAlias(
                        student,
                        TextAxisTextNormalizer.SimplifyName(alias),
                        alias.Length <= 1 ? 0.62 : 0.9);
                }
            }
        }
    }

    private static IEnumerable<ExOptionAlias> BuildExOptionAliases(IEnumerable<StudentSnapshot> students)
    {
        foreach (var student in students)
        {
            var options = StudentSkillEffectResolver.GetExOptions(student);
            if (options.Count <= 1)
            {
                continue;
            }

            foreach (var option in options)
            {
                foreach (var alias in DistinctAliases(option.Label, option.OptionId))
                {
                    var simple = TextAxisTextNormalizer.SimplifyName(alias);
                    if (!string.IsNullOrWhiteSpace(simple))
                    {
                        yield return new ExOptionAlias(student, option, simple, alias.Length <= 1 ? 0.65 : 0.9);
                    }
                }
            }
        }
    }

    private static IEnumerable<string> DistinctAliases(params string?[] aliases) =>
        aliases
            .Where(alias => !string.IsNullOrWhiteSpace(alias))
            .Select(alias => alias!.Trim())
            .Distinct(StringComparer.Ordinal);

    private static string FirstCharacterAlias(string name)
    {
        var simple = TextAxisTextNormalizer.SimplifyName(name);
        return string.IsNullOrWhiteSpace(simple) ? string.Empty : simple[..1];
    }

    private static string LastCharacterAlias(string name)
    {
        var simple = TextAxisTextNormalizer.SimplifyName(name);
        return string.IsNullOrWhiteSpace(simple) ? string.Empty : simple[^1..];
    }

    private static string RemoveSkillWords(string token) =>
        token
            .Replace("EX", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("ex", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("技能", string.Empty, StringComparison.Ordinal)
            .Replace("蓄力", "蓄", StringComparison.Ordinal)
            .Trim();

    private static bool ContainsNormalSkillMarker(string token) =>
        token.Contains("ns", StringComparison.OrdinalIgnoreCase) ||
        token.Contains("NS", StringComparison.Ordinal);

    private static bool IsLikelyNoteToken(string token)
    {
        var simple = TextAxisTextNormalizer.SimplifyName(token);
        return simple.Contains("普通攻击", StringComparison.Ordinal) ||
               simple.Contains("确认", StringComparison.Ordinal) ||
               simple.Contains("装置", StringComparison.Ordinal) ||
               simple.Contains("撤退", StringComparison.Ordinal) ||
               simple.Contains("结束", StringComparison.Ordinal) ||
               simple.Contains("换弹", StringComparison.Ordinal) ||
               simple.Contains("ns中", StringComparison.Ordinal);
    }

    private static bool IsIgnorableToken(string token) =>
        string.IsNullOrWhiteSpace(token) || token is " " or ",";

    private static bool LooksLikeEventLine(string line, TextAxisTrigger trigger) =>
        trigger.Kind == TextAxisTriggerKind.CountdownTime ||
        line.Contains("ns中", StringComparison.OrdinalIgnoreCase) ||
        line.Contains("NS中", StringComparison.Ordinal) ||
        IsLikelyNoteToken(line) ||
        line.Contains("出现", StringComparison.Ordinal) ||
        line.Contains("破坏", StringComparison.Ordinal) ||
        line.Contains("撤退", StringComparison.Ordinal);

    private static double ParseCountdown(string minutes, string seconds, string fraction)
    {
        var value = ParseDouble(minutes) * 60 + ParseDouble(seconds);
        if (!string.IsNullOrWhiteSpace(fraction))
        {
            value += ParseDouble("0." + fraction.PadRight(3, '0')[..3]);
        }

        return value;
    }

    private static double ParseDouble(string text) =>
        double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var value)
            ? value
            : 0;

    private sealed record StudentAlias(StudentSnapshot Student, string SimpleAlias, double Confidence);

    private sealed record ExOptionAlias(StudentSnapshot Student, StudentExOption Option, string SimpleAlias, double Confidence);

    private sealed record ResolvedExOption(StudentSnapshot Student, StudentExOption Option, double Confidence);

    [GeneratedRegex(@"^\s*(?:[■#*]+|\d+、|\d+[.．](?!\d)|P\d+|p\d+)\s*")]
    private static partial Regex LeadingBulletRegex();

    [GeneratedRegex(@"(?i)\bauto\b|AUTO")]
    private static partial Regex AutoTriggerRegex();

    [GeneratedRegex(@"最速|即")]
    private static partial Regex ImmediateTriggerRegex();

    [GeneratedRegex(@"^\s*(?<min>\d{1,2})\.(?<sec>\d{2})(?:\.(?<frac>\d{1,3}))?(?!\s*[cC费])")]
    private static partial Regex DottedTimeTriggerRegex();

    [GeneratedRegex(@"^\s*(?<cost>\d{1,2}(?:\.\d+)?)\s*(?:[cC]|费)")]
    private static partial Regex CostTriggerRegex();

    [GeneratedRegex(@"^\s*(?:满费|滿費)")]
    private static partial Regex FullCostTriggerRegex();

    [GeneratedRegex(@"^\s*(?<cost>\d{1,2}(?:\.\d)?)\s+(?=\S)")]
    private static partial Regex BareCostTriggerRegex();

    [GeneratedRegex(@"[\s,;]+|(?<=\S)[-+](?=\S)")]
    private static partial Regex OperationSeparatorRegex();

    [GeneratedRegex(@"^(?:再|后|後)")]
    private static partial Regex LeadingContinuationWordRegex();

    [GeneratedRegex(@"^\((?<note>[^)]{1,40})\)\s*")]
    private static partial Regex LeadingParentheticalRegex();

    [GeneratedRegex(@"^(?<actor>[^\[\(]+)[\[\(](?<target>[^\]\)]+)[\]\)]$")]
    private static partial Regex InlineTargetRegex();

    [GeneratedRegex(@"(?:\*|x|X)(?<count>\d+)")]
    private static partial Regex RepeatRegex();
}
