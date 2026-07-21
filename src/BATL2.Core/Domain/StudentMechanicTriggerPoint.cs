namespace BATL2.Core.Domain;

public sealed record StudentMechanicTriggerPoint(
    string StudentId,
    string RuleId,
    TimeTick Time,
    string Id = "",
    string Note = "");
