using BATL2.Core.Domain;

namespace BATL2.Core.Timeline;

public sealed class DerivedTimelineCalculator
{
    public DerivedTimeline Calculate(MissionPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);

        var studentsById = plan.Students.ToDictionary(student => student.Id);
        var intervals = new List<DerivedTimelineInterval>();

        foreach (var cast in plan.SkillCasts.OrderBy(cast => cast.CastTime.Value))
        {
            if (!studentsById.TryGetValue(cast.StudentId, out var student))
            {
                continue;
            }

            foreach (var (effect, effectIndex) in StudentSkillEffectResolver.Resolve(student, cast)
                         .Select((effect, index) => (effect, index)))
            {
                if (effect.EffectKind == SkillEffectKind.Default)
                {
                    continue;
                }

                var start = Clamp(cast.CastTime + effect.PreCast, plan.Duration);
                var rawEnd = Clamp(start + effect.Duration, plan.Duration);
                var skillName = cast.Kind == SkillKind.Ex ? "EX" : "NS";
                var effectTarget = ResolveEffectTarget(cast, effectIndex);

                if (effect.EffectKind == SkillEffectKind.Buff)
                {
                    var end = EnsureVisibleEnd(start, rawEnd, plan.Duration);
                    foreach (var target in ExpandBuffTargets(plan, cast.StudentId, effectTarget))
                    {
                        intervals.Add(new DerivedTimelineInterval(
                            start,
                            end,
                            DerivedIntervalKind.Buff,
                            target,
                            student.Id,
                            student.DisplayName,
                            $"{student.DisplayName} {skillName}",
                            cast.Kind,
                            cast.Note,
                            cast.Id));
                    }
                }
                else if (effect.EffectKind == SkillEffectKind.Damage && effectTarget.Kind != UnitKind.Student)
                {
                    var isHit = rawEnd.Value <= start.Value;
                    var end = isHit ? EnsureVisibleEnd(start, rawEnd, plan.Duration) : rawEnd;
                    intervals.Add(new DerivedTimelineInterval(
                        start,
                        end,
                        isHit ? DerivedIntervalKind.Hit : DerivedIntervalKind.Damage,
                        effectTarget,
                        student.Id,
                        student.DisplayName,
                        $"{student.DisplayName} {skillName}",
                        cast.Kind,
                        cast.Note,
                        cast.Id));
                }
            }
        }

        StageMechanicRuntime.AppendDerivedIntervals(plan, intervals);

        var eventTarget = UnitRef.MainEnemy(plan.MainEnemy?.Id ?? "main-enemy");
        foreach (var missionEvent in plan.Events.OrderBy(item => item.StartTime.Value))
        {
            intervals.Add(new DerivedTimelineInterval(
                Clamp(missionEvent.StartTime, plan.Duration),
                EnsureVisibleEnd(
                    Clamp(missionEvent.StartTime, plan.Duration),
                    Clamp(missionEvent.EndTime, plan.Duration),
                    plan.Duration),
                DerivedIntervalKind.Event,
                eventTarget,
                "mission",
                "Mission",
                missionEvent.Note,
                Note: missionEvent.Note,
                SourceEventId: missionEvent.Id));
        }

        return new DerivedTimeline(intervals
            .OrderBy(interval => interval.StartTime.Value)
            .ThenBy(interval => interval.EndTime.Value)
            .ToArray());
    }

    private static TimeTick Clamp(TimeTick value, TimeTick duration) =>
        new(Math.Clamp(value.Value, 0, duration.Value));

    private static UnitRef ResolveEffectTarget(SkillCast cast, int effectIndex) =>
        cast.EffectTargets is { Count: > 0 } targets && effectIndex < targets.Count
            ? targets[effectIndex]
            : cast.Target;

    private static IEnumerable<UnitRef> ExpandBuffTargets(MissionPlan plan, string sourceStudentId, UnitRef target)
    {
        switch (target.Kind)
        {
            case UnitKind.AllAllies:
                return plan.Students.Select(student => UnitRef.Student(student.Id));
            case UnitKind.AllAlliesExceptSelf:
                return plan.Students
                    .Where(student => student.Id != sourceStudentId)
                    .Select(student => UnitRef.Student(student.Id));
            case UnitKind.AllFrontAllies:
                return plan.Students
                    .Where(student => student.Position == StudentPositionKind.Striker)
                    .Select(student => UnitRef.Student(student.Id));
            case UnitKind.AllBackAllies:
                return plan.Students
                    .Where(student => student.Position == StudentPositionKind.Special)
                    .Select(student => UnitRef.Student(student.Id));
            case UnitKind.AllFrontAlliesExceptSelf:
                return plan.Students
                    .Where(student => student.Id != sourceStudentId && student.Position == StudentPositionKind.Striker)
                    .Select(student => UnitRef.Student(student.Id));
            default:
                return [target];
        }
    }

    private static TimeTick EnsureVisibleEnd(TimeTick start, TimeTick end, TimeTick duration)
    {
        if (end.Value > start.Value || start.Value >= duration.Value)
        {
            return end;
        }

        return new TimeTick(Math.Min(duration.Value, start.Value + 1));
    }
}
