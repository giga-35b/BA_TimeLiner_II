using System.Collections.Generic;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace BATL2.Desktop.ViewModels;

public sealed record TimelineLaneViewModel(
    string Name,
    IReadOnlyList<TimelineBarViewModel> Bars,
    string GroupKey,
    string GroupLabel,
    string SubLaneLabel,
    Bitmap? GroupIcon,
    bool IsCompact,
    bool IsStudentGroup,
    string GroupTooltip = "",
    Color? GroupColor = null);
