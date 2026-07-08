using System.Collections.Generic;

namespace BATL2.Desktop.ViewModels;

public sealed record TimelineViewModel(
    double DurationSeconds,
    double MaxCost,
    IReadOnlyList<TimelineCostPointViewModel> CostPoints,
    IReadOnlyList<TimelineLaneViewModel> Lanes,
    IReadOnlyList<TimelineCostMarkerViewModel>? CostMarkers = null);
