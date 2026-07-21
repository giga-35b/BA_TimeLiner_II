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
    bool? IsCopiedCard = null,
    bool IsCostManualOverride = false)
{
    public int ResolveTemplateCost(StudentSnapshot student)
    {
        if (Kind != SkillKind.Ex)
        {
            return 0;
        }

        var option = StudentSkillEffectResolver.ResolveExOption(student, ExOptionId);
        return option?.Cost ?? student.ExCost;
    }

    public int ResolveCost(StudentSnapshot student) =>
        Kind == SkillKind.Ex
            ? IsCostManualOverride && CostOverride.HasValue
                ? CostOverride.Value
                : ResolveTemplateCost(student)
            : 0;
}
