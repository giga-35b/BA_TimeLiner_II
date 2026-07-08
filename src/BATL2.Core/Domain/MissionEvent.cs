namespace BATL2.Core.Domain;

public sealed record MissionEvent(TimeTick StartTime, TimeTick EndTime, string Note, string Id = "");
