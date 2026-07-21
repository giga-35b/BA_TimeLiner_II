using BATL2.Core.Domain;

namespace BATL2.Core.Timeline;

public sealed class RecoveryRateEvaluation
{
    private readonly MissionPlan _plan;
    private readonly IReadOnlyList<ActiveStudentRecoveryEffect> _studentEffects;
    private readonly IReadOnlyList<StageRecoveryEffect> _stageEffects;
    private readonly IReadOnlyList<StageStudentDefeatEffect> _defeatEffects;

    internal RecoveryRateEvaluation(
        MissionPlan plan,
        IReadOnlyList<ActiveStudentRecoveryEffect> studentEffects,
        IReadOnlyList<StageRecoveryEffect> stageEffects,
        IReadOnlyList<StageStudentDefeatEffect> defeatEffects,
        IReadOnlySet<int> studentBoundaryTicks)
    {
        _plan = plan;
        _studentEffects = studentEffects;
        _stageEffects = stageEffects;
        _defeatEffects = defeatEffects;
        StudentBoundaryTicks = studentBoundaryTicks;
    }

    public IReadOnlySet<int> StudentBoundaryTicks { get; }

    public double CalculateBaseRecoveryPerSecond(int tick) =>
        CalculateRecoveryPerSecond(tick, includeStageEffects: false);

    public double CalculateEffectiveRecoveryPerSecond(int tick) =>
        CalculateRecoveryPerSecond(tick, includeStageEffects: true);

    public double CalculateStageDeltaPerSecond(int tick) =>
        CalculateRecoveryPerSecond(tick, includeStageEffects: true, includeDefeats: true) -
        CalculateRecoveryPerSecond(tick, includeStageEffects: false, includeDefeats: false);

    private double CalculateRecoveryPerSecond(int tick, bool includeStageEffects, bool includeDefeats = true)
    {
        if (tick < _plan.InitialCostDelay.Value)
        {
            return 0;
        }

        var total = 0d;
        foreach (var student in _plan.Students)
        {
            if (includeDefeats && IsDefeated(student.Id, tick))
            {
                continue;
            }

            var applicable = _studentEffects
                .Where(item =>
                    item.StartTick <= tick && tick < item.EndTick &&
                    (item.Effect.Target == "all_students" || item.SourceStudentId == student.Id))
                .Select(item => item.Effect)
                .ToArray();
            var flat = AggregateValues(applicable.Where(effect => effect.Operation == "flat"));
            var ratio = AggregateValues(applicable.Where(effect => effect.Operation == "ratio"));
            if (includeStageEffects)
            {
                var stageApplicable = _stageEffects.Where(effect =>
                    effect.StartTime.Value <= tick && tick < effect.EndTime.Value &&
                    TargetsStudent(effect.Target, student));
                flat += stageApplicable.Sum(effect => effect.Flat);
                ratio += stageApplicable.Sum(effect => effect.Ratio);
            }

            total += (700 + flat) * (1 + ratio);
        }

        return Math.Round(total, MidpointRounding.AwayFromZero) / 10000d;
    }

    private bool IsDefeated(string studentId, int tick) =>
        _defeatEffects.Any(effect => effect.StudentId == studentId && effect.Time.Value <= tick);

    private static bool TargetsStudent(string target, StudentSnapshot student) => target switch
    {
        "all_allies" or "all_students" => true,
        "all_striker_allies" or "all_frontline_allies" => student.Position == StudentPositionKind.Striker,
        "all_special_allies" or "all_backline_allies" => student.Position == StudentPositionKind.Special,
        _ => false
    };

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
}

public static class RecoveryRateEvaluator
{
    public static RecoveryRateEvaluation Create(MissionPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var activeEffects = new List<ActiveStudentRecoveryEffect>();
        foreach (var student in plan.Students)
        {
            var recognition = StudentCostMechanicInterpreter.Recognize(student.MechanicsJson);
            if (!string.IsNullOrWhiteSpace(recognition.Error))
            {
                continue;
            }

            foreach (var effect in recognition.Effects.Where(effect => effect.Effect == "recovery_rate"))
            {
                if (effect.Activation == "always")
                {
                    activeEffects.Add(new ActiveStudentRecoveryEffect(student.Id, effect, 0, plan.Duration.Value + 1));
                    continue;
                }

                foreach (var cast in plan.SkillCasts.Where(cast => cast.StudentId == student.Id && cast.Kind == SkillKind.Ex))
                {
                    if (!MatchesExOption(effect, cast))
                    {
                        continue;
                    }

                    foreach (var interval in GetExEffectIntervals(plan, student, cast)
                                 .Where(interval => interval.EffectKind == SkillEffectKind.Buff && interval.End > interval.Start))
                    {
                        activeEffects.Add(new ActiveStudentRecoveryEffect(student.Id, effect, interval.Start, interval.End));
                    }
                }
            }
        }

        var defeatEffects = StageMechanicRuntime.GetStudentDefeatEffects(plan);
        var boundaries = new HashSet<int> { 0, plan.InitialCostDelay.Value };
        foreach (var effect in activeEffects)
        {
            boundaries.Add(effect.StartTick);
            boundaries.Add(effect.EndTick);
        }
        foreach (var effect in defeatEffects)
        {
            boundaries.Add(effect.Time.Value);
        }

        return new RecoveryRateEvaluation(
            plan,
            activeEffects,
            StageMechanicRuntime.GetRecoveryEffects(plan),
            defeatEffects,
            boundaries);
    }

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

    private static bool MatchesExOption(StudentCostMechanicEffect effect, SkillCast cast) =>
        string.IsNullOrWhiteSpace(effect.ExOptionId) ||
        string.Equals(effect.ExOptionId, cast.ExOptionId, StringComparison.OrdinalIgnoreCase);
}

internal sealed record ActiveStudentRecoveryEffect(
    string SourceStudentId,
    StudentCostMechanicEffect Effect,
    int StartTick,
    int EndTick);
