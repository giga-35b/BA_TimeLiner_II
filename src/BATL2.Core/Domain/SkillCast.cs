namespace BATL2.Core.Domain;

public sealed record SkillCast(
    string StudentId,
    SkillKind Kind,
    TimeTick CastTime,
    UnitRef Target,
    int? CostOverride = null,
    SkillEffectKind? EffectKind = null,
    string Note = "",
    string Id = "",
    string ExOptionId = "",
    IReadOnlyList<UnitRef>? EffectTargets = null,
    bool? IsCopiedCard = null)
{
    public int ResolveCost(StudentSnapshot student) =>
        Kind == SkillKind.Ex ? CostOverride ?? student.ExCost : 0;
}
