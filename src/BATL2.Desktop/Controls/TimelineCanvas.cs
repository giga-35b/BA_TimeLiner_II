using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.Styling;
using BATL2.Desktop.Services;
using BATL2.Desktop.ViewModels;

namespace BATL2.Desktop.Controls;

public enum TimelineCreatePreviewKind
{
    RecoveryRate,
    DirectCostChange,
    Ex,
    ExMinusOne,
    ExHalf,
    Normal
}

public sealed class TimelineCanvas : Control
{
    public static readonly StyledProperty<TimelineViewModel?> ModelProperty =
        AvaloniaProperty.Register<TimelineCanvas, TimelineViewModel?>(nameof(Model));
    public static readonly StyledProperty<bool> HideOtherUnitsProperty =
        AvaloniaProperty.Register<TimelineCanvas, bool>(nameof(HideOtherUnits));

    private const double LeftHeaderWidth = 145;
    private const double CostAreaHeight = 44;
    private const double TimeAxisHeight = 23;
    private const double LanesTop = CostAreaHeight + TimeAxisHeight;
    private static readonly Color StageMechanicFillColor = Color.FromRgb(0, 192, 192);
    private static readonly Color StudentMechanicFillColor = Color.FromRgb(255, 209, 102);
    private const double LaneHeight = 18;
    private const double BuffTrackHeight = LaneHeight * 2 / 3;
    private const double MinimumStudentGroupHeight = 28;
    private const double FullStudentGroupHeight = LaneHeight * 2;
    private const double GroupGap = 4;
    private const double RightPadding = 18;
    private const double MaxPixelsPerFrame = 20;
    private const double FramesPerSecond = 30;
    private const double MaxPixelsPerSecond = MaxPixelsPerFrame * FramesPerSecond;
    private const double ZoomFactorPerWheelStep = 1.18;
    private static readonly double HalfSecondSnapScale = 110 / Math.Pow(ZoomFactorPerWheelStep, 4);
    private const double TenthSecondSnapScale = 180;
    private static readonly double FrameSnapScale = 550 / Math.Pow(ZoomFactorPerWheelStep, 3);
    private const double SkillMarkerWidth = 22;
    private const double TriangleConversionThreshold = 8;
    private const double TriangleWidth = 12;
    private const double TriangleHeight = TriangleWidth * 0.8660254037844386;

    private double _pixelsPerSecond = double.NaN;
    private double _leftSecond;
    private bool _isPanning;
    private Point _lastPointerPosition;
    private Point _hoverPosition;
    private bool _isHoveringTimeline;
    private double _scrollMaximum;
    private double _viewportDuration;
    private double _lastNotifiedOffset = double.NaN;
    private double _verticalOffset;
    private double _verticalScrollMaximum;
    private double _verticalViewportHeight;
    private double _lastNotifiedVerticalOffset = double.NaN;
    private bool _viewportNotificationPending;
    private TimelineLaneViewModel? _hoveredHeaderLane;
    private TimelineBarViewModel? _selectedBar;
    private string? _selectedSkillId;
    private string? _selectedEventId;
    private string? _selectedStageMechanicChangeId;
    private string? _selectedStudentMechanicTriggerId;
    private bool _isDraggingSkill;
    private string? _dragSkillId;
    private double _dragPointerOffsetSeconds;
    private bool _isDraggingEvent;
    private string? _dragEventId;
    private bool _isDraggingStageMechanic;
    private string? _dragStageMechanicChangeId;
    private bool _isDraggingStudentMechanic;
    private string? _dragStudentMechanicTriggerId;
    private double _dragAlignedSeconds;
    private Point _objectDragStartPosition;
    private bool _didMoveObjectDuringDrag;
    private TimelineCostMarkerViewModel? _selectedCostMarker;
    private bool _isDraggingCostMarker;
    private string? _dragCostMarkerId;
    private TimelineCostMarkerKind _dragCostMarkerKind;
    private bool _isDraggingStudent;
    private string? _dragStudentId;
    private int _studentDropIndex = -1;
    private readonly Dictionary<TimelineBarViewModel, int> _eventTrackByBar =
        new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<TimelineLaneViewModel, int> _eventTrackCountByLane =
        new(ReferenceEqualityComparer.Instance);
    private bool _isCreatingObject;
    private TimelineCreatePreviewKind _createPreviewKind;
    private string? _createStudentId;
    private Point _createPointerPosition;
    private string _createPreviewLabel = string.Empty;
    private TimelineViewModel? _modelAwaitingFirstRender;
    private int _modelChangeSequence;

    public event EventHandler? ViewportChanged;

    public event EventHandler<StudentCompactChangedEventArgs>? StudentCompactChanged;

    public event EventHandler<StudentReorderEventArgs>? StudentReorderRequested;

    public event EventHandler<TimelineBarEventArgs>? TimelineBarSelected;

    public event EventHandler<CostMarkerEventArgs>? CostMarkerSelected;

    public event EventHandler? TimelineSelectionCleared;

    public event EventHandler<SkillDragEventArgs>? SkillDragStarted;

    public event EventHandler<SkillDragEventArgs>? SkillDragChanged;

    public event EventHandler? SkillDragCompleted;

    public event EventHandler<EventDragEventArgs>? EventDragStarted;

    public event EventHandler<EventDragEventArgs>? EventDragChanged;

    public event EventHandler? EventDragCompleted;

    public event EventHandler<SkillIdEventArgs>? SkillDeleteRequested;

    public event EventHandler<EventIdEventArgs>? EventDeleteRequested;

    public event EventHandler<StageMechanicDragEventArgs>? StageMechanicDragStarted;

    public event EventHandler<StageMechanicDragEventArgs>? StageMechanicDragChanged;

    public event EventHandler? StageMechanicDragCompleted;

    public event EventHandler<StageMechanicIdEventArgs>? StageMechanicDeleteRequested;

    public event EventHandler<StudentMechanicDragEventArgs>? StudentMechanicDragStarted;

    public event EventHandler<StudentMechanicDragEventArgs>? StudentMechanicDragChanged;

    public event EventHandler? StudentMechanicDragCompleted;

    public event EventHandler<StudentMechanicIdEventArgs>? StudentMechanicDeleteRequested;

    public event EventHandler<CostMarkerDragEventArgs>? CostMarkerDragStarted;

    public event EventHandler<CostMarkerDragEventArgs>? CostMarkerDragChanged;

    public event EventHandler? CostMarkerDragCompleted;

    public event EventHandler<CostMarkerIdEventArgs>? CostMarkerDeleteRequested;

    public event EventHandler? UndoRequested;

    public event EventHandler? RedoRequested;

    public TimelineCanvas()
    {
        Focusable = true;
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
    }

    public double HorizontalOffset => _leftSecond;

    public double ScrollMaximum => _scrollMaximum;

    public double ViewportDuration => _viewportDuration;

    public Point EditorAnchor => GetSelectedBarEditorAnchor() ?? _hoverPosition;

    public bool LastObjectDragWasMovement => _didMoveObjectDuringDrag;

    public double SuggestedSnapSeconds
    {
        get => GetSuggestedSnapSeconds(_pixelsPerSecond);
    }

    public static double GetSuggestedSnapSeconds(double pixelsPerSecond)
    {
        if (double.IsNaN(pixelsPerSecond) || pixelsPerSecond <= 0)
        {
            return 1;
        }

        if (pixelsPerSecond >= FrameSnapScale)
        {
            return 1d / FramesPerSecond;
        }

        if (pixelsPerSecond >= TenthSecondSnapScale)
        {
            return 0.1;
        }

        if (pixelsPerSecond >= HalfSecondSnapScale)
        {
            return 0.5;
        }

        return 1;
    }

    public double VerticalOffset => _verticalOffset;

    public double VerticalScrollMaximum => _verticalScrollMaximum;

    public double VerticalViewportHeight => _verticalViewportHeight;

    public void EnsureStudentVisible(string studentId)
    {
        var model = Model;
        if (model is null || string.IsNullOrWhiteSpace(studentId))
        {
            return;
        }

        var groupStart = model.Lanes.ToList().FindIndex(lane => lane.IsStudentGroup && lane.GroupKey == studentId);
        if (groupStart < 0)
        {
            return;
        }

        var top = GetLaneTop(model, groupStart);
        var bottom = top + GetStudentGroupHeight(model, groupStart);
        if (top < LanesTop)
        {
            _verticalOffset -= LanesTop - top;
        }
        else if (bottom > Bounds.Height)
        {
            _verticalOffset += bottom - Bounds.Height;
        }

        ClampViewport();
        InvalidateVisual();
    }

    static TimelineCanvas()
    {
        ModelProperty.Changed.AddClassHandler<TimelineCanvas>((control, _) =>
        {
            control._modelAwaitingFirstRender = control.Model;
            var sequence = ++control._modelChangeSequence;
            var model = control.Model;
            DiagnosticLog.Write(
                $"TimelineCanvas.ModelChanged | sequence={sequence}; " +
                $"model={(model is null ? "null" : "present")}; " +
                $"duration={model?.DurationSeconds:0.###}; lanes={model?.Lanes.Count ?? 0}; " +
                $"costPoints={model?.CostPoints.Count ?? 0}; bounds={control.Bounds.Width:0.###}x{control.Bounds.Height:0.###}");
            control.RefreshSelectedReferences();
            control.ClampViewport();
            DiagnosticLog.Write($"TimelineCanvas.ModelChanged: ClampViewport completed | sequence={sequence}");
            control.InvalidateVisual();
        });
    }

    public TimelineViewModel? Model
    {
        get => GetValue(ModelProperty);
        set => SetValue(ModelProperty, value);
    }

    public bool HideOtherUnits
    {
        get => GetValue(HideOtherUnitsProperty);
        set => SetValue(HideOtherUnitsProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        var model = Model;
        if (model is null)
        {
            return;
        }

        var traceFirstRender = ReferenceEquals(_modelAwaitingFirstRender, model);
        var renderSequence = _modelChangeSequence;
        var renderStopwatch = traceFirstRender ? Stopwatch.StartNew() : null;
        if (traceFirstRender)
        {
            DiagnosticLog.Write(
                $"TimelineCanvas.Render START | sequence={renderSequence}; " +
                $"bounds={Bounds.Width:0.###}x{Bounds.Height:0.###}; lanes={model.Lanes.Count}; " +
                $"costPoints={model.CostPoints.Count}");
        }

        var bounds = Bounds;
        var viewportWidth = GetViewportWidth();
        EnsureViewport(model.DurationSeconds, viewportWidth);
        if (traceFirstRender)
        {
            DiagnosticLog.Write(
                $"TimelineCanvas.Render viewport ready | sequence={renderSequence}; " +
                $"pixelsPerSecond={_pixelsPerSecond:0.###}; left={_leftSecond:0.###}; viewportWidth={viewportWidth:0.###}");
        }

        var isLight = ActualThemeVariant == ThemeVariant.Light;
        var textBrush = new SolidColorBrush(Color.Parse(isLight ? "#243746" : "#CFD8E3"));
        var mutedBrush = new SolidColorBrush(Color.Parse(isLight ? "#567386" : "#6F8398"));
        var gridPen = new Pen(new SolidColorBrush(Color.Parse(isLight ? "#B8CEDA" : "#353A55")), 1);
        var lanePen = new Pen(new SolidColorBrush(Color.Parse(isLight ? "#ABC1CC" : "#30354D")), 1);
        var backgroundBrush = new SolidColorBrush(Color.Parse(isLight ? "#E6F4F9" : "#1D2034"));
        var laneBrush = new SolidColorBrush(Color.Parse(isLight ? "#F2FAFC" : "#20243A"));

        context.DrawRectangle(backgroundBrush, null, bounds);

        var lanesViewport = new Rect(0, LanesTop, bounds.Width, Math.Max(0, bounds.Height - LanesTop));
        using (context.PushClip(lanesViewport))
        {
            context.DrawRectangle(
                new SolidColorBrush(Color.Parse(isLight ? "#D8ECF4" : "#1D2034")),
                null,
                new Rect(0, LanesTop, LeftHeaderWidth, Math.Max(GetLaneContentHeight(model), bounds.Height - LanesTop)));

            for (var index = 0; index < model.Lanes.Count; index++)
            {
                var lane = model.Lanes[index];
                var y = GetLaneTop(model, index);
                var laneHeight = GetLaneHeight(lane);
                var laneRect = new Rect(LeftHeaderWidth, y, bounds.Width - LeftHeaderWidth, laneHeight);
                context.DrawRectangle(laneBrush, lanePen, laneRect);

                var isGroupStart = index == 0 || model.Lanes[index - 1].GroupKey != lane.GroupKey;
                if (isGroupStart)
                {
                    context.DrawLine(
                        new Pen(new SolidColorBrush(Color.Parse(isLight ? "#7FA5B8" : "#476174")), 1),
                        new Point(0, y),
                        new Point(bounds.Width, y));
                    if (!lane.IsStudentGroup)
                    {
                        DrawText(context, lane.GroupLabel, new Point(8, y + 3), 11, textBrush);
                        if (lane.GroupKey.StartsWith("enemy:MainEnemy:", StringComparison.Ordinal))
                        {
                            var checkRect = new Rect(8, y + 19, 10, 10);
                            context.DrawRectangle(null, new Pen(mutedBrush, 1), checkRect);
                            if (HideOtherUnits)
                            {
                                DrawText(context, "✓", new Point(8, y + 15), 11, textBrush);
                            }
                            DrawText(context, "隐藏次要目标", new Point(22, y + 16), 9, mutedBrush);
                        }
                    }
                    else
                    {
                        var iconSize = lane.IsCompact ? 24 : 36;
                        context.DrawRectangle(
                            new SolidColorBrush(lane.GroupColor ?? Color.Parse("#101820")),
                            null,
                            new Rect(4, y + 2, iconSize, iconSize));
                        if (lane.GroupIcon is not null)
                        {
                            context.DrawImage(lane.GroupIcon, new Rect(4, y + 2, iconSize, iconSize));
                        }

                        DrawText(context, lane.GroupLabel, new Point(44, y + 1), 12, textBrush);
                        var checkRect = new Rect(44, y + 18, 10, 10);
                        context.DrawRectangle(null, new Pen(mutedBrush, 1), checkRect);
                        if (lane.IsCompact)
                        {
                            DrawText(context, "✓", new Point(44, y + 14), 11, textBrush);
                        }

                        DrawText(context, "简要", new Point(58, y + 15), 9, mutedBrush);
                    }
                }

                if (!string.IsNullOrEmpty(lane.SubLaneLabel))
                {
                    DrawText(context, lane.SubLaneLabel, new Point(112, y + 2), 9, mutedBrush);
                }
            }

            if (_isDraggingStudent && _studentDropIndex >= 0)
            {
                var dropY = GetStudentInsertionY(model, _studentDropIndex);
                context.DrawLine(
                    new Pen(new SolidColorBrush(Color.Parse("#6FDBFF")), 3),
                    new Point(2, dropY),
                    new Point(bounds.Width - 2, dropY));
            }
        }
        if (traceFirstRender)
        {
            DiagnosticLog.Write($"TimelineCanvas.Render headers completed | sequence={renderSequence}");
        }

        var viewportRect = new Rect(LeftHeaderWidth, 0, viewportWidth, bounds.Height);
        using (context.PushClip(viewportRect))
        {
            DrawCostCurve(context, model, viewportWidth);
            DrawAxis(context, model, viewportWidth, bounds.Height, textBrush, mutedBrush, gridPen);
            DrawCostMarkers(context, model);
            if (traceFirstRender)
            {
                DiagnosticLog.Write($"TimelineCanvas.Render cost/axis completed | sequence={renderSequence}");
            }

            using (context.PushClip(new Rect(LeftHeaderWidth, LanesTop, viewportWidth, Math.Max(0, bounds.Height - LanesTop))))
            {
                for (var index = 0; index < model.Lanes.Count; index++)
                {
                    var lane = model.Lanes[index];
                    var y = GetLaneTop(model, index);
                    foreach (var bar in lane.Bars)
                    {
                        var isBuff = bar.Kind == TimelineBarKind.Buff;
                        var isTriangle = ShouldDrawAsTriangle(bar);
                        var rect = GetBarRect(bar, y);
                        var isStageMechanic = bar.IsStageMechanic || bar.Kind == TimelineBarKind.StageMechanic;
                        var isStudentMechanic = bar.Kind == TimelineBarKind.StudentMechanic;
                        var isMechanic = isStageMechanic || isStudentMechanic;
                        var typeColor = isStageMechanic
                            ? StageMechanicFillColor
                            : isStudentMechanic
                                ? StudentMechanicFillColor
                            : GetBarColor(bar.Kind);
                        var fillColor = bar.Kind switch
                        {
                            TimelineBarKind.Ex or TimelineBarKind.Normal or TimelineBarKind.Buff =>
                                bar.FillColor ?? typeColor,
                            TimelineBarKind.Damage or TimelineBarKind.Hit =>
                                bar.FillColor ?? Colors.Transparent,
                            TimelineBarKind.Event => Color.Parse("#727A83"),
                            TimelineBarKind.StageMechanic => StageMechanicFillColor,
                            TimelineBarKind.StudentMechanic => StudentMechanicFillColor,
                            _ => typeColor
                        };
                        IBrush brush = bar.Kind == TimelineBarKind.StudentMechanic && !bar.IsStudentMechanicManual
                            ? Brushes.Transparent
                            : new SolidColorBrush(fillColor);
                        var isSelected =
                            (!string.IsNullOrWhiteSpace(_selectedSkillId) && bar.SourceSkillId == _selectedSkillId) ||
                            (!string.IsNullOrWhiteSpace(_selectedEventId) && bar.SourceEventId == _selectedEventId) ||
                            (!string.IsNullOrWhiteSpace(_selectedStageMechanicChangeId) &&
                             bar.SourceStageMechanicChangeId == _selectedStageMechanicChangeId) ||
                            (!string.IsNullOrWhiteSpace(_selectedStudentMechanicTriggerId) &&
                             bar.SourceStudentMechanicTriggerId == _selectedStudentMechanicTriggerId);
                        var isDraggedObject =
                            (_isDraggingSkill && bar.SourceSkillId == _dragSkillId) ||
                            (_isDraggingEvent && bar.SourceEventId == _dragEventId) ||
                            (_isDraggingStageMechanic && bar.SourceStageMechanicChangeId == _dragStageMechanicChangeId) ||
                            (_isDraggingStudentMechanic && bar.SourceStudentMechanicTriggerId == _dragStudentMechanicTriggerId);
                        var borderColor = isMechanic
                            ? isLight ? Colors.Black : Colors.White
                            : typeColor;
                        var borderWidth = (isSelected ? 3d : 2d) * (isMechanic ? 0.5 : 1);
                        var borderPen = new Pen(new SolidColorBrush(borderColor), borderWidth);
                        using var opacityScope = context.PushOpacity(bar.IsStudentMechanicOverridden ? 0.5 : 1);
                        if (bar.Kind is TimelineBarKind.StageMechanic or TimelineBarKind.StudentMechanic)
                        {
                            DrawStageMechanicChange(context, brush, borderPen, rect, bar.EndSecond > bar.StartSecond);
                        }
                        else if (isTriangle)
                        {
                            var triangleBorderPen = new Pen(
                                new SolidColorBrush(borderColor),
                                (isSelected ? 1.5 : 1) * (isMechanic ? 0.5 : 1));
                            DrawUpwardTriangle(context, brush, triangleBorderPen, rect);
                        }
                        else if (bar.Kind is TimelineBarKind.Ex or TimelineBarKind.Normal)
                        {
                            context.DrawRectangle(brush, borderPen, rect);
                        }
                        else
                        {
                            context.DrawRectangle(brush, borderPen, rect, 2, 2);
                        }
                        var isSkillMarker = bar.Kind is TimelineBarKind.Ex or TimelineBarKind.Normal;
                        if (!isDraggedObject && bar.Kind == TimelineBarKind.Event)
                        {
                            var origin = new Point(isTriangle ? rect.Right + 2 : rect.X + 4, rect.Y - 1);
                            if (isTriangle)
                            {
                                DrawOutsideText(context, bar.Label, origin, 9);
                            }
                            else
                            {
                                DrawText(context, bar.Label, origin, 9, GetContrastingTextBrush(fillColor));
                            }
                        }
                        else if (!isDraggedObject && bar.Kind == TimelineBarKind.StageMechanic && rect.Width > 18)
                        {
                            DrawOutsideText(context, bar.Label, new Point(rect.X + 6, rect.Y - 1), 9);
                        }
                        else if (!isDraggedObject && !isBuff && !isTriangle && rect.Width > 18)
                        {
                            var displayLabel = isSkillMarker
                                ? bar.Label
                                : bar.Label;
                            DrawText(
                                context,
                                displayLabel,
                                new Point(rect.X + (isSkillMarker ? 1 : 4), rect.Y + 1),
                                isSkillMarker ? 10 : 9,
                                GetContrastingTextBrush(fillColor));
                        }

                    }

                    DrawVisibleBuffLabels(context, lane, y, viewportWidth);
                }
            }
        }
        if (traceFirstRender)
        {
            DiagnosticLog.Write($"TimelineCanvas.Render bars completed | sequence={renderSequence}");
        }

        DrawText(context, "费用", new Point(10, 20), 12, mutedBrush);
        context.DrawLine(
            new Pen(new SolidColorBrush(Color.Parse(isLight ? "#739AAF" : "#6D8799")), 2),
            new Point(LeftHeaderWidth, 0),
            new Point(LeftHeaderWidth, bounds.Height));

        if (_isCreatingObject)
        {
            DrawCreatePreview(context, model);
            DrawDragTimePanel(context, bounds);
        }
        else if (_isDraggingSkill || _isDraggingEvent || _isDraggingStageMechanic || _isDraggingStudentMechanic || _isDraggingCostMarker)
        {
            DrawDragTimePanel(context, bounds);
        }
        else if (_hoveredHeaderLane is not null)
        {
            DrawInfoPanel(context, _hoveredHeaderLane.GroupTooltip.Split('\n'), bounds, _hoverPosition);
        }
        else if (_isHoveringTimeline)
        {
            DrawHoverDetails(context, model, bounds);
        }
        else if (_selectedCostMarker is not null)
        {
            DrawInfoPanel(
                context,
                _selectedCostMarker.Details.Split('\n'),
                bounds,
                new Point(bounds.Width - 350, LanesTop + 8));
        }
        else if (_selectedBar is not null)
        {
            DrawInfoPanel(
                context,
                _selectedBar.Details.Split('\n'),
                bounds,
                new Point(bounds.Width - 350, LanesTop + 8));
        }

        if (traceFirstRender)
        {
            _modelAwaitingFirstRender = null;
            DiagnosticLog.Write(
                $"TimelineCanvas.Render END | sequence={renderSequence}; " +
                $"elapsed={renderStopwatch!.Elapsed.TotalMilliseconds:0.###}ms");
        }
    }

    public void SetHorizontalOffset(double value)
    {
        _leftSecond = value;
        ClampViewport();
        InvalidateVisual();
    }

    public void SetVerticalOffset(double value)
    {
        _verticalOffset = value;
        ClampViewport();
        InvalidateVisual();
    }

    public void SetDragAlignedSeconds(double seconds)
    {
        _dragAlignedSeconds = seconds;
        InvalidateVisual();
    }

    public double TimeAtPosition(Point position) =>
        Math.Clamp(PointerTime(position), 0, Model?.DurationSeconds ?? 0);

    public bool CanDropCreateAt(Point position) =>
        Model is not null &&
        position.X >= LeftHeaderWidth &&
        position.X <= Bounds.Width - RightPadding &&
        position.Y >= 0 &&
        position.Y <= Bounds.Height;

    public void BeginCreateDrag(
        TimelineCreatePreviewKind kind,
        string label,
        string? studentId = null)
    {
        _isCreatingObject = true;
        _createPreviewKind = kind;
        _createPreviewLabel = label;
        _createStudentId = studentId;
        _createPointerPosition = new Point(LeftHeaderWidth, CostAreaHeight);
        _dragAlignedSeconds = 0;
        InvalidateVisual();
    }

    public void UpdateCreateDrag(Point position, double alignedSeconds)
    {
        if (!_isCreatingObject)
        {
            return;
        }
        _createPointerPosition = position;
        _hoverPosition = position;
        _dragAlignedSeconds = alignedSeconds;
        InvalidateVisual();
    }

    public void EndCreateDrag()
    {
        _isCreatingObject = false;
        _createStudentId = null;
        _createPreviewLabel = string.Empty;
        InvalidateVisual();
    }

    public void ClearTimelineSelection() => ClearSelection();

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        var model = Model;
        var position = e.GetPosition(this);
        if (model is not null && IsInStudentHeader(position))
        {
            _verticalOffset -= e.Delta.Y * 48;
            ClampViewport();
            InvalidateVisual();
            e.Handled = true;
            return;
        }

        if (model is null || !IsInTimelineViewport(position))
        {
            base.OnPointerWheelChanged(e);
            return;
        }

        var viewportWidth = GetViewportWidth();
        EnsureViewport(model.DurationSeconds, viewportWidth);

        var timeAtPointer = _leftSecond + (position.X - LeftHeaderWidth) / _pixelsPerSecond;
        var zoomFactor = Math.Pow(ZoomFactorPerWheelStep, e.Delta.Y);
        var minScale = GetMinimumScale(model.DurationSeconds, viewportWidth);
        var newScale = Math.Clamp(_pixelsPerSecond * zoomFactor, minScale, MaxPixelsPerSecond);

        _pixelsPerSecond = newScale;
        _leftSecond = timeAtPointer - (position.X - LeftHeaderWidth) / newScale;
        ClampViewport();
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        var position = e.GetPosition(this);
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed && TryGetOtherUnitsToggle(position))
        {
            SetCurrentValue(HideOtherUnitsProperty, !HideOtherUnits);
            InvalidateVisual();
            e.Handled = true;
            return;
        }
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed &&
            TryGetCompactToggle(position, out var compactLane))
        {
            StudentCompactChanged?.Invoke(
                this,
                new StudentCompactChangedEventArgs(compactLane.GroupKey, !compactLane.IsCompact));
            e.Handled = true;
            return;
        }

        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed &&
            TryGetStudentAvatar(position, out var studentLane) &&
            Model is { } studentModel)
        {
            _isDraggingStudent = true;
            _dragStudentId = studentLane.GroupKey;
            _studentDropIndex = GetStudentInsertionIndex(studentModel, position.Y);
            _hoveredHeaderLane = null;
            e.Pointer.Capture(this);
            InvalidateVisual();
            e.Handled = true;
            return;
        }

        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed &&
            Model is { } model &&
            IsInTimelineViewport(position))
        {
            Focus();
            var hit = HitTestBar(model, position);

            var costMarker = HitTestCostMarker(model, position);
            if (costMarker is { IsStageMechanic: false })
            {
                _selectedBar = null;
                _selectedSkillId = null;
                _selectedEventId = null;
                _selectedStageMechanicChangeId = null;
                _selectedCostMarker = costMarker;
                CostMarkerSelected?.Invoke(this, new CostMarkerEventArgs(costMarker, position));
                _isDraggingCostMarker = true;
                _dragCostMarkerId = costMarker.Id;
                _dragCostMarkerKind = costMarker.Kind;
                _dragPointerOffsetSeconds = PointerTime(position) - costMarker.Second;
                _dragAlignedSeconds = costMarker.Second;
                _objectDragStartPosition = position;
                _didMoveObjectDuringDrag = false;
                _hoverPosition = position;
                CostMarkerDragStarted?.Invoke(
                    this,
                    new CostMarkerDragEventArgs(costMarker.Id, costMarker.Kind, costMarker.Second));
                e.Pointer.Capture(this);
                InvalidateVisual();
                e.Handled = true;
                return;
            }

            if (hit is not null)
            {
                if (hit.Value.Bar.Kind == TimelineBarKind.StudentMechanic &&
                    string.IsNullOrWhiteSpace(hit.Value.Bar.SourceStudentMechanicTriggerId))
                {
                    ClearSelection();
                    e.Handled = true;
                    return;
                }

                _selectedBar = hit.Value.Bar;
                _selectedCostMarker = null;
                _selectedSkillId = hit.Value.Bar.Kind is TimelineBarKind.Ex or TimelineBarKind.Normal
                    ? hit.Value.Bar.SourceSkillId
                    : null;
                _selectedEventId = hit.Value.Bar.Kind == TimelineBarKind.Event
                    ? hit.Value.Bar.SourceEventId
                    : null;
                _selectedStageMechanicChangeId = hit.Value.Bar.Kind == TimelineBarKind.StageMechanic
                    ? hit.Value.Bar.SourceStageMechanicChangeId
                    : null;
                _selectedStudentMechanicTriggerId = hit.Value.Bar.Kind == TimelineBarKind.StudentMechanic
                    ? hit.Value.Bar.SourceStudentMechanicTriggerId
                    : null;
                if (hit.Value.Bar.Kind != TimelineBarKind.StudentMechanic ||
                    !string.IsNullOrWhiteSpace(hit.Value.Bar.SourceStudentMechanicTriggerId))
                {
                    TimelineBarSelected?.Invoke(
                        this,
                        new TimelineBarEventArgs(hit.Value.Bar, GetBarEditorAnchor(model, hit.Value.Bar) ?? position));
                }

                if (hit.Value.Bar.Kind is TimelineBarKind.Ex or TimelineBarKind.Normal &&
                    !string.IsNullOrWhiteSpace(hit.Value.Bar.SourceSkillId))
                {
                    _isDraggingSkill = true;
                    _dragSkillId = hit.Value.Bar.SourceSkillId;
                    _dragPointerOffsetSeconds = PointerTime(position) - hit.Value.Bar.StartSecond;
                    _dragAlignedSeconds = hit.Value.Bar.StartSecond;
                    _objectDragStartPosition = position;
                    _didMoveObjectDuringDrag = false;
                    _hoverPosition = position;
                    SkillDragStarted?.Invoke(this, new SkillDragEventArgs(_dragSkillId, hit.Value.Bar.StartSecond));
                    e.Pointer.Capture(this);
                }
                else if (hit.Value.Bar.Kind == TimelineBarKind.Event &&
                         !string.IsNullOrWhiteSpace(hit.Value.Bar.SourceEventId))
                {
                    _isDraggingEvent = true;
                    _dragEventId = hit.Value.Bar.SourceEventId;
                    _dragPointerOffsetSeconds = PointerTime(position) - hit.Value.Bar.StartSecond;
                    _dragAlignedSeconds = hit.Value.Bar.StartSecond;
                    _objectDragStartPosition = position;
                    _didMoveObjectDuringDrag = false;
                    _hoverPosition = position;
                    EventDragStarted?.Invoke(this, new EventDragEventArgs(_dragEventId, hit.Value.Bar.StartSecond));
                    e.Pointer.Capture(this);
                }
                else if (hit.Value.Bar.Kind == TimelineBarKind.StageMechanic &&
                         !string.IsNullOrWhiteSpace(hit.Value.Bar.SourceStageMechanicChangeId))
                {
                    _isDraggingStageMechanic = true;
                    _dragStageMechanicChangeId = hit.Value.Bar.SourceStageMechanicChangeId;
                    _dragPointerOffsetSeconds = PointerTime(position) - hit.Value.Bar.StartSecond;
                    _dragAlignedSeconds = hit.Value.Bar.StartSecond;
                    _objectDragStartPosition = position;
                    _didMoveObjectDuringDrag = false;
                    _hoverPosition = position;
                    StageMechanicDragStarted?.Invoke(
                        this,
                        new StageMechanicDragEventArgs(_dragStageMechanicChangeId, hit.Value.Bar.StartSecond));
                    e.Pointer.Capture(this);
                }
                else if (hit.Value.Bar.Kind == TimelineBarKind.StudentMechanic &&
                         !string.IsNullOrWhiteSpace(hit.Value.Bar.SourceStudentMechanicTriggerId))
                {
                    _isDraggingStudentMechanic = true;
                    _dragStudentMechanicTriggerId = hit.Value.Bar.SourceStudentMechanicTriggerId;
                    _dragPointerOffsetSeconds = PointerTime(position) - hit.Value.Bar.StartSecond;
                    _dragAlignedSeconds = hit.Value.Bar.StartSecond;
                    _objectDragStartPosition = position;
                    _didMoveObjectDuringDrag = false;
                    _hoverPosition = position;
                    StudentMechanicDragStarted?.Invoke(
                        this,
                        new StudentMechanicDragEventArgs(_dragStudentMechanicTriggerId, hit.Value.Bar.StartSecond));
                    e.Pointer.Capture(this);
                }

                InvalidateVisual();
                e.Handled = true;
                return;
            }

            ClearSelection();
        }

        if (e.GetCurrentPoint(this).Properties.IsRightButtonPressed && IsInTimelineViewport(position))
        {
            _isPanning = true;
            _lastPointerPosition = position;
            e.Pointer.Capture(this);
            e.Handled = true;
            return;
        }

        base.OnPointerPressed(e);
    }

    private bool TryGetOtherUnitsToggle(Point position)
    {
        var model = Model;
        if (model is null || position.X < 4 || position.X > LeftHeaderWidth)
        {
            return false;
        }

        for (var index = 0; index < model.Lanes.Count; index++)
        {
            var lane = model.Lanes[index];
            var isGroupStart = index == 0 || model.Lanes[index - 1].GroupKey != lane.GroupKey;
            if (isGroupStart && lane.GroupKey.StartsWith("enemy:MainEnemy:", StringComparison.Ordinal))
            {
                return new Rect(4, GetLaneTop(model, index) + 15, LeftHeaderWidth - 8, 18).Contains(position);
            }
        }

        return false;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (_isDraggingStudent && Model is { } studentModel)
        {
            var dragPosition = e.GetPosition(this);
            _studentDropIndex = GetStudentInsertionIndex(studentModel, dragPosition.Y);
            _hoverPosition = dragPosition;
            InvalidateVisual();
            e.Handled = true;
            return;
        }

        if (_isDraggingCostMarker && _dragCostMarkerId is not null)
        {
            var dragPosition = e.GetPosition(this);
            UpdateObjectDragMovement(dragPosition);
            var seconds = PointerTime(dragPosition) - _dragPointerOffsetSeconds;
            CostMarkerDragChanged?.Invoke(
                this,
                new CostMarkerDragEventArgs(_dragCostMarkerId, _dragCostMarkerKind, seconds));
            _hoverPosition = dragPosition;
            e.Handled = true;
            return;
        }

        if (_isDraggingEvent && _dragEventId is not null)
        {
            var dragPosition = e.GetPosition(this);
            UpdateObjectDragMovement(dragPosition);
            var seconds = PointerTime(dragPosition) - _dragPointerOffsetSeconds;
            EventDragChanged?.Invoke(this, new EventDragEventArgs(_dragEventId, seconds));
            _hoverPosition = dragPosition;
            e.Handled = true;
            return;
        }

        if (_isDraggingStageMechanic && _dragStageMechanicChangeId is not null)
        {
            var dragPosition = e.GetPosition(this);
            UpdateObjectDragMovement(dragPosition);
            var seconds = PointerTime(dragPosition) - _dragPointerOffsetSeconds;
            StageMechanicDragChanged?.Invoke(
                this,
                new StageMechanicDragEventArgs(_dragStageMechanicChangeId, seconds));
            _hoverPosition = dragPosition;
            e.Handled = true;
            return;
        }

        if (_isDraggingStudentMechanic && _dragStudentMechanicTriggerId is not null)
        {
            var dragPosition = e.GetPosition(this);
            UpdateObjectDragMovement(dragPosition);
            var seconds = PointerTime(dragPosition) - _dragPointerOffsetSeconds;
            StudentMechanicDragChanged?.Invoke(
                this,
                new StudentMechanicDragEventArgs(_dragStudentMechanicTriggerId, seconds));
            _hoverPosition = dragPosition;
            e.Handled = true;
            return;
        }

        if (_isDraggingSkill && _dragSkillId is not null)
        {
            var dragPosition = e.GetPosition(this);
            UpdateObjectDragMovement(dragPosition);
            var seconds = PointerTime(dragPosition) - _dragPointerOffsetSeconds;
            SkillDragChanged?.Invoke(this, new SkillDragEventArgs(_dragSkillId, seconds));
            _hoverPosition = dragPosition;
            e.Handled = true;
            return;
        }

        if (!_isPanning || Model is null)
        {
            UpdateHover(e.GetPosition(this));
            base.OnPointerMoved(e);
            return;
        }

        var position = e.GetPosition(this);
        var deltaX = position.X - _lastPointerPosition.X;
        var deltaY = position.Y - _lastPointerPosition.Y;
        _lastPointerPosition = position;
        _hoverPosition = position;
        _isHoveringTimeline = IsInTimelineViewport(position);
        _leftSecond -= deltaX / _pixelsPerSecond;
        _verticalOffset -= deltaY;
        ClampViewport();
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnPointerEntered(PointerEventArgs e)
    {
        UpdateHover(e.GetPosition(this));
        base.OnPointerEntered(e);
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        _isHoveringTimeline = false;
        _hoveredHeaderLane = null;
        InvalidateVisual();
        base.OnPointerExited(e);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        if (_isDraggingStudent && e.InitialPressMouseButton == MouseButton.Left)
        {
            var studentId = _dragStudentId;
            var dropIndex = _studentDropIndex;
            _isDraggingStudent = false;
            _dragStudentId = null;
            _studentDropIndex = -1;
            e.Pointer.Capture(null);
            if (!string.IsNullOrWhiteSpace(studentId) && dropIndex >= 0)
            {
                StudentReorderRequested?.Invoke(this, new StudentReorderEventArgs(studentId, dropIndex));
            }
            InvalidateVisual();
            e.Handled = true;
            return;
        }

        if (_isDraggingSkill && e.InitialPressMouseButton == MouseButton.Left)
        {
            _isDraggingSkill = false;
            _dragSkillId = null;
            e.Pointer.Capture(null);
            SkillDragCompleted?.Invoke(this, EventArgs.Empty);
            e.Handled = true;
            return;
        }

        if (_isDraggingEvent && e.InitialPressMouseButton == MouseButton.Left)
        {
            _isDraggingEvent = false;
            _dragEventId = null;
            e.Pointer.Capture(null);
            EventDragCompleted?.Invoke(this, EventArgs.Empty);
            e.Handled = true;
            return;
        }

        if (_isDraggingStageMechanic && e.InitialPressMouseButton == MouseButton.Left)
        {
            _isDraggingStageMechanic = false;
            _dragStageMechanicChangeId = null;
            e.Pointer.Capture(null);
            StageMechanicDragCompleted?.Invoke(this, EventArgs.Empty);
            e.Handled = true;
            return;
        }

        if (_isDraggingStudentMechanic && e.InitialPressMouseButton == MouseButton.Left)
        {
            _isDraggingStudentMechanic = false;
            _dragStudentMechanicTriggerId = null;
            e.Pointer.Capture(null);
            StudentMechanicDragCompleted?.Invoke(this, EventArgs.Empty);
            e.Handled = true;
            return;
        }

        if (_isDraggingCostMarker && e.InitialPressMouseButton == MouseButton.Left)
        {
            _isDraggingCostMarker = false;
            _dragCostMarkerId = null;
            e.Pointer.Capture(null);
            CostMarkerDragCompleted?.Invoke(this, EventArgs.Empty);
            e.Handled = true;
            return;
        }

        if (_isPanning && e.InitialPressMouseButton == MouseButton.Right)
        {
            _isPanning = false;
            e.Pointer.Capture(null);
            e.Handled = true;
            return;
        }

        base.OnPointerReleased(e);
    }

    private void UpdateObjectDragMovement(Point position)
    {
        var delta = position - _objectDragStartPosition;
        if (delta.X * delta.X + delta.Y * delta.Y >= 9)
        {
            _didMoveObjectDuringDrag = true;
        }
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        _isPanning = false;
        _isDraggingStudent = false;
        _dragStudentId = null;
        _studentDropIndex = -1;
        if (_isDraggingSkill)
        {
            _isDraggingSkill = false;
            _dragSkillId = null;
            SkillDragCompleted?.Invoke(this, EventArgs.Empty);
        }
        if (_isDraggingEvent)
        {
            _isDraggingEvent = false;
            _dragEventId = null;
            EventDragCompleted?.Invoke(this, EventArgs.Empty);
        }
        if (_isDraggingStageMechanic)
        {
            _isDraggingStageMechanic = false;
            _dragStageMechanicChangeId = null;
            StageMechanicDragCompleted?.Invoke(this, EventArgs.Empty);
        }
        if (_isDraggingStudentMechanic)
        {
            _isDraggingStudentMechanic = false;
            _dragStudentMechanicTriggerId = null;
            StudentMechanicDragCompleted?.Invoke(this, EventArgs.Empty);
        }
        if (_isDraggingCostMarker)
        {
            _isDraggingCostMarker = false;
            _dragCostMarkerId = null;
            CostMarkerDragCompleted?.Invoke(this, EventArgs.Empty);
        }
        base.OnPointerCaptureLost(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Delete &&
            (!string.IsNullOrWhiteSpace(_selectedSkillId) ||
             !string.IsNullOrWhiteSpace(_selectedEventId) ||
             !string.IsNullOrWhiteSpace(_selectedStageMechanicChangeId) ||
             !string.IsNullOrWhiteSpace(_selectedStudentMechanicTriggerId) ||
             _selectedCostMarker is not null))
        {
            if (_selectedCostMarker is not null)
            {
                CostMarkerDeleteRequested?.Invoke(
                    this,
                    new CostMarkerIdEventArgs(_selectedCostMarker.Id, _selectedCostMarker.Kind));
            }
            else if (_selectedBar is not null)
            {
                RequestDelete(_selectedBar);
            }
            ClearSelection();
            e.Handled = true;
            return;
        }

        if (e.KeyModifiers.HasFlag(KeyModifiers.Control) && e.Key == Key.Z)
        {
            UndoRequested?.Invoke(this, EventArgs.Empty);
            e.Handled = true;
            return;
        }

        if (e.KeyModifiers.HasFlag(KeyModifiers.Control) && e.Key == Key.Y)
        {
            RedoRequested?.Invoke(this, EventArgs.Empty);
            e.Handled = true;
            return;
        }

        base.OnKeyDown(e);
    }

    private void DrawAxis(
        DrawingContext context,
        TimelineViewModel model,
        double viewportWidth,
        double canvasHeight,
        IBrush textBrush,
        IBrush mutedBrush,
        Pen gridPen)
    {
        context.DrawLine(
            gridPen,
            new Point(LeftHeaderWidth, LanesTop - 1),
            new Point(LeftHeaderWidth + viewportWidth, LanesTop - 1));

        var step = SelectAxisStep(_pixelsPerSecond);
        var visibleEnd = _leftSecond + viewportWidth / _pixelsPerSecond;
        DrawFrameTicks(context, visibleEnd, gridPen);
        var firstTick = Math.Floor(_leftSecond / step) * step;
        for (var seconds = firstTick; seconds <= Math.Min(model.DurationSeconds, visibleEnd) + step * 0.001; seconds += step)
        {
            if (seconds < 0)
            {
                continue;
            }

            var x = TimeToX(seconds);
            context.DrawLine(gridPen, new Point(x, CostAreaHeight), new Point(x, canvasHeight));
            var countdown = Math.Max(0, model.DurationSeconds - seconds);
            DrawText(context, FormatTime(countdown, step), new Point(x + 4, CostAreaHeight + 2.5), 11, countdown < 0.0001 ? textBrush : mutedBrush);
        }
    }

    private void EnsureViewport(double durationSeconds, double viewportWidth)
    {
        var minScale = GetMinimumScale(durationSeconds, viewportWidth);
        if (double.IsNaN(_pixelsPerSecond) || _pixelsPerSecond < minScale)
        {
            _pixelsPerSecond = minScale;
        }

        _pixelsPerSecond = Math.Min(_pixelsPerSecond, MaxPixelsPerSecond);
        ClampViewport();
    }

    private void ClampViewport()
    {
        var model = Model;
        if (model is null || double.IsNaN(_pixelsPerSecond))
        {
            _leftSecond = 0;
            return;
        }

        CalculateEventLayout(model);

        var visibleSeconds = GetViewportWidth() / _pixelsPerSecond;
        var maxLeft = Math.Max(0, model.DurationSeconds - visibleSeconds);
        _leftSecond = Math.Clamp(_leftSecond, 0, maxLeft);
        var visibleLaneHeight = Math.Max(1, Bounds.Height - LanesTop);
        var maxVertical = Math.Max(0, GetLaneContentHeight(model) - visibleLaneHeight);
        _verticalOffset = Math.Clamp(_verticalOffset, 0, maxVertical);
        UpdateScrollMetrics(visibleSeconds, maxLeft, visibleLaneHeight, maxVertical);
    }

    private void UpdateHover(Point position)
    {
        _hoverPosition = position;
        _isHoveringTimeline = IsInTimelineViewport(position);
        _hoveredHeaderLane = !_isDraggingStudent && TryGetStudentHeader(position, out var lane) ? lane : null;
        InvalidateVisual();
    }

    private bool TryGetStudentHeader(Point position, out TimelineLaneViewModel lane)
    {
        var model = Model;
        if (model is not null && IsInStudentHeader(position) && position.X <= 110)
        {
            for (var index = 0; index < model.Lanes.Count; index++)
            {
                var candidate = model.Lanes[index];
                var isGroupStart = index == 0 || model.Lanes[index - 1].GroupKey != candidate.GroupKey;
                if (!isGroupStart || !candidate.IsStudentGroup)
                {
                    continue;
                }

                var y = GetLaneTop(model, index);
                var groupEndIndex = index + 1;
                while (groupEndIndex < model.Lanes.Count && model.Lanes[groupEndIndex].GroupKey == candidate.GroupKey)
                {
                    groupEndIndex++;
                }

                var height = 0d;
                for (var laneIndex = index; laneIndex < groupEndIndex; laneIndex++)
                {
                    height += GetLaneHeight(model.Lanes[laneIndex]);
                }

                if (new Rect(0, y, 110, Math.Max(MinimumStudentGroupHeight, height)).Contains(position))
                {
                    lane = candidate;
                    return true;
                }
            }
        }

        lane = null!;
        return false;
    }

    private void UpdateScrollMetrics(double visibleSeconds, double maxLeft, double visibleLaneHeight, double maxVertical)
    {
        var changed = Math.Abs(_viewportDuration - visibleSeconds) > 0.0001 ||
                      Math.Abs(_scrollMaximum - maxLeft) > 0.0001 ||
                      double.IsNaN(_lastNotifiedOffset) ||
                      Math.Abs(_lastNotifiedOffset - _leftSecond) > 0.0001 ||
                      Math.Abs(_verticalViewportHeight - visibleLaneHeight) > 0.0001 ||
                      Math.Abs(_verticalScrollMaximum - maxVertical) > 0.0001 ||
                      double.IsNaN(_lastNotifiedVerticalOffset) ||
                      Math.Abs(_lastNotifiedVerticalOffset - _verticalOffset) > 0.0001;
        _viewportDuration = visibleSeconds;
        _scrollMaximum = maxLeft;
        _verticalViewportHeight = visibleLaneHeight;
        _verticalScrollMaximum = maxVertical;
        if (changed)
        {
            _lastNotifiedOffset = _leftSecond;
            _lastNotifiedVerticalOffset = _verticalOffset;
            QueueViewportChanged();
        }
    }

    private void QueueViewportChanged()
    {
        if (_viewportNotificationPending)
        {
            return;
        }

        _viewportNotificationPending = true;
        DiagnosticLog.Write(
            $"TimelineCanvas.ViewportChanged queued | sequence={_modelChangeSequence}; " +
            $"horizontal={_leftSecond:0.###}/{_scrollMaximum:0.###}; " +
            $"vertical={_verticalOffset:0.###}/{_verticalScrollMaximum:0.###}; " +
            $"viewport={_viewportDuration:0.###}s");
        Dispatcher.UIThread.Post(
            () =>
            {
                _viewportNotificationPending = false;
                DiagnosticLog.Write($"TimelineCanvas.ViewportChanged dispatching | sequence={_modelChangeSequence}");
                ViewportChanged?.Invoke(this, EventArgs.Empty);
                DiagnosticLog.Write($"TimelineCanvas.ViewportChanged dispatched | sequence={_modelChangeSequence}");
            },
            DispatcherPriority.Background);
    }

    private bool IsInTimelineViewport(Point point) =>
        point.X >= LeftHeaderWidth &&
        point.X <= Bounds.Width - RightPadding &&
        point.Y >= 0 &&
        point.Y <= Bounds.Height;

    private bool IsInStudentHeader(Point point) =>
        point.X >= 0 &&
        point.X < LeftHeaderWidth &&
        point.Y >= LanesTop &&
        point.Y <= Bounds.Height;

    private double GetViewportWidth() => Math.Max(1, Bounds.Width - LeftHeaderWidth - RightPadding);

    private double TimeToX(double seconds) => LeftHeaderWidth + (seconds - _leftSecond) * _pixelsPerSecond;

    private double PointerTime(Point position) =>
        _leftSecond + (position.X - LeftHeaderWidth) / _pixelsPerSecond;

    private double GetLaneTop(TimelineViewModel model, int laneIndex)
    {
        var y = LanesTop - _verticalOffset;
        var index = 0;
        while (index < model.Lanes.Count)
        {
            var groupStart = index;
            var groupKey = model.Lanes[index].GroupKey;
            while (index < model.Lanes.Count && model.Lanes[index].GroupKey == groupKey)
            {
                if (index == laneIndex)
                {
                    var inGroupOffset = 0d;
                    for (var laneOffset = groupStart; laneOffset < index; laneOffset++)
                    {
                        inGroupOffset += GetLaneHeight(model.Lanes[laneOffset]);
                    }

                    return y + inGroupOffset;
                }

                index++;
            }

            var lanesHeight = 0d;
            for (var laneOffset = groupStart; laneOffset < index; laneOffset++)
            {
                lanesHeight += GetLaneHeight(model.Lanes[laneOffset]);
            }
            var groupHeight = !model.Lanes[groupStart].IsStudentGroup
                ? lanesHeight
                : model.Lanes[groupStart].IsCompact
                    ? Math.Max(MinimumStudentGroupHeight, lanesHeight)
                    : Math.Max(FullStudentGroupHeight, lanesHeight);
            y += groupHeight + GroupGap;
        }

        return y;
    }

    private double GetLaneContentHeight(TimelineViewModel model)
    {
        if (model.Lanes.Count == 0)
        {
            return 0;
        }

        var height = 0d;
        var index = 0;
        while (index < model.Lanes.Count)
        {
            var groupStart = index;
            var groupKey = model.Lanes[index].GroupKey;
            while (index < model.Lanes.Count && model.Lanes[index].GroupKey == groupKey)
            {
                index++;
            }

            var lanesHeight = 0d;
            for (var laneOffset = groupStart; laneOffset < index; laneOffset++)
            {
                lanesHeight += GetLaneHeight(model.Lanes[laneOffset]);
            }
            height += !model.Lanes[groupStart].IsStudentGroup
                ? lanesHeight
                : model.Lanes[groupStart].IsCompact
                    ? Math.Max(MinimumStudentGroupHeight, lanesHeight)
                    : Math.Max(FullStudentGroupHeight, lanesHeight);
            if (index < model.Lanes.Count)
            {
                height += GroupGap;
            }
        }

        return height;
    }

    private bool TryGetCompactToggle(Point position, out TimelineLaneViewModel lane)
    {
        var model = Model;
        if (model is not null && IsInStudentHeader(position))
        {
            for (var index = 0; index < model.Lanes.Count; index++)
            {
                var candidate = model.Lanes[index];
                var isGroupStart = index == 0 || model.Lanes[index - 1].GroupKey != candidate.GroupKey;
                if (!isGroupStart || !candidate.IsStudentGroup)
                {
                    continue;
                }

                var y = GetLaneTop(model, index);
                if (new Rect(40, y + 14, 64, 18).Contains(position))
                {
                    lane = candidate;
                    return true;
                }
            }
        }

        lane = null!;
        return false;
    }

    private bool TryGetStudentAvatar(Point position, out TimelineLaneViewModel lane)
    {
        var model = Model;
        if (model is not null && IsInStudentHeader(position))
        {
            for (var index = 0; index < model.Lanes.Count; index++)
            {
                var candidate = model.Lanes[index];
                var isGroupStart = index == 0 || model.Lanes[index - 1].GroupKey != candidate.GroupKey;
                if (!isGroupStart || !candidate.IsStudentGroup)
                {
                    continue;
                }

                var y = GetLaneTop(model, index);
                var iconSize = candidate.IsCompact ? 24 : 36;
                if (new Rect(4, y + 2, iconSize, iconSize).Contains(position))
                {
                    lane = candidate;
                    return true;
                }
            }
        }

        lane = null!;
        return false;
    }

    private int GetStudentInsertionIndex(TimelineViewModel model, double pointerY)
    {
        var studentGroupStarts = GetStudentGroupStarts(model);
        for (var studentIndex = 0; studentIndex < studentGroupStarts.Count; studentIndex++)
        {
            var laneIndex = studentGroupStarts[studentIndex];
            var top = GetLaneTop(model, laneIndex);
            var height = GetStudentGroupHeight(model, laneIndex);
            if (pointerY < top + height / 2)
            {
                return studentIndex;
            }
        }

        return studentGroupStarts.Count;
    }

    private double GetStudentInsertionY(TimelineViewModel model, int insertionIndex)
    {
        var studentGroupStarts = GetStudentGroupStarts(model);
        if (studentGroupStarts.Count == 0)
        {
            return LanesTop - _verticalOffset;
        }

        if (insertionIndex <= 0)
        {
            return GetLaneTop(model, studentGroupStarts[0]);
        }

        if (insertionIndex < studentGroupStarts.Count)
        {
            return GetLaneTop(model, studentGroupStarts[insertionIndex]) - GroupGap / 2;
        }

        var lastStart = studentGroupStarts[^1];
        return GetLaneTop(model, lastStart) + GetStudentGroupHeight(model, lastStart) + GroupGap / 2;
    }

    private static List<int> GetStudentGroupStarts(TimelineViewModel model)
    {
        var result = new List<int>();
        for (var index = 0; index < model.Lanes.Count; index++)
        {
            var lane = model.Lanes[index];
            var isGroupStart = index == 0 || model.Lanes[index - 1].GroupKey != lane.GroupKey;
            if (isGroupStart && lane.IsStudentGroup)
            {
                result.Add(index);
            }
        }
        return result;
    }

    private double GetStudentGroupHeight(TimelineViewModel model, int groupStart)
    {
        var groupKey = model.Lanes[groupStart].GroupKey;
        var lanesHeight = 0d;
        for (var index = groupStart; index < model.Lanes.Count && model.Lanes[index].GroupKey == groupKey; index++)
        {
            lanesHeight += GetLaneHeight(model.Lanes[index]);
        }

        return model.Lanes[groupStart].IsCompact
            ? Math.Max(MinimumStudentGroupHeight, lanesHeight)
            : Math.Max(FullStudentGroupHeight, lanesHeight);
    }

    private static double GetMinimumScale(double durationSeconds, double viewportWidth) =>
        viewportWidth / Math.Max(1, durationSeconds);

    private static double SelectAxisStep(double pixelsPerSecond)
    {
        double[] steps = [0.1, 0.2, 0.5, 1, 2, 5, 10, 30, 60, 120];
        foreach (var step in steps)
        {
            if (step * pixelsPerSecond >= 55)
            {
                return step;
            }
        }

        return steps[^1];
    }

    private static string FormatTime(double seconds, double step)
    {
        return TimeDisplayFormatter.Format(seconds);
    }

    private void DrawFrameTicks(DrawingContext context, double visibleEnd, Pen gridPen)
    {
        var pixelsPerFrame = _pixelsPerSecond / FramesPerSecond;
        if (pixelsPerFrame < 6)
        {
            return;
        }

        var firstFrame = Math.Max(0, (int)Math.Floor(_leftSecond * FramesPerSecond));
        var lastFrame = (int)Math.Ceiling(visibleEnd * FramesPerSecond);
        for (var frame = firstFrame; frame <= lastFrame; frame++)
        {
            var seconds = frame / FramesPerSecond;
            var x = TimeToX(seconds);
            var tickHeight = frame % 3 == 0 ? 10 : 5;
            context.DrawLine(
                gridPen,
                new Point(x, LanesTop - tickHeight - 1),
                new Point(x, LanesTop - 1));
        }
    }

    private void DrawHoverDetails(DrawingContext context, TimelineViewModel model, Rect bounds)
    {
        var rawSeconds = Math.Clamp(
            _leftSecond + (_hoverPosition.X - LeftHeaderWidth) / _pixelsPerSecond,
            0,
            model.DurationSeconds);
        var seconds = Math.Clamp(
            Math.Round(rawSeconds * FramesPerSecond, MidpointRounding.AwayFromZero) / FramesPerSecond,
            0,
            model.DurationSeconds);
        var x = TimeToX(seconds);
        var isLight = ActualThemeVariant == ThemeVariant.Light;
        var hoverPen = new Pen(
            new SolidColorBrush(Color.Parse(isLight ? "#577487" : "#D6E6F2")),
            1,
            new DashStyle([4, 3], 0));
        context.DrawLine(hoverPen, new Point(x, 0), new Point(x, bounds.Height));

        var countdownSeconds = ToCountdown(model, seconds);
        var cost = CostAt(model, seconds);
        var timeText = $"{TimeDisplayFormatter.FormatMilliseconds(countdownSeconds)} {cost:0.00}c";
        var boxWidth = Math.Ceiling(MeasureTextWidth(timeText, 11)) + 10;
        var timeOriginX = Math.Clamp(x - boxWidth / 2, LeftHeaderWidth, bounds.Width - RightPadding - boxWidth);
        context.DrawRectangle(
            new SolidColorBrush(Color.Parse(isLight ? "#F2FAFC" : "#253849")),
            new Pen(new SolidColorBrush(Color.Parse(isLight ? "#739AAF" : "#253849")), 1),
            new Rect(timeOriginX, CostAreaHeight + 2, boxWidth, 23),
            3,
            3);
        DrawText(
            context,
            timeText,
            new Point(timeOriginX + 5, CostAreaHeight + 5),
            11,
            isLight ? Brushes.Black : Brushes.White);

        var costMarker = HitTestCostMarker(model, _hoverPosition);
        var hit = HitTestBar(model, _hoverPosition);
        string[] lines;
        if (costMarker is not null)
        {
            lines = costMarker.Details.Split('\n');
        }
        else if (hit is not null && hit.Value.Bar.ShowInHoverTooltip)
        {
            lines = hit.Value.Bar.Details.Split('\n');
        }
        else
        {
            var active = model.Lanes
                .SelectMany(lane => lane.Bars
                    .Where(bar => bar.ShowInHoverTooltip &&
                                  bar.StartSecond <= seconds && bar.EndSecond >= seconds)
                    .Select(bar => new
                    {
                        Key = bar.Kind == TimelineBarKind.Buff && bar.TooltipIdentityKey is not null
                            ? $"buff:{bar.TooltipIdentityKey}"
                            : $"{lane.Name}\u001f{bar.Kind}\u001f{bar.StartSecond}\u001f{bar.Label}",
                        Text = $"{lane.Name}：{bar.Label}"
                    }))
                .GroupBy(item => item.Key, StringComparer.Ordinal)
                .Select(group => group.First().Text)
                .ToArray();
            lines = active.Length == 0
                ? [TimeDisplayFormatter.Format(countdownSeconds), "当前无事件或技能效果"]
                : [TimeDisplayFormatter.Format(countdownSeconds), .. active];
        }

        DrawInfoPanel(context, lines, bounds, _hoverPosition);
    }

    private (TimelineLaneViewModel Lane, TimelineBarViewModel Bar)? HitTestBar(TimelineViewModel model, Point position)
    {
        for (var index = 0; index < model.Lanes.Count; index++)
        {
            var lane = model.Lanes[index];
            var y = GetLaneTop(model, index);
            var laneHeight = GetLaneHeight(lane);
            if (position.Y < y || position.Y > y + laneHeight)
            {
                continue;
            }

            for (var barIndex = lane.Bars.Count - 1; barIndex >= 0; barIndex--)
            {
                var bar = lane.Bars[barIndex];
                if (GetBarHitRect(bar, y).Contains(position))
                {
                    return (lane, bar);
                }
            }
        }

        return null;
    }

    private Point? GetSelectedBarEditorAnchor()
    {
        if (_selectedBar is null || Model is not { } model)
        {
            return null;
        }

        return GetBarEditorAnchor(model, _selectedBar);
    }

    private Point? GetBarEditorAnchor(TimelineViewModel model, TimelineBarViewModel bar)
    {
        for (var index = 0; index < model.Lanes.Count; index++)
        {
            var lane = model.Lanes[index];
            if (!lane.Bars.Contains(bar))
            {
                continue;
            }

            var rect = GetBarRect(bar, GetLaneTop(model, index));
            return new Point(rect.Right, rect.Bottom);
        }

        return null;
    }

    private void RequestDelete(TimelineBarViewModel bar)
    {
        if (bar.Kind is TimelineBarKind.Ex or TimelineBarKind.Normal &&
            !string.IsNullOrWhiteSpace(bar.SourceSkillId))
        {
            SkillDeleteRequested?.Invoke(this, new SkillIdEventArgs(bar.SourceSkillId));
        }
        else if (bar.Kind == TimelineBarKind.Event && !string.IsNullOrWhiteSpace(bar.SourceEventId))
        {
            EventDeleteRequested?.Invoke(this, new EventIdEventArgs(bar.SourceEventId));
        }
        else if (bar.Kind == TimelineBarKind.StageMechanic &&
                 !string.IsNullOrWhiteSpace(bar.SourceStageMechanicChangeId))
        {
            StageMechanicDeleteRequested?.Invoke(this, new StageMechanicIdEventArgs(bar.SourceStageMechanicChangeId));
        }
        else if (bar.Kind == TimelineBarKind.StudentMechanic &&
                 !string.IsNullOrWhiteSpace(bar.SourceStudentMechanicTriggerId))
        {
            StudentMechanicDeleteRequested?.Invoke(this, new StudentMechanicIdEventArgs(bar.SourceStudentMechanicTriggerId));
        }
    }

    private void ClearSelection()
    {
        _selectedBar = null;
        _selectedSkillId = null;
        _selectedEventId = null;
        _selectedStageMechanicChangeId = null;
        _selectedStudentMechanicTriggerId = null;
        _selectedCostMarker = null;
        TimelineSelectionCleared?.Invoke(this, EventArgs.Empty);
        InvalidateVisual();
    }

    private void RefreshSelectedReferences()
    {
        var model = Model;
        if (model is null)
        {
            return;
        }

        if (_selectedCostMarker is not null)
        {
            _selectedCostMarker = (model.CostMarkers ?? []).FirstOrDefault(marker =>
                marker.Id == _selectedCostMarker.Id && marker.Kind == _selectedCostMarker.Kind);
        }

        if (!string.IsNullOrWhiteSpace(_selectedSkillId) ||
            !string.IsNullOrWhiteSpace(_selectedEventId) ||
            !string.IsNullOrWhiteSpace(_selectedStageMechanicChangeId) ||
            !string.IsNullOrWhiteSpace(_selectedStudentMechanicTriggerId))
        {
            _selectedBar = model.Lanes
                .SelectMany(lane => lane.Bars)
                .FirstOrDefault(bar =>
                    (!string.IsNullOrWhiteSpace(_selectedSkillId) && bar.SourceSkillId == _selectedSkillId) ||
                    (!string.IsNullOrWhiteSpace(_selectedEventId) && bar.SourceEventId == _selectedEventId) ||
                    (!string.IsNullOrWhiteSpace(_selectedStageMechanicChangeId) &&
                     bar.SourceStageMechanicChangeId == _selectedStageMechanicChangeId) ||
                    (!string.IsNullOrWhiteSpace(_selectedStudentMechanicTriggerId) &&
                     bar.SourceStudentMechanicTriggerId == _selectedStudentMechanicTriggerId));
        }
    }

    private void CalculateEventLayout(TimelineViewModel model)
    {
        _eventTrackByBar.Clear();
        _eventTrackCountByLane.Clear();

        foreach (var lane in model.Lanes.Where(candidate => candidate.Bars.Any(bar => bar.Kind == TimelineBarKind.Event)))
        {
            var occupiedRight = new[]
            {
                double.NegativeInfinity,
                double.NegativeInfinity,
                double.NegativeInfinity,
                double.NegativeInfinity
            };
            var highestTrack = 1;
            foreach (var bar in lane.Bars
                         .Where(candidate => candidate.Kind == TimelineBarKind.Event)
                         .OrderBy(candidate => candidate.StartSecond)
                         .ThenBy(candidate => candidate.EndSecond))
            {
                var startX = TimeToX(bar.StartSecond);
                var rawWidth = Math.Max(0, (bar.EndSecond - bar.StartSecond) * _pixelsPerSecond);
                var visualLeft = rawWidth < TriangleConversionThreshold ? startX - TriangleWidth / 2 : startX;
                var visualRight = rawWidth < TriangleConversionThreshold ? startX + TriangleWidth / 2 : startX + rawWidth;
                var labelLeft = rawWidth < TriangleConversionThreshold ? visualRight + 2 : visualLeft + 4;
                var labelRight = labelLeft + MeasureTextWidth(bar.Label, 9);

                var trackIndex = Array.FindIndex(occupiedRight, right => right + 4 <= visualLeft);
                if (trackIndex < 0)
                {
                    var earliestTextEnd = occupiedRight.Min();
                    trackIndex = Array.IndexOf(occupiedRight, earliestTextEnd);
                }

                _eventTrackByBar[bar] = trackIndex;
                occupiedRight[trackIndex] = Math.Max(occupiedRight[trackIndex], Math.Max(visualRight, labelRight));
                highestTrack = Math.Max(highestTrack, trackIndex);
            }

            _eventTrackCountByLane[lane] = Math.Clamp(highestTrack + 1, 2, 4);
        }
    }

    private Rect GetBarRect(TimelineBarViewModel bar, double laneY)
    {
        var x = TimeToX(bar.StartSecond);
        if (bar.Kind is TimelineBarKind.Ex or TimelineBarKind.Normal)
        {
            return new Rect(x, laneY, SkillMarkerWidth, LaneHeight);
        }

        if (bar.Kind is TimelineBarKind.StageMechanic or TimelineBarKind.StudentMechanic)
        {
            const double diamondSize = 12;
            var endX = TimeToX(bar.EndSecond);
            var left = Math.Min(x, endX);
            var right = Math.Max(x, endX);
            var mechanicY = laneY + (LaneHeight - diamondSize) / 2;
            return new Rect(
                left - diamondSize / 2,
                mechanicY,
                Math.Max(diamondSize, right - left + diamondSize),
                diamondSize);
        }

        var isCompactTrack = bar.Kind is TimelineBarKind.Buff or TimelineBarKind.Event;
        var height = isCompactTrack ? BuffTrackHeight : LaneHeight;
        var trackIndex = bar.Kind == TimelineBarKind.Event
            ? _eventTrackByBar.GetValueOrDefault(bar, 0)
            : bar.SubTrackIndex;
        var y = isCompactTrack ? laneY + trackIndex * BuffTrackHeight : laneY;
        if (ShouldDrawAsTriangle(bar))
        {
            return new Rect(
                x - TriangleWidth / 2,
                y + (height - TriangleHeight) / 2,
                TriangleWidth,
                TriangleHeight);
        }

        var width = (bar.EndSecond - bar.StartSecond) * _pixelsPerSecond;
        return new Rect(x, y, width, height);
    }

    private Rect GetBarHitRect(TimelineBarViewModel bar, double laneY)
    {
        var rect = GetBarRect(bar, laneY);
        if (bar.Kind is TimelineBarKind.StageMechanic or TimelineBarKind.StudentMechanic)
        {
            return rect.Inflate(new Thickness(4, 4));
        }

        if (bar.Kind != TimelineBarKind.Event)
        {
            return rect;
        }

        var labelLeft = ShouldDrawAsTriangle(bar) ? rect.Right + 2 : rect.Left + 4;
        var right = Math.Max(rect.Right, labelLeft + MeasureTextWidth(bar.Label, 9));
        return new Rect(rect.Left, rect.Top, right - rect.Left, rect.Height);
    }

    private bool ShouldDrawAsTriangle(TimelineBarViewModel bar) =>
        bar.Kind is not (TimelineBarKind.Ex or TimelineBarKind.Normal or TimelineBarKind.StageMechanic or TimelineBarKind.StudentMechanic) &&
        (bar.EndSecond - bar.StartSecond) * _pixelsPerSecond < TriangleConversionThreshold;

    private static void DrawUpwardTriangle(
        DrawingContext context,
        IBrush fill,
        Pen border,
        Rect bounds)
    {
        var geometry = new StreamGeometry();
        using (var geometryContext = geometry.Open())
        {
            geometryContext.BeginFigure(new Point(bounds.Center.X, bounds.Top), true);
            geometryContext.LineTo(new Point(bounds.Right, bounds.Bottom));
            geometryContext.LineTo(new Point(bounds.Left, bounds.Bottom));
            geometryContext.EndFigure(true);
        }
        context.DrawGeometry(fill, border, geometry);
    }

    private static void DrawStageMechanicChange(
        DrawingContext context,
        IBrush fill,
        Pen border,
        Rect bounds,
        bool isInterval)
    {
        const double diamondSize = 12;
        var centerY = bounds.Center.Y;
        var startX = bounds.Left + diamondSize / 2;
        var endX = bounds.Right - diamondSize / 2;
        if (isInterval && endX - startX > diamondSize)
        {
            context.DrawLine(border, new Point(startX, centerY), new Point(endX, centerY));
        }

        DrawDiamond(context, fill, border, new Point(startX, centerY), diamondSize);
        if (isInterval && Math.Abs(endX - startX) > 0.001)
        {
            DrawDiamond(context, fill, border, new Point(endX, centerY), diamondSize);
        }
    }

    private static void DrawDiamond(
        DrawingContext context,
        IBrush fill,
        Pen border,
        Point center,
        double size)
    {
        var half = size / 2;
        var geometry = new StreamGeometry();
        using (var geometryContext = geometry.Open())
        {
            geometryContext.BeginFigure(new Point(center.X, center.Y - half), true);
            geometryContext.LineTo(new Point(center.X + half, center.Y));
            geometryContext.LineTo(new Point(center.X, center.Y + half));
            geometryContext.LineTo(new Point(center.X - half, center.Y));
            geometryContext.EndFigure(true);
        }

        context.DrawGeometry(fill, border, geometry);
    }

    private void DrawVisibleBuffLabels(
        DrawingContext context,
        TimelineLaneViewModel lane,
        double laneY,
        double viewportWidth)
    {
        var viewportLeft = LeftHeaderWidth;
        var viewportRight = LeftHeaderWidth + viewportWidth;
        foreach (var track in lane.Bars
                     .Where(bar => bar.Kind == TimelineBarKind.Buff)
                     .GroupBy(bar => bar.SubTrackIndex))
        {
            var firstVisible = track
                .Select(bar => new { Bar = bar, Rect = GetBarRect(bar, laneY) })
                .Where(item => item.Rect.Right >= viewportLeft && item.Rect.Left <= viewportRight)
                .OrderBy(item => item.Bar.StartSecond)
                .FirstOrDefault();
            if (firstVisible is null)
            {
                continue;
            }

            var fillColor = firstVisible.Bar.FillColor ?? GetBarColor(TimelineBarKind.Buff);
            var labelOffset = ShouldDrawAsTriangle(firstVisible.Bar)
                ? MeasureTextWidth("字", 8)
                : 0;
            var origin = new Point(
                Math.Max(viewportLeft, firstVisible.Rect.X) + 4 + labelOffset,
                firstVisible.Rect.Y - 1);
            if (ShouldDrawAsTriangle(firstVisible.Bar) || firstVisible.Rect.X < viewportLeft)
            {
                DrawOutsideText(context, firstVisible.Bar.Label, origin, 8);
            }
            else
            {
                DrawText(context, firstVisible.Bar.Label, origin, 8, GetContrastingTextBrush(fillColor));
            }
        }
    }

    private void DrawInfoPanel(DrawingContext context, string[] lines, Rect bounds, Point anchor)
    {
        var isLight = ActualThemeVariant == ThemeVariant.Light;
        const double maxPanelWidth = 320;
        var naturalWidth = lines.Length == 0 ? 140 : lines.Max(line => MeasureTextWidth(line)) + 20;
        var panelWidth = Math.Clamp(naturalWidth, 140, maxPanelWidth);
        var wrappedLines = WrapLines(lines, panelWidth - 20);
        var visibleLines = wrappedLines.Length;
        var panelHeight = 18 + visibleLines * 18;
        var x = anchor.X + 16;
        if (x + panelWidth > bounds.Width - 8)
        {
            x = anchor.X - panelWidth - 16;
        }

        var minimumX = anchor.X < LeftHeaderWidth ? 4 : LeftHeaderWidth + 4;
        x = Math.Clamp(x, minimumX, Math.Max(minimumX, bounds.Width - panelWidth - 8));
        var y = Math.Clamp(anchor.Y + 16, LanesTop + 4, Math.Max(LanesTop + 4, bounds.Height - panelHeight - 8));
        var rect = new Rect(x, y, panelWidth, panelHeight);
        context.DrawRectangle(
            new SolidColorBrush(Color.Parse(isLight ? "#F2FAFC" : "#E6152029")),
            new Pen(new SolidColorBrush(Color.Parse(isLight ? "#739AAF" : "#567186")), 1),
            rect,
            4,
            4);

        for (var index = 0; index < visibleLines; index++)
        {
            DrawText(
                context,
                wrappedLines[index],
                new Point(x + 10, y + 8 + index * 18),
                12,
                isLight ? Brushes.Black : Brushes.White);
        }
    }

    private void DrawDragTimePanel(DrawingContext context, Rect bounds)
    {
        var isLight = ActualThemeVariant == ThemeVariant.Light;
        var countdownSeconds = Model is { } model ? ToCountdown(model, _dragAlignedSeconds) : 0;
        var text = $"对齐倒计时 {TimeDisplayFormatter.Format(countdownSeconds)}";
        var width = Math.Max(92, MeasureTextWidth(text) + 20);
        const double height = 34;
        var x = _hoverPosition.X + 16;
        if (x + width > bounds.Width - 8)
        {
            x = _hoverPosition.X - width - 16;
        }
        x = Math.Clamp(x, LeftHeaderWidth + 4, Math.Max(LeftHeaderWidth + 4, bounds.Width - width - 8));
        var y = Math.Clamp(
            _hoverPosition.Y + 16,
            LanesTop + 4,
            Math.Max(LanesTop + 4, bounds.Height - height - 8));
        context.DrawRectangle(
            new SolidColorBrush(Color.Parse(isLight ? "#F2FAFC" : "#F0152029")),
            new Pen(new SolidColorBrush(Color.Parse(isLight ? "#739AAF" : "#6D8799")), 1),
            new Rect(x, y, width, height),
            4,
            4);
        DrawText(context, text, new Point(x + 10, y + 8), 12, isLight ? Brushes.Black : Brushes.White);
    }

    private void DrawCreatePreview(DrawingContext context, TimelineViewModel model)
    {
        var x = TimeToX(_dragAlignedSeconds);
        using (context.PushClip(new Rect(
                   LeftHeaderWidth,
                   0,
                   GetViewportWidth(),
                   Bounds.Height)))
        {
            if (_createPreviewKind is TimelineCreatePreviewKind.RecoveryRate or TimelineCreatePreviewKind.DirectCostChange)
            {
                const double size = 8;
                var minCost = ClampCostFloor(model);
                var y = CostToY(CostAt(model, _dragAlignedSeconds), minCost, model.MaxCost);
                var color = _createPreviewKind == TimelineCreatePreviewKind.RecoveryRate
                    ? Color.Parse("#B04FA9DC")
                    : Color.Parse("#B065B96E");
                var brush = new SolidColorBrush(color);
                var pen = new Pen(Brushes.White, 1);
                if (_createPreviewKind == TimelineCreatePreviewKind.RecoveryRate)
                {
                    context.DrawEllipse(brush, pen, new Point(x, y), size / 2, size / 2);
                }
                else
                {
                    DrawUpwardTriangle(
                        context,
                        brush,
                        pen,
                        new Rect(x - size / 2, y - size * 0.8660254037844386 / 2, size, size * 0.8660254037844386));
                }
                return;
            }

            var isEx = _createPreviewKind is TimelineCreatePreviewKind.Ex or
                TimelineCreatePreviewKind.ExMinusOne or TimelineCreatePreviewKind.ExHalf;
            var lane = model.Lanes.FirstOrDefault(candidate =>
                candidate.GroupKey == _createStudentId &&
                candidate.SubLaneLabel == (isEx ? "EX" : "NS"));
            lane ??= model.Lanes.FirstOrDefault(candidate => candidate.GroupKey == _createStudentId);
            if (lane is null)
            {
                return;
            }

            var laneIndex = model.Lanes.ToList().IndexOf(lane);
            var yTop = GetLaneTop(model, laneIndex);
            var baseColor = lane.GroupColor ?? Color.Parse("#50718A");
            var fill = new SolidColorBrush(Color.FromArgb(176, baseColor.R, baseColor.G, baseColor.B));
            var typeColor = GetBarColor(isEx ? TimelineBarKind.Ex : TimelineBarKind.Normal);
            var rect = new Rect(x, yTop, SkillMarkerWidth, LaneHeight);
            context.DrawRectangle(fill, new Pen(new SolidColorBrush(typeColor), 2), rect);
            DrawText(context, _createPreviewLabel, new Point(rect.X + 1, rect.Y + 1), 10, GetContrastingTextBrush(baseColor));
        }
    }

    private void DrawCostCurve(DrawingContext context, TimelineViewModel model, double viewportWidth)
    {
        if (model.CostPoints.Count < 2)
        {
            return;
        }

        var minCost = ClampCostFloor(model);
        var visibleEnd = _leftSecond + viewportWidth / _pixelsPerSecond;
        var startIndex = Math.Clamp((int)Math.Floor(_leftSecond * FramesPerSecond), 0, model.CostPoints.Count - 1);
        var endIndex = Math.Clamp((int)Math.Ceiling(visibleEnd * FramesPerSecond), 0, model.CostPoints.Count - 1);
        var pen = new Pen(new SolidColorBrush(Color.Parse("#E6B85C")), 1);
        Point? previous = null;
        var lastDrawnX = double.NegativeInfinity;

        DrawCostReferenceLine(context, viewportWidth, 0, minCost, model.MaxCost, "#40515E");
        DrawCostReferenceLine(context, viewportWidth, model.MaxCost, minCost, model.MaxCost, "#536675");

        for (var index = startIndex; index <= endIndex; index++)
        {
            var point = model.CostPoints[index];
            var x = TimeToX(point.Second);
            if (index != endIndex && x - lastDrawnX < 1)
            {
                continue;
            }

            var y = CostToY(point.Cost, minCost, model.MaxCost);
            var current = new Point(x, y);
            if (previous is { } prior)
            {
                context.DrawLine(pen, prior, current);
            }

            previous = current;
            lastDrawnX = x;
        }

        context.DrawLine(
            new Pen(new SolidColorBrush(Color.Parse("#3A4650")), 1),
            new Point(LeftHeaderWidth, CostAreaHeight - 1),
            new Point(LeftHeaderWidth + viewportWidth, CostAreaHeight - 1));
    }

    private void DrawCostMarkers(DrawingContext context, TimelineViewModel model)
    {
        var isLight = ActualThemeVariant == ThemeVariant.Light;
        foreach (var marker in model.CostMarkers ?? [])
        {
            var bounds = GetCostMarkerBounds(model, marker);
            var isSelected = _selectedCostMarker?.Id == marker.Id &&
                             _selectedCostMarker.Kind == marker.Kind;
            var isDragged = _isDraggingCostMarker &&
                            _dragCostMarkerId == marker.Id &&
                            _dragCostMarkerKind == marker.Kind;
            var color = marker.IsStageMechanic
                ? StageMechanicFillColor
                : marker.Kind == TimelineCostMarkerKind.RecoveryRate
                    ? Color.Parse("#4FA9DC")
                    : marker.Value >= 0
                        ? Color.Parse("#65B96E")
                        : Color.Parse("#E06464");
            var brush = new SolidColorBrush(color);
            var borderColor = marker.IsStageMechanic
                ? isLight ? Colors.Black : Colors.White
                : Color.Parse("#DDE8EF");
            var borderWidth = (isSelected ? 2d : 1d) * (marker.IsStageMechanic ? 0.5 : 1);
            var pen = new Pen(new SolidColorBrush(borderColor), borderWidth);

            if (marker.Kind == TimelineCostMarkerKind.RecoveryRate)
            {
                context.DrawEllipse(brush, pen, bounds.Center, bounds.Width / 2, bounds.Height / 2);
            }
            else
            {
                DrawUpwardTriangle(context, brush, pen, bounds);
            }

        }
    }

    private Rect GetCostMarkerBounds(TimelineViewModel model, TimelineCostMarkerViewModel marker)
    {
        const double size = 6;
        var minCost = ClampCostFloor(model);
        var x = TimeToX(marker.Second);
        var y = CostToY(CostAt(model, marker.Second), minCost, model.MaxCost);
        var height = marker.Kind == TimelineCostMarkerKind.RecoveryRate
            ? size
            : size * 0.8660254037844386;
        return new Rect(x - size / 2, y - height / 2, size, height);
    }

    private static Rect GetCostMarkerDeleteButtonRect(Rect markerBounds) =>
        new(markerBounds.Right + 4, markerBounds.Center.Y - 7, 14, 14);

    private TimelineCostMarkerViewModel? HitTestCostMarker(TimelineViewModel model, Point position)
    {
        if (position.Y > CostAreaHeight)
        {
            return null;
        }

        return (model.CostMarkers ?? [])
            .Reverse()
            .FirstOrDefault(marker => GetCostMarkerHitBounds(model, marker).Contains(position));
    }

    private Rect GetCostMarkerHitBounds(TimelineViewModel model, TimelineCostMarkerViewModel marker)
    {
        var visualBounds = GetCostMarkerBounds(model, marker);
        return new Rect(
            visualBounds.Center.X - visualBounds.Width * .75,
            visualBounds.Center.Y - visualBounds.Height * .75,
            visualBounds.Width * 1.5,
            visualBounds.Height * 1.5);
    }

    private bool TryHitSelectedCostMarkerDelete(
        TimelineViewModel model,
        Point position,
        out TimelineCostMarkerViewModel marker)
    {
        if (_selectedCostMarker is not null)
        {
            var current = (model.CostMarkers ?? []).FirstOrDefault(item =>
                item.Id == _selectedCostMarker.Id && item.Kind == _selectedCostMarker.Kind);
            if (current is not null &&
                GetCostMarkerDeleteButtonRect(GetCostMarkerBounds(model, current)).Contains(position))
            {
                marker = current;
                return true;
            }
        }

        marker = null!;
        return false;
    }

    private static double CostToY(double cost, double minCost, double maxCost)
    {
        var range = Math.Max(1, maxCost - minCost);
        var visibleCost = Math.Clamp(cost, minCost, maxCost);
        var ratio = (visibleCost - minCost) / range;
        return CostAreaHeight - 8 - ratio * (CostAreaHeight - 16);
    }

    private static void DrawCostReferenceLine(
        DrawingContext context,
        double viewportWidth,
        double cost,
        double minCost,
        double maxCost,
        string color)
    {
        var y = CostToY(cost, minCost, maxCost);
        context.DrawLine(
            new Pen(new SolidColorBrush(Color.Parse(color)), 1),
            new Point(LeftHeaderWidth, y),
            new Point(LeftHeaderWidth + viewportWidth, y));
    }

    private static double CostAt(TimelineViewModel model, double seconds)
    {
        if (model.CostPoints.Count == 0)
        {
            return 0;
        }

        var index = Math.Clamp(
            (int)Math.Round(seconds * FramesPerSecond, MidpointRounding.AwayFromZero),
            0,
            model.CostPoints.Count - 1);
        return model.CostPoints[index].Cost;
    }

    private static double ToCountdown(TimelineViewModel model, double elapsedSeconds) =>
        Math.Clamp(model.DurationSeconds - elapsedSeconds, 0, model.DurationSeconds);

    private static double ClampCostFloor(TimelineViewModel model)
    {
        var actualMinimum = model.CostPoints.Count == 0
            ? 0
            : model.CostPoints.Min(point => point.Cost);
        return Math.Clamp(actualMinimum, -5, 0);
    }

    private static double MeasureTextWidth(string text, double fontSize = 12)
    {
        var formatted = new FormattedText(
            text,
            CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight,
            new Typeface("Segoe UI"),
            fontSize,
            Brushes.White);
        return formatted.Width;
    }

    private static string[] WrapLines(string[] lines, double maxWidth)
    {
        var result = new System.Collections.Generic.List<string>();
        foreach (var sourceLine in lines)
        {
            if (MeasureTextWidth(sourceLine) <= maxWidth)
            {
                result.Add(sourceLine);
                continue;
            }

            var remaining = sourceLine;
            while (remaining.Length > 0)
            {
                var length = 1;
                while (length < remaining.Length && MeasureTextWidth(remaining[..(length + 1)]) <= maxWidth)
                {
                    length++;
                }

                result.Add(remaining[..length]);
                remaining = remaining[length..];
            }
        }

        return result.ToArray();
    }

    private static Color GetBarColor(TimelineBarKind kind) =>
        kind switch
        {
            TimelineBarKind.Ex => Color.Parse("#3E7BB6"),
            TimelineBarKind.Normal => Color.Parse("#5C8A47"),
            TimelineBarKind.Buff => Color.Parse("#8C63B8"),
            TimelineBarKind.Damage => Color.Parse("#C66B4E"),
            TimelineBarKind.Hit => Color.Parse("#E08A5B"),
            TimelineBarKind.Event => Color.Parse("#A65E4B"),
            TimelineBarKind.StageMechanic => StageMechanicFillColor,
            _ => Colors.Gray
        };

    private static IBrush GetContrastingTextBrush(Color color)
    {
        var luminance = (0.2126 * color.R + 0.7152 * color.G + 0.0722 * color.B) / 255;
        return luminance > 0.58 ? Brushes.Black : Brushes.White;
    }

    private double GetLaneHeight(TimelineLaneViewModel lane)
    {
        if (lane.GroupKey == "events")
        {
            var eventTrackCount = _eventTrackCountByLane.GetValueOrDefault(lane, 2);
            return Math.Clamp(eventTrackCount, 2, 4) * BuffTrackHeight;
        }

        if (!lane.Bars.Any(bar => bar.Kind == TimelineBarKind.Buff))
        {
            return LaneHeight;
        }

        var buffTrackCount = lane.Bars.Max(bar => bar.SubTrackIndex) + 1;
        return Math.Max(LaneHeight, buffTrackCount * BuffTrackHeight);
    }

    private static void DrawText(DrawingContext context, string text, Point origin, double size, IBrush brush)
    {
        var formatted = new FormattedText(
            text,
            CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight,
            new Typeface("Segoe UI"),
            size,
            brush);
        context.DrawText(formatted, origin);
    }

    private void DrawOutsideText(DrawingContext context, string text, Point origin, double size)
    {
        var isLight = ActualThemeVariant == ThemeVariant.Light;
        var halo = isLight ? Brushes.White : Brushes.Black;
        var foreground = new SolidColorBrush(Color.Parse(isLight ? "#203846" : "#F4F7FA"));
        const double offset = 0.7;
        DrawText(context, text, new Point(origin.X - offset, origin.Y), size, halo);
        DrawText(context, text, new Point(origin.X + offset, origin.Y), size, halo);
        DrawText(context, text, new Point(origin.X, origin.Y - offset), size, halo);
        DrawText(context, text, new Point(origin.X, origin.Y + offset), size, halo);
        DrawText(context, text, origin, size, foreground);
    }
}

public sealed class StudentCompactChangedEventArgs(string studentId, bool isCompact) : EventArgs
{
    public string StudentId { get; } = studentId;

    public bool IsCompact { get; } = isCompact;
}

public sealed class StudentReorderEventArgs(string studentId, int insertionIndex) : EventArgs
{
    public string StudentId { get; } = studentId;

    public int InsertionIndex { get; } = insertionIndex;
}

public sealed class TimelineBarEventArgs(TimelineBarViewModel bar, Point anchor) : EventArgs
{
    public TimelineBarViewModel Bar { get; } = bar;

    public Point Anchor { get; } = anchor;
}

public sealed class SkillDragEventArgs(string skillId, double seconds) : EventArgs
{
    public string SkillId { get; } = skillId;

    public double Seconds { get; } = seconds;
}

public sealed class EventDragEventArgs(string eventId, double seconds) : EventArgs
{
    public string EventId { get; } = eventId;

    public double Seconds { get; } = seconds;
}

public sealed class StageMechanicDragEventArgs(string changeId, double seconds) : EventArgs
{
    public string ChangeId { get; } = changeId;

    public double Seconds { get; } = seconds;
}

public sealed class StudentMechanicDragEventArgs(string triggerId, double seconds) : EventArgs
{
    public string TriggerId { get; } = triggerId;

    public double Seconds { get; } = seconds;
}

public sealed class SkillIdEventArgs(string skillId) : EventArgs
{
    public string SkillId { get; } = skillId;
}

public sealed class EventIdEventArgs(string eventId) : EventArgs
{
    public string EventId { get; } = eventId;
}

public sealed class StageMechanicIdEventArgs(string changeId) : EventArgs
{
    public string ChangeId { get; } = changeId;
}

public sealed class StudentMechanicIdEventArgs(string triggerId) : EventArgs
{
    public string TriggerId { get; } = triggerId;
}

public sealed class CostMarkerEventArgs(TimelineCostMarkerViewModel marker, Point anchor) : EventArgs
{
    public TimelineCostMarkerViewModel Marker { get; } = marker;

    public Point Anchor { get; } = anchor;
}

public sealed class CostMarkerDragEventArgs(
    string markerId,
    TimelineCostMarkerKind kind,
    double seconds) : EventArgs
{
    public string MarkerId { get; } = markerId;

    public TimelineCostMarkerKind Kind { get; } = kind;

    public double Seconds { get; } = seconds;
}

public sealed class CostMarkerIdEventArgs(string markerId, TimelineCostMarkerKind kind) : EventArgs
{
    public string MarkerId { get; } = markerId;

    public TimelineCostMarkerKind Kind { get; } = kind;
}
