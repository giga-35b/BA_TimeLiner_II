using BATL2.Core.Domain;

namespace BATL2.Core.TextAxis;

public enum TextAxisTriggerKind
{
    Unknown,
    Cost,
    CountdownTime,
    Immediate,
    Auto,
    AfterPrevious
}

public enum TextAxisTargetKind
{
    Default,
    Self,
    Student,
    MainEnemy,
    AllAllies,
    AllAlliesExceptSelf,
    Unknown
}

public sealed record TextAxisLocalAliasOverride(
    string Term,
    string StudentId,
    string ExOptionId = "");

public sealed record TextAxisTrigger(
    TextAxisTriggerKind Kind,
    double? Value,
    string Raw)
{
    public static TextAxisTrigger Unknown { get; } = new(TextAxisTriggerKind.Unknown, null, string.Empty);

    public string ToDisplay() =>
        Kind switch
        {
            TextAxisTriggerKind.Cost => $"{Value:0.###}c",
            TextAxisTriggerKind.CountdownTime => FormatCountdown(Value ?? 0),
            TextAxisTriggerKind.Immediate => "最速/即",
            TextAxisTriggerKind.Auto => "AUTO",
            TextAxisTriggerKind.AfterPrevious => $"上一个EX后{Value ?? 1.0:0.###}s",
            _ => "未识别"
        };

    private static string FormatCountdown(double seconds)
    {
        var clamped = Math.Max(0, seconds);
        var minutes = (int)(clamped / 60);
        var rest = clamped - minutes * 60;
        return $"{minutes}:{rest:00.###}";
    }
}

public sealed record TextAxisTarget(
    TextAxisTargetKind Kind,
    string? StudentId = null,
    string DisplayName = "",
    bool NeedsReview = false)
{
    public static TextAxisTarget Default { get; } = new(TextAxisTargetKind.Default, DisplayName: "默认目标");
}

public sealed record TextAxisParsedAction(
    int Sequence,
    int LineNumber,
    int OperationIndexInLine,
    string SourceLine,
    TextAxisTrigger Trigger,
    string StudentId,
    string StudentName,
    SkillKind SkillKind,
    string ExOptionId,
    string ExOptionLabel,
    int Repeat,
    TextAxisTarget Target,
    string Note,
    double Confidence,
    bool NeedsReview,
    bool? IsCopiedCard = null)
{
    public string SkillDisplay =>
        SkillKind == SkillKind.Ex
            ? string.IsNullOrWhiteSpace(ExOptionLabel) ? "EX" : ExOptionLabel
            : "NS";
}

public sealed record TextAxisParsedEvent(
    int Sequence,
    int LineNumber,
    string SourceLine,
    TextAxisTrigger Trigger,
    string Text,
    bool NeedsReview);

public sealed class TextAxisImportResult
{
    public List<TextAxisParsedAction> Actions { get; } = [];

    public List<TextAxisParsedEvent> Events { get; } = [];

    public List<string> Diagnostics { get; } = [];

    public string NormalizedText { get; set; } = string.Empty;

    public string RawModelResponse { get; set; } = string.Empty;

    public int ImportableSkillCount => Actions.Count(action => !action.NeedsReview && !string.IsNullOrWhiteSpace(action.StudentId));
}
