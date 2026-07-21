using Avalonia.Media;

namespace BATL2.Desktop.ViewModels;

public sealed record TimelineBarViewModel(
    double StartSecond,
    double EndSecond,
    string Label,
    TimelineBarKind Kind,
    string Details,
    int SubTrackIndex = 0,
    string? SourceSkillId = null,
    Color? FillColor = null,
    string? TooltipIdentityKey = null,
    bool ShowInHoverTooltip = true,
    string? SourceEventId = null,
    string? SourceStageMechanicChangeId = null,
    bool IsStageMechanic = false,
    string? SourceStudentMechanicTriggerId = null,
    bool IsStudentMechanicManual = false,
    bool IsStudentMechanicOverridden = false);
