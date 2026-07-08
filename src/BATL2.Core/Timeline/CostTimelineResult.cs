namespace BATL2.Core.Timeline;

public sealed record CostTimelineResult(
    IReadOnlyList<CostPoint> Points,
    IReadOnlyDictionary<string, int>? ResolvedSkillCosts = null)
{
    public CostPoint AtOrBefore(double seconds)
    {
        var tick = Domain.TimeTick.FromSeconds(seconds);
        return Points.Last(point => point.Time.Value <= tick.Value);
    }

    public int? ResolvedCostFor(string? skillId) =>
        !string.IsNullOrWhiteSpace(skillId) &&
        ResolvedSkillCosts?.TryGetValue(skillId, out var cost) == true
            ? cost
            : null;
}
