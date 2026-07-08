using BATL2.Core.Domain;

namespace BATL2.Core.Timeline;

public sealed record CostPoint(TimeTick Time, double Cost, double RecoveryPerSecond);
