namespace BATL2.Core.Timeline;

/// <summary>
/// A temporary EX-card link created by another student's skill. It is independent
/// from the target student's regular card and is destroyed after its copied chain ends.
/// </summary>
public sealed record CopiedCard(
    string CreatedByStudentId,
    string TargetStudentId,
    int BaseCostReduction = 1)
{
    public int ResolveBaseCost(int targetBaseCost) =>
        Math.Max(0, targetBaseCost - Math.Max(0, BaseCostReduction));
}
