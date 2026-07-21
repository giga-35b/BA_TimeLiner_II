using BATL2.Core.Domain;

namespace BATL2.Core.Timeline;

public sealed class CostTimelineCalculator
{
    public CostTimelineResult Calculate(MissionPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);

        var studentsById = plan.Students.ToDictionary(student => student.Id);
        var checkpointsByTick = plan.CostCheckpoints
            .GroupBy(checkpoint => checkpoint.Time.Value)
            .ToDictionary(group => group.Key, group => group.Last().RecoveryPerSecond);
        var directChangesByTick = plan.DirectCostChanges
            .GroupBy(change => change.Time.Value)
            .ToDictionary(group => group.Key, group => group.ToArray());
        var stageDirectChangesByTick = StageMechanicRuntime.GetDirectCostEffects(plan)
            .GroupBy(change => change.Time.Value)
            .ToDictionary(group => group.Key, group => group.ToArray());
        var recoveryEvaluation = RecoveryRateEvaluator.Create(plan);
        var exCostChanges = ExCostChangeRuntime.Create(plan);
        var exCastsByTick = plan.SkillCasts
            .Where(skill => skill.Kind == SkillKind.Ex)
            .GroupBy(skill => skill.CastTime.Value)
            .ToDictionary(group => group.Key, group => group.ToArray());

        var points = new List<CostPoint>(plan.Duration.Value + 1);
        var resolvedSkillCosts = new Dictionary<string, int>(StringComparer.Ordinal);
        var resolvedSkillCostDetails = new Dictionary<string, StudentExCostMechanicResolver.CostResolution>(StringComparer.Ordinal);
        var cost = 0d;
        var recoveryPerSecond = 0d;

        for (var tick = 0; tick <= plan.Duration.Value; tick++)
        {
            exCostChanges.ApplyEventsAt(tick);

            if (checkpointsByTick.TryGetValue(tick, out var checkpointRate))
            {
                recoveryPerSecond = checkpointRate;
            }

            if (directChangesByTick.TryGetValue(tick, out var directChanges))
            {
                cost += directChanges.Sum(change => change.Amount);
                cost = Math.Min(cost, plan.MaxCost);
            }

            if (stageDirectChangesByTick.TryGetValue(tick, out var stageDirectChanges))
            {
                cost += stageDirectChanges.Sum(change => change.Amount);
                cost = Math.Min(cost, plan.MaxCost);
            }

            if (exCastsByTick.TryGetValue(tick, out var casts))
            {
                foreach (var cast in casts)
                {
                    if (!studentsById.TryGetValue(cast.StudentId, out var student))
                    {
                        throw new InvalidOperationException($"Skill cast references unknown student '{cast.StudentId}'.");
                    }

                    var resolved = StudentExCostMechanicResolver.ResolveCost(plan, student, cast, cost, tick, exCostChanges);
                    var resolvedCost = resolved.FinalCost;
                    if (!string.IsNullOrWhiteSpace(cast.Id))
                    {
                        resolvedSkillCosts[cast.Id] = resolvedCost;
                        resolvedSkillCostDetails[cast.Id] = resolved;
                    }
                    cost -= resolvedCost;
                    exCostChanges.ConsumeForEx(student.Id);
                }
            }

            var effectiveRecoveryPerSecond = recoveryPerSecond + recoveryEvaluation.CalculateStageDeltaPerSecond(tick);
            points.Add(new CostPoint(new TimeTick(tick), cost, effectiveRecoveryPerSecond));

            if (tick >= plan.InitialCostDelay.Value)
            {
                cost += effectiveRecoveryPerSecond / TimeTick.TicksPerSecond;
                cost = Math.Min(cost, plan.MaxCost);
            }
        }

        return new CostTimelineResult(points, resolvedSkillCosts, resolvedSkillCostDetails);
    }
}
