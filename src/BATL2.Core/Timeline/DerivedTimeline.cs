using BATL2.Core.Domain;

namespace BATL2.Core.Timeline;

public sealed record DerivedTimeline(IReadOnlyList<DerivedTimelineInterval> Intervals)
{
    public IReadOnlyList<DerivedTimelineInterval> ActiveAt(TimeTick time) =>
        Intervals
            .Where(interval => interval.StartTime.Value <= time.Value && interval.EndTime.Value >= time.Value)
            .ToArray();

    public IReadOnlyList<DerivedTimelineInterval> Targeting(UnitRef target) =>
        Intervals
            .Where(interval =>
                interval.Target.Kind == target.Kind && interval.Target.Id == target.Id ||
                target.Kind == UnitKind.Student && interval.Target.Kind == UnitKind.AllAllies ||
                target.Kind == UnitKind.Student &&
                interval.Target.Kind == UnitKind.AllAlliesExceptSelf &&
                !string.Equals(interval.SourceId, target.Id, StringComparison.Ordinal))
            .ToArray();
}
