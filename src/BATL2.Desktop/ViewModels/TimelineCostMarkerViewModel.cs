namespace BATL2.Desktop.ViewModels;

public sealed record TimelineCostMarkerViewModel(
    double Second,
    TimelineCostMarkerKind Kind,
    double Value,
    string Details,
    string Id,
    bool IsStageMechanic = false);
