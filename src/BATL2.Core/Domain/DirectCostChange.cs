namespace BATL2.Core.Domain;

public sealed record DirectCostChange(
    TimeTick Time,
    double Amount,
    string Note = "",
    string Id = "",
    string Source = "");
