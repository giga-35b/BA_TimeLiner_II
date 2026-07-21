using BATL2.Core.Domain;

namespace BATL2.Core.Timeline;

public sealed class AutomaticCostTimelineBuilder
{
    public AutomaticCostTimeline Build(MissionPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);

        var activeEffects = new List<ActiveRecoveryEffect>();
        var directEffects = new List<(string StudentName, StudentCostMechanicEffect Effect)>();
        var descriptions = new List<string>();
        var boundarySources = new Dictionary<int, HashSet<string>>();
        var defeatEffects = StageMechanicRuntime.GetStudentDefeatEffects(plan);

        foreach (var student in plan.Students)
        {
            var recognition = StudentCostMechanicInterpreter.Recognize(student.MechanicsJson);
            if (!string.IsNullOrWhiteSpace(recognition.Error))
            {
                descriptions.Add($"{student.DisplayName}：{recognition.Error}");
                continue;
            }

            foreach (var effect in recognition.Effects)
            {
                if (effect.Effect == "direct_cost")
                {
                    directEffects.Add((student.DisplayName, effect));
                    continue;
                }

                if (effect.Activation == "always")
                {
                    activeEffects.Add(new ActiveRecoveryEffect(
                        student.Id,
                        student.DisplayName,
                        effect,
                        0,
                        plan.Duration.Value + 1));
                    continue;
                }

                foreach (var cast in ExCasts(plan, student))
                {
                    if (!MatchesExOption(effect, cast))
                    {
                        continue;
                    }

                    foreach (var interval in GetExEffectIntervals(plan, student, cast)
                                 .Where(interval => interval.EffectKind == SkillEffectKind.Buff && interval.End > interval.Start))
                    {
                        activeEffects.Add(new ActiveRecoveryEffect(
                            student.Id,
                            student.DisplayName,
                            effect,
                            interval.Start,
                            interval.End));
                        AddBoundarySource(boundarySources, interval.Start, $"{student.DisplayName} EX");
                        AddBoundarySource(boundarySources, interval.End, $"{student.DisplayName} EX结束");
                    }
                }
            }

            var description = StudentCostMechanicInterpreter.Describe(student.MechanicsJson);
            if (!string.IsNullOrWhiteSpace(description))
            {
                descriptions.Add($"{student.DisplayName}：{description.Replace("特殊机制：", string.Empty)}");
            }
        }

        var boundaryTicks = new HashSet<int> { 0, plan.InitialCostDelay.Value };
        foreach (var activeEffect in activeEffects)
        {
            boundaryTicks.Add(activeEffect.StartTick);
            boundaryTicks.Add(activeEffect.EndTick);
        }
        foreach (var defeatEffect in defeatEffects)
        {
            boundaryTicks.Add(defeatEffect.Time.Value);
            AddBoundarySource(boundarySources, defeatEffect.Time.Value, defeatEffect.DisplayName);
        }
        if (plan.InitialCostDelay.Value > 0)
        {
            AddBoundarySource(boundarySources, 0, "初始回费延迟");
        }
        AddBoundarySource(
            boundarySources,
            plan.InitialCostDelay.Value,
            BuildInitialRecoverySource(plan, activeEffects, plan.InitialCostDelay.Value));
        var checkpoints = boundaryTicks
            .Where(tick => tick >= 0 && tick <= plan.Duration.Value)
            .Order()
            .Select(tick => new CostCheckpoint(
                new TimeTick(tick),
                CalculateRecoveryPerSecond(plan, activeEffects, defeatEffects, tick),
                Guid.NewGuid().ToString("N"),
                boundarySources.TryGetValue(tick, out var sources)
                    ? string.Join(" + ", sources)
                    : "自动回费计算"))
            .ToArray();

        var directChanges = new List<DirectCostChange>();
        var directAmount = AggregateValues(directEffects.Select(item => item.Effect));
        if (Math.Abs(directAmount) > .0000001)
        {
            directChanges.Add(new DirectCostChange(
                plan.InitialCostDelay,
                directAmount,
                "自动计算：开场直接费用变化",
                Guid.NewGuid().ToString("N"),
                string.Join(
                    " + ",
                    directEffects
                        .Select(item => $"{item.StudentName}特殊机制")
                        .Distinct(StringComparer.Ordinal))));
        }

        return new AutomaticCostTimeline(checkpoints, directChanges, descriptions);
    }

    private static double CalculateRecoveryPerSecond(
        MissionPlan plan,
        IReadOnlyList<ActiveRecoveryEffect> activeEffects,
        IReadOnlyList<StageStudentDefeatEffect> defeatEffects,
        int tick)
    {
        if (tick < plan.InitialCostDelay.Value)
        {
            return 0;
        }

        var total = 0d;
        foreach (var student in plan.Students)
        {
            if (defeatEffects.Any(effect => effect.StudentId == student.Id && effect.Time.Value <= tick))
            {
                continue;
            }

            var applicable = activeEffects
                .Where(item =>
                    item.StartTick <= tick && tick < item.EndTick &&
                    (item.Effect.Target == "all_students" || item.SourceStudentId == student.Id))
                .Select(item => item.Effect)
                .ToArray();
            var flat = AggregateValues(applicable.Where(effect => effect.Operation == "flat"));
            var ratio = AggregateValues(applicable.Where(effect => effect.Operation == "ratio"));
            total += (700 + flat) * (1 + ratio);
        }

        return Math.Round(total, MidpointRounding.AwayFromZero) / 10000d;
    }

    private static double AggregateValues(IEnumerable<StudentCostMechanicEffect> effects)
    {
        var all = effects.ToArray();
        var sum = all.Where(effect => effect.Stacking != "max").Sum(effect => effect.Value);
        var maxima = all
            .Where(effect => effect.Stacking == "max")
            .GroupBy(effect => string.IsNullOrWhiteSpace(effect.StackGroup)
                ? $"{effect.Effect}:{effect.Operation}:{effect.Target}"
                : effect.StackGroup,
                StringComparer.Ordinal)
            .Sum(group => group.Max(effect => effect.Value));
        return sum + maxima;
    }

    private static string BuildInitialRecoverySource(
        MissionPlan plan,
        IReadOnlyList<ActiveRecoveryEffect> activeEffects,
        int tick)
    {
        var parts = new List<string> { $"{plan.Students.Count}个学生基础回费" };
        var alwaysEffects = activeEffects
            .Where(item => item.StartTick <= tick && tick < item.EndTick && item.StartTick == 0)
            .ToArray();
        if (alwaysEffects.Any(item => item.Effect.StackGroup == "global_recovery_halo"))
        {
            parts.Add("后排回费光环");
        }
        parts.AddRange(alwaysEffects
            .Where(item => item.Effect.StackGroup != "global_recovery_halo")
            .Select(item => $"{item.SourceDisplayName}特殊机制")
            .Distinct(StringComparer.Ordinal));
        return string.Join(" + ", parts);
    }

    private static void AddBoundarySource(
        IDictionary<int, HashSet<string>> sources,
        int tick,
        string source)
    {
        if (!sources.TryGetValue(tick, out var values))
        {
            values = new HashSet<string>(StringComparer.Ordinal);
            sources[tick] = values;
        }
        values.Add(source);
    }

    private static IEnumerable<SkillCast> ExCasts(MissionPlan plan, StudentSnapshot student) =>
        plan.SkillCasts.Where(cast => cast.StudentId == student.Id && cast.Kind == SkillKind.Ex);

    private static bool MatchesExOption(StudentCostMechanicEffect effect, SkillCast cast) =>
        string.IsNullOrWhiteSpace(effect.ExOptionId) ||
        string.Equals(effect.ExOptionId, cast.ExOptionId, StringComparison.OrdinalIgnoreCase);

    private static IEnumerable<(int Start, int End, SkillEffectKind EffectKind)> GetExEffectIntervals(
        MissionPlan plan,
        StudentSnapshot student,
        SkillCast cast)
    {
        foreach (var effect in StudentSkillEffectResolver.Resolve(student, cast))
        {
            var start = cast.CastTime.Value + effect.PreCast.Value;
            var end = Math.Min(plan.Duration.Value, start + effect.Duration.Value);
            yield return (start, end, effect.EffectKind);
        }
    }

    private sealed record ActiveRecoveryEffect(
        string SourceStudentId,
        string SourceDisplayName,
        StudentCostMechanicEffect Effect,
        int StartTick,
        int EndTick);
}

public sealed record AutomaticCostTimeline(
    IReadOnlyList<CostCheckpoint> CostCheckpoints,
    IReadOnlyList<DirectCostChange> DirectCostChanges,
    IReadOnlyList<string> Descriptions);
