using BATL2.Core.Domain;

namespace BATL2.Core.Timeline;

public sealed record DerivedTimelineInterval(
    TimeTick StartTime,
    TimeTick EndTime,
    DerivedIntervalKind Kind,
    UnitRef Target,
    string SourceId,
    string SourceDisplayName,
    string Label,
    SkillKind? SkillKind = null,
    string Note = "",
    string? SourceSkillId = null,
    string? SourceEventId = null);
