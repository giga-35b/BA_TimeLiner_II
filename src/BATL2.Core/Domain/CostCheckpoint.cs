namespace BATL2.Core.Domain;

public sealed record CostCheckpoint(
    TimeTick Time,
    double RecoveryPerSecond,
    string Id = "",
    string Source = "");
