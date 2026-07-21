using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using BATL2.Core.Domain;
using BATL2.Desktop.Controls;
using BATL2.Desktop.ViewModels;
using BATL2.Desktop.Services;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace BATL2.Desktop.Views;

public partial class MissionPageView : UserControl
{
    private const string StageFilesPath = "mission_files";
    private const string PlanFilesPath = "plan_files";
    private readonly Dictionary<TextBox, string> _lastValidNumericText = [];
    private bool _isNormalizingText;
    private bool _isSynchronizingTimelineScrollBar;
    private Control? _createDragSource;
    private string? _createDragTag;
    private bool _isCreateDragging;
    private Border? _draggedInitialCardOrderCard;
    private InitialCardOrderStudentViewModel? _draggedInitialCardOrderStudent;
    private Point _initialCardOrderDragStart;
    private bool _isInitialCardOrderDragging;
    private bool _suppressApplyOnTimelineSelectionClear;
    private bool _suppressSelectedTimelineEditorApply;

    public MissionPageView()
    {
        InitializeComponent();
        AddHandler(PointerPressedEvent, OnPagePointerPressed, RoutingStrategies.Tunnel);
        MissionTimeline.ViewportChanged += (_, _) =>
        {
            SynchronizeTimelineScrollBar();
            if (GetMission() is { } mission)
            {
                mission.SnapSeconds = MissionTimeline.SuggestedSnapSeconds;
            }
        };
        MissionTimeline.StudentCompactChanged += OnStudentCompactChanged;
        MissionTimeline.StudentReorderRequested += OnStudentReorderRequested;
        MissionTimeline.TimelineBarSelected += OnTimelineBarSelected;
        MissionTimeline.TimelineSelectionCleared += (_, _) =>
        {
            if (GetMission() is { } mission)
            {
                if (!_suppressApplyOnTimelineSelectionClear && mission.HasSelectedTimelineObject)
                {
                    mission.ApplySelectedTimelineObjectEdits();
                }
                mission.ClearTimelineSelection();
            }
            TimelineEditorOverlay.IsVisible = false;
        };
        MissionTimeline.SkillDragStarted += OnSkillDragStarted;
        MissionTimeline.SkillDragChanged += OnSkillDragChanged;
        MissionTimeline.SkillDragCompleted += OnSkillDragCompleted;
        MissionTimeline.SkillDeleteRequested += OnSkillDeleteRequested;
        MissionTimeline.EventDragStarted += OnEventDragStarted;
        MissionTimeline.EventDragChanged += OnEventDragChanged;
        MissionTimeline.EventDragCompleted += OnSkillDragCompleted;
        MissionTimeline.EventDeleteRequested += OnEventDeleteRequested;
        MissionTimeline.StageMechanicDragStarted += OnStageMechanicDragStarted;
        MissionTimeline.StageMechanicDragChanged += OnStageMechanicDragChanged;
        MissionTimeline.StageMechanicDragCompleted += OnSkillDragCompleted;
        MissionTimeline.StageMechanicDeleteRequested += OnStageMechanicDeleteRequested;
        MissionTimeline.StudentMechanicDragStarted += OnStudentMechanicDragStarted;
        MissionTimeline.StudentMechanicDragChanged += OnStudentMechanicDragChanged;
        MissionTimeline.StudentMechanicDragCompleted += OnSkillDragCompleted;
        MissionTimeline.StudentMechanicDeleteRequested += OnStudentMechanicDeleteRequested;
        MissionTimeline.CostMarkerSelected += OnCostMarkerSelected;
        MissionTimeline.CostMarkerDragStarted += OnCostMarkerDragStarted;
        MissionTimeline.CostMarkerDragChanged += OnCostMarkerDragChanged;
        MissionTimeline.CostMarkerDragCompleted += OnSkillDragCompleted;
        MissionTimeline.CostMarkerDeleteRequested += OnCostMarkerDeleteRequested;
        MissionTimeline.UndoRequested += (_, _) => UndoSkillEditWithEditorRefresh();
        MissionTimeline.RedoRequested += (_, _) => RedoSkillEditWithEditorRefresh();
        TimelineHorizontalScrollBar.PropertyChanged += OnTimelineScrollBarPropertyChanged;
    }

    private MissionPageViewModel? GetMission() =>
        DataContext is MainWindowViewModel viewModel ? viewModel.Mission : null;

    private async void OnOpenStageFileClick(object? sender, RoutedEventArgs args)
    {
        if (GetMission() is not { } mission || TopLevel.GetTopLevel(this) is not { } topLevel)
        {
            return;
        }

        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "读取关卡文件",
            AllowMultiple = false,
            SuggestedStartLocation = await FilePickerLocationTracker.ResolveStartFolderAsync(topLevel, StageFilesPath),
            FileTypeFilter =
            [
                new FilePickerFileType("BATL2 关卡文件")
                {
                    Patterns = ["*.json"],
                    MimeTypes = ["application/json"]
                },
                FilePickerFileTypes.All
            ]
        });
        if (files.Count > 0 && files[0].TryGetLocalPath() is { } path)
        {
            FilePickerLocationTracker.RememberSelectedFile(StageFilesPath, path);
            mission.LoadStageProfile(path);
        }
    }

    private void OnTimelineBarSelected(object? sender, TimelineBarEventArgs args)
    {
        if (GetMission() is { } mission)
        {
            if (mission.HasSelectedTimelineObject)
            {
                mission.ApplySelectedTimelineObjectEdits();
            }
            mission.SelectTimelineObject(args.Bar);
        }
        ShowTimelineEditor(args.Anchor);
    }

    private void OnSkillDragStarted(object? sender, SkillDragEventArgs args)
    {
        TimelineEditorOverlay.IsVisible = false;
        GetMission()?.BeginSkillDrag(args.SkillId);
    }

    private void OnSkillDragChanged(object? sender, SkillDragEventArgs args)
    {
        var mission = GetMission();
        mission?.MoveSkillCast(args.SkillId, args.Seconds);
        if (mission?.GetSkillCastTime(args.SkillId) is { } alignedSeconds)
        {
            MissionTimeline.SetDragAlignedSeconds(alignedSeconds);
        }
    }

    private void OnSkillDragCompleted(object? sender, EventArgs args)
    {
        GetMission()?.CompleteSkillDrag();
        if (MissionTimeline.LastObjectDragWasMovement)
        {
            _suppressApplyOnTimelineSelectionClear = true;
            try
            {
                MissionTimeline.ClearTimelineSelection();
            }
            finally
            {
                _suppressApplyOnTimelineSelectionClear = false;
            }
            TimelineEditorOverlay.IsVisible = false;
        }
        else
        {
            ShowTimelineEditor(MissionTimeline.EditorAnchor);
        }
    }

    private void OnSkillDeleteRequested(object? sender, SkillIdEventArgs args) =>
        GetMission()?.DeleteSkillCast(args.SkillId);

    private void OnEventDragStarted(object? sender, EventDragEventArgs args)
    {
        TimelineEditorOverlay.IsVisible = false;
        GetMission()?.BeginEventDrag(args.EventId);
    }

    private void OnEventDragChanged(object? sender, EventDragEventArgs args)
    {
        var mission = GetMission();
        mission?.MoveMissionEvent(args.EventId, args.Seconds);
        if (mission?.GetMissionEventStartTime(args.EventId) is { } alignedSeconds)
        {
            MissionTimeline.SetDragAlignedSeconds(alignedSeconds);
        }
    }

    private void OnEventDeleteRequested(object? sender, EventIdEventArgs args) =>
        GetMission()?.DeleteMissionEvent(args.EventId);

    private void OnStageMechanicDragStarted(object? sender, StageMechanicDragEventArgs args)
    {
        TimelineEditorOverlay.IsVisible = false;
        GetMission()?.BeginStageMechanicDrag(args.ChangeId);
    }

    private void OnStageMechanicDragChanged(object? sender, StageMechanicDragEventArgs args)
    {
        var mission = GetMission();
        mission?.MoveStageMechanicChange(args.ChangeId, args.Seconds);
        if (mission?.GetStageMechanicChangeStartTime(args.ChangeId) is { } alignedSeconds)
        {
            MissionTimeline.SetDragAlignedSeconds(alignedSeconds);
        }
    }

    private void OnStageMechanicDeleteRequested(object? sender, StageMechanicIdEventArgs args) =>
        GetMission()?.DeleteStageMechanicChange(args.ChangeId);

    private void OnStudentMechanicDragStarted(object? sender, StudentMechanicDragEventArgs args)
    {
        TimelineEditorOverlay.IsVisible = false;
        GetMission()?.BeginStudentMechanicTriggerDrag(args.TriggerId);
    }

    private void OnStudentMechanicDragChanged(object? sender, StudentMechanicDragEventArgs args)
    {
        var mission = GetMission();
        mission?.MoveStudentMechanicTrigger(args.TriggerId, args.Seconds);
        if (mission?.GetStudentMechanicTriggerTime(args.TriggerId) is { } alignedSeconds)
        {
            MissionTimeline.SetDragAlignedSeconds(alignedSeconds);
        }
    }

    private void OnStudentMechanicDeleteRequested(object? sender, StudentMechanicIdEventArgs args) =>
        GetMission()?.DeleteStudentMechanicTrigger(args.TriggerId);

    private void OnCostMarkerSelected(object? sender, CostMarkerEventArgs args)
    {
        if (GetMission() is { } mission)
        {
            if (mission.HasSelectedTimelineObject)
            {
                mission.ApplySelectedTimelineObjectEdits();
            }
            mission.SelectCostMarker(args.Marker);
        }
        ShowTimelineEditor(args.Anchor);
    }

    private void OnCostMarkerDragStarted(object? sender, CostMarkerDragEventArgs args)
    {
        TimelineEditorOverlay.IsVisible = false;
        GetMission()?.BeginCostMarkerDrag(args.MarkerId, args.Kind);
    }

    private void OnCostMarkerDragChanged(object? sender, CostMarkerDragEventArgs args)
    {
        var mission = GetMission();
        mission?.MoveCostMarker(args.MarkerId, args.Kind, args.Seconds);
        if (mission?.GetCostMarkerTime(args.MarkerId, args.Kind) is { } alignedSeconds)
        {
            MissionTimeline.SetDragAlignedSeconds(alignedSeconds);
        }
    }

    private void OnCostMarkerDeleteRequested(object? sender, CostMarkerIdEventArgs args)
    {
        if (args.Kind == TimelineCostMarkerKind.RecoveryRate)
        {
            GetMission()?.DeleteCostCheckpoint(args.MarkerId);
        }
        else
        {
            GetMission()?.DeleteDirectCostChange(args.MarkerId);
        }
    }

    private void OnStudentCompactChanged(object? sender, StudentCompactChangedEventArgs args)
    {
        if (DataContext is MainWindowViewModel viewModel)
        {
            viewModel.Mission.SetStudentCompact(args.StudentId, args.IsCompact);
        }
    }

    private void OnStudentReorderRequested(object? sender, StudentReorderEventArgs args) =>
        GetMission()?.MoveStudent(args.StudentId, args.InsertionIndex);

    private void OnAutoConfigureInitialCardOrderClick(object? sender, RoutedEventArgs args) =>
        GetMission()?.AutoConfigureInitialCardOrder();

    private async void OnOpenCardOrderSimulationClick(object? sender, RoutedEventArgs args)
    {
        if (GetMission() is not { } mission || TopLevel.GetTopLevel(this) is not Window owner)
        {
            return;
        }

        var window = new CardOrderSimulationWindow
        {
            DataContext = mission.BuildOrdinaryCardOrderSimulation()
        };
        ApplyDialogTheme(window, owner);
        await window.ShowDialog(owner);
    }

    private void OnInitialCardOrderPointerPressed(object? sender, PointerPressedEventArgs args)
    {
        if (sender is not Border { Tag: InitialCardOrderStudentViewModel item } card)
        {
            return;
        }

        var point = args.GetCurrentPoint(card);
        if (!point.Properties.IsLeftButtonPressed)
        {
            return;
        }

        _draggedInitialCardOrderCard = card;
        _draggedInitialCardOrderStudent = item;
        _initialCardOrderDragStart = args.GetPosition(InitialCardOrderDragSurface);
        _isInitialCardOrderDragging = false;
        InitialCardOrderInsertionLine.IsVisible = false;
        args.Pointer.Capture(card);
        args.Handled = true;
    }

    private void OnInitialCardOrderPointerMoved(object? sender, PointerEventArgs args)
    {
        if (_draggedInitialCardOrderCard is null || _draggedInitialCardOrderStudent is null)
        {
            return;
        }

        var point = args.GetCurrentPoint(_draggedInitialCardOrderCard);
        if (!point.Properties.IsLeftButtonPressed)
        {
            return;
        }

        var position = args.GetPosition(InitialCardOrderDragSurface);
        if (!_isInitialCardOrderDragging &&
            Math.Abs(position.Y - _initialCardOrderDragStart.Y) < 4 &&
            Math.Abs(position.X - _initialCardOrderDragStart.X) < 4)
        {
            return;
        }

        _isInitialCardOrderDragging = true;
        _draggedInitialCardOrderCard.Opacity = 0.55;
        UpdateInitialCardOrderInsertionLine(position.X);
        args.Handled = true;
    }

    private void OnInitialCardOrderPointerReleased(object? sender, PointerReleasedEventArgs args)
    {
        if (_draggedInitialCardOrderCard is null || _draggedInitialCardOrderStudent is null)
        {
            ResetInitialCardOrderDrag();
            return;
        }

        if (_isInitialCardOrderDragging && GetMission() is { } mission)
        {
            var pointerX = args.GetPosition(InitialCardOrderDragSurface).X;
            var insertionIndex = GetInitialCardOrderInsertionIndex(pointerX, out _);
            mission.MoveInitialCardOrderStudent(_draggedInitialCardOrderStudent.Id, insertionIndex);
        }

        args.Pointer.Capture(null);
        ResetInitialCardOrderDrag();
        args.Handled = true;
    }

    private void OnInitialCardOrderPointerCaptureLost(object? sender, PointerCaptureLostEventArgs args) =>
        ResetInitialCardOrderDrag();

    private void ResetInitialCardOrderDrag()
    {
        if (_draggedInitialCardOrderCard is not null)
        {
            _draggedInitialCardOrderCard.Opacity = 1;
        }
        _draggedInitialCardOrderCard = null;
        _draggedInitialCardOrderStudent = null;
        _isInitialCardOrderDragging = false;
        InitialCardOrderInsertionLine.IsVisible = false;
    }

    private void UpdateInitialCardOrderInsertionLine(double pointerX)
    {
        var insertionIndex = GetInitialCardOrderInsertionIndex(pointerX, out var lineX);
        _ = insertionIndex;
        InitialCardOrderInsertionLine.Margin = new Thickness(Math.Max(0, lineX - 1.5), 0, 0, 0);
        InitialCardOrderInsertionLine.IsVisible = true;
    }

    private int GetInitialCardOrderInsertionIndex(double pointerX, out double lineX)
    {
        var cards = InitialCardOrderItems.GetVisualDescendants()
            .OfType<Border>()
            .Where(card => card.Classes.Contains("initial-card-order-card"))
            .Select(card =>
            {
                var origin = card.TransformToVisual(InitialCardOrderDragSurface)?.Transform(new Point(0, 0)) ?? default;
                return new
                {
                    Left = origin.X,
                    Width = card.Bounds.Width
                };
            })
            .OrderBy(item => item.Left)
            .ToArray();
        if (cards.Length == 0)
        {
            lineX = 0;
            return 0;
        }

        for (var index = 0; index < cards.Length; index++)
        {
            if (pointerX < cards[index].Left + cards[index].Width / 2)
            {
                lineX = cards[index].Left;
                return index;
            }
        }

        var last = cards[^1];
        lineX = last.Left + last.Width;
        return cards.Length;
    }

    private void OnTimelineScrollBarPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs args)
    {
        if (!_isSynchronizingTimelineScrollBar && args.Property == RangeBase.ValueProperty)
        {
            if (ReferenceEquals(sender, TimelineHorizontalScrollBar))
            {
                MissionTimeline.SetHorizontalOffset(TimelineHorizontalScrollBar.Value);
            }
        }
    }

    private void SynchronizeTimelineScrollBar()
    {
        DiagnosticLog.Write(
            $"MissionPageView.SynchronizeTimelineScrollBar START | " +
            $"offset={MissionTimeline.HorizontalOffset:0.###}; maximum={MissionTimeline.ScrollMaximum:0.###}; " +
            $"viewport={MissionTimeline.ViewportDuration:0.###}");
        _isSynchronizingTimelineScrollBar = true;
        try
        {
            TimelineHorizontalScrollBar.Minimum = 0;
            TimelineHorizontalScrollBar.Maximum = MissionTimeline.ScrollMaximum;
            TimelineHorizontalScrollBar.ViewportSize = MissionTimeline.ViewportDuration;
            TimelineHorizontalScrollBar.Value = MissionTimeline.HorizontalOffset;
            TimelineHorizontalScrollBar.IsEnabled = MissionTimeline.ScrollMaximum > 0.0001;
        }
        finally
        {
            _isSynchronizingTimelineScrollBar = false;
        }
        DiagnosticLog.Write("MissionPageView.SynchronizeTimelineScrollBar END");
    }

    private async void OnOpenMissionFileClick(object? sender, RoutedEventArgs args)
    {
        await OpenMissionFileAsync();
    }

    private void OnAddExClick(object? sender, RoutedEventArgs args)
    {
        if (DataContext is MainWindowViewModel viewModel)
        {
            viewModel.Mission.AddSkillCast(SkillKind.Ex);
        }
    }

    private void OnSelectExOptionClick(object? sender, RoutedEventArgs args)
    {
        if (sender is RadioButton { Tag: ExOptionChoiceViewModel option })
        {
            GetMission()!.SelectedExOption = option;
        }
    }

    private void OnSelectExEffectClick(object? sender, RoutedEventArgs args)
    {
        if (sender is RadioButton { Tag: ExEffectChoiceViewModel effect })
        {
            GetMission()!.SelectedExEffect = effect;
        }
    }

    private void OnSelectedTimelineExOptionChanged(object? sender, SelectionChangedEventArgs args)
    {
        if (_suppressSelectedTimelineEditorApply)
        {
            return;
        }

        if (sender is ComboBox { SelectedItem: ExOptionChoiceViewModel option } &&
            GetMission() is { } mission)
        {
            mission.SelectedTimelineExOption = option;
            mission.ApplySelectedTimelineObjectEditsFromEditor();
        }
    }

    private void OnSelectedTimelineTargetChanged(object? sender, SelectionChangedEventArgs args)
    {
        if (_suppressSelectedTimelineEditorApply)
        {
            return;
        }

        if (sender is ComboBox { SelectedItem: TargetOptionViewModel option } &&
            GetMission() is { } mission)
        {
            mission.SelectedTimelineTargetOption = option;
            mission.ApplySelectedTimelineObjectEditsFromEditor();
        }
    }

    private void OnSelectedTimelineEditorCheckPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs args)
    {
        if (_suppressSelectedTimelineEditorApply)
        {
            return;
        }

        if (args.Property == ToggleButton.IsCheckedProperty)
        {
            GetMission()?.ApplySelectedTimelineObjectEditsFromEditor();
        }
    }

    private void OnSelectedTimelineCostValueFocused(object? sender, RoutedEventArgs args)
    {
        GetMission()?.MarkSelectedTimelineCostOverrideTouchedFromEditor();
    }

    private void OnSelectedTimelineCostOverrideToggleClick(object? sender, RoutedEventArgs args)
    {
        GetMission()?.ToggleSelectedTimelineCostManualOverrideFromEditor();
        args.Handled = true;
    }

    private void OnSelectedTimelineEditorLostFocus(object? sender, RoutedEventArgs args)
    {
        if (_suppressSelectedTimelineEditorApply)
        {
            return;
        }

        if (GetMission() is not { } mission)
        {
            return;
        }

        if (sender is TextBox { Tag: "selected-value" } valueBox)
        {
            mission.SelectedTimelineValueText = valueBox.Text ?? string.Empty;
        }
        else if (sender is TextBox { Tag: "selected-note" } noteBox)
        {
            mission.SelectedTimelineNote = noteBox.Text ?? string.Empty;
        }

        mission.ApplySelectedTimelineObjectEditsFromEditor();
    }

    private void OnAddNsClick(object? sender, RoutedEventArgs args)
    {
        if (DataContext is MainWindowViewModel viewModel)
        {
            viewModel.Mission.AddSkillCast(SkillKind.Normal);
        }
    }

    public void UndoSkillEditWithEditorRefresh() => ExecuteHistoryEditWithEditorRefresh(undo: true);

    public void RedoSkillEditWithEditorRefresh() => ExecuteHistoryEditWithEditorRefresh(undo: false);

    private void ExecuteHistoryEditWithEditorRefresh(bool undo)
    {
        if (GetMission() is not { } mission)
        {
            return;
        }

        var reopenEditor = TimelineEditorOverlay.IsVisible && mission.HasSelectedTimelineObject;
        _suppressSelectedTimelineEditorApply = true;
        try
        {
            TimelineEditorOverlay.IsVisible = false;
            if (undo)
            {
                mission.UndoSkillEdit(preserveSelection: reopenEditor);
            }
            else
            {
                mission.RedoSkillEdit(preserveSelection: reopenEditor);
            }
        }
        finally
        {
            _suppressSelectedTimelineEditorApply = false;
        }

        if (reopenEditor && mission.HasSelectedTimelineObject)
        {
            ShowTimelineEditor(MissionTimeline.EditorAnchor);
        }
    }

    private void OnUndoSkillEditClick(object? sender, RoutedEventArgs args) => UndoSkillEditWithEditorRefresh();

    private void OnRedoSkillEditClick(object? sender, RoutedEventArgs args) => RedoSkillEditWithEditorRefresh();

    private void OnDeleteTimelineEditorClick(object? sender, RoutedEventArgs args)
    {
        GetMission()?.DeleteSelectedTimelineObject();
        MissionTimeline.ClearTimelineSelection();
        TimelineEditorOverlay.IsVisible = false;
    }

    private void ShowTimelineEditor(Point anchor)
    {
        if (GetMission()?.HasSelectedTimelineObject != true)
        {
            TimelineEditorOverlay.IsVisible = false;
            return;
        }

        const double editorWidth = 300;
        const double estimatedHeight = 330;
        var x = anchor.X + 14;
        if (x + editorWidth > MissionTimeline.Bounds.Width - 8)
        {
            x = anchor.X - editorWidth - 14;
        }
        x = Math.Clamp(x, 8, Math.Max(8, MissionTimeline.Bounds.Width - editorWidth - 8));
        var y = Math.Clamp(
            anchor.Y + 14,
            8,
            Math.Max(8, MissionTimeline.Bounds.Height - estimatedHeight - 8));
        TimelineEditorOverlay.Margin = new Thickness(x, y, 0, 0);
        TimelineEditorOverlay.IsVisible = true;
    }

    private void OnPagePointerPressed(object? sender, PointerPressedEventArgs args)
    {
        if (args.Source is not Visual source)
        {
            return;
        }

        if (source.FindAncestorOfType<TextBox>(includeSelf: true) is null)
        {
            Focus();
        }

        if (GetMission()?.HasSelectedTimelineObject != true)
        {
            return;
        }

        if (source.FindAncestorOfType<TimelineCanvas>(includeSelf: true) is not null)
        {
            return;
        }

        if (TopLevel.GetTopLevel(source) is PopupRoot)
        {
            return;
        }

        var insideEditor = source.GetVisualAncestors()
            .Prepend(source)
            .OfType<Border>()
            .Any(border => border.Classes.Contains("timeline-editor"));
        if (insideEditor)
        {
            return;
        }

        MissionTimeline.ClearTimelineSelection();
        TimelineEditorOverlay.IsVisible = false;
    }

    private void OnAddMissionEventClick(object? sender, RoutedEventArgs args) =>
        GetMission()?.AddMissionEvent();

    private void OnAddStageMechanicPointClick(object? sender, RoutedEventArgs args)
    {
        CommitTimelineNumericTextBox(StageMechanicPointTimeTextBox);
        GetMission()?.AddStageMechanicPoint();
    }

    private void OnAddStageMechanicIntervalClick(object? sender, RoutedEventArgs args)
    {
        CommitTimelineNumericTextBox(StageMechanicIntervalStartTextBox);
        CommitTimelineNumericTextBox(StageMechanicIntervalEndTextBox);
        GetMission()?.AddStageMechanicInterval();
    }

    private void OnAddStudentMechanicTriggerClick(object? sender, RoutedEventArgs args)
    {
        CommitTimelineNumericTextBox(StudentMechanicTriggerTimeTextBox);
        GetMission()?.AddStudentMechanicTrigger();
    }

    private async void OnParseTextAxisImportClick(object? sender, RoutedEventArgs args)
    {
        if (GetMission() is not { } mission)
        {
            return;
        }

        mission.PrepareTextAxisPreprocessItems();
        if (mission.TextAxisAliasMappings.Count > 0 &&
            !mission.IsTextAxisPreprocessConfirmedForCurrentText)
        {
            if (!await ShowTextAxisAliasMappingDialogAsync(mission))
            {
                return;
            }
            mission.ConfirmTextAxisPreprocessItems();
        }

        await mission.ParseTextAxisImportAsync();

        if (mission.TextAxisImportPreviewItems.Count > 0 &&
            await ShowTextAxisCandidatePreviewDialogAsync(mission))
        {
            await ImportSelectedTextAxisItemsWithConfirmAsync(mission);
        }
    }

    private async void OnRefreshTextAxisPreprocessClick(object? sender, RoutedEventArgs args)
    {
        if (GetMission() is not { } mission)
        {
            return;
        }

        mission.RefreshTextAxisPreprocessItems();
        if (await ShowTextAxisAliasMappingDialogAsync(mission))
        {
            mission.ConfirmTextAxisPreprocessItems();
        }
    }

    private async void OnImportTextAxisItemsClick(object? sender, RoutedEventArgs args)
    {
        if (GetMission() is not { } mission)
        {
            return;
        }

        if (await ShowTextAxisCandidatePreviewDialogAsync(mission))
        {
            await ImportSelectedTextAxisItemsWithConfirmAsync(mission);
        }
    }

    private async void OnOpenTextAxisAliasMappingClick(object? sender, RoutedEventArgs args)
    {
        if (GetMission() is { } mission)
        {
            if (await ShowTextAxisAliasMappingDialogAsync(mission))
            {
                mission.ConfirmTextAxisPreprocessItems();
            }
        }
    }

    private async void OnOpenTextAxisCandidatePreviewClick(object? sender, RoutedEventArgs args)
    {
        if (GetMission() is not { } mission)
        {
            return;
        }

        if (await ShowTextAxisCandidatePreviewDialogAsync(mission))
        {
            await ImportSelectedTextAxisItemsWithConfirmAsync(mission);
        }
    }

    private async Task ImportSelectedTextAxisItemsWithConfirmAsync(MissionPageViewModel mission)
    {
        if (!mission.HasSelectedTextAxisImportItems())
        {
            mission.ImportSelectedTextAxisItems(clearExistingTimeline: true);
            return;
        }

        if (await ConfirmTextAxisImportResetAsync())
        {
            mission.ImportSelectedTextAxisItems(clearExistingTimeline: true);
        }
    }

    private async Task<bool> ShowTextAxisAliasMappingDialogAsync(MissionPageViewModel mission)
    {
        if (TopLevel.GetTopLevel(this) is not Window owner)
        {
            return false;
        }

        var window = new TextAxisAliasMappingWindow
        {
            DataContext = mission
        };
        ApplyDialogTheme(window, owner);
        return await window.ShowDialog<bool>(owner);
    }

    private async Task<bool> ShowTextAxisCandidatePreviewDialogAsync(MissionPageViewModel mission)
    {
        if (TopLevel.GetTopLevel(this) is not Window owner)
        {
            return false;
        }

        var window = new TextAxisCandidatePreviewWindow
        {
            DataContext = mission
        };
        ApplyDialogTheme(window, owner);
        return await window.ShowDialog<bool>(owner);
    }

    private static void ApplyDialogTheme(Window dialog, Window owner)
    {
        if (owner.Classes.Contains("light"))
        {
            dialog.Classes.Add("light");
        }
    }

    private async Task<bool> ConfirmTextAxisImportResetAsync()
    {
        if (TopLevel.GetTopLevel(this) is not Window owner)
        {
            return false;
        }

        var message = new TextBlock
        {
            Text = "这会清空当前所有的关卡事件与技能记录，并重置费用轴，是否继续？",
            TextWrapping = TextWrapping.Wrap,
            Width = 420
        };
        var confirmButton = new Button
        {
            Content = "继续导入",
            MinWidth = 92
        };
        var cancelButton = new Button
        {
            Content = "取消",
            MinWidth = 72
        };
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 10,
            Children = { cancelButton, confirmButton }
        };
        var panel = new StackPanel
        {
            Margin = new Thickness(18),
            Spacing = 18,
            Children = { message, buttons }
        };
        var window = new Window
        {
            Title = "确认导入作业",
            SizeToContent = SizeToContent.WidthAndHeight,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = panel
        };
        confirmButton.Click += (_, _) => window.Close(true);
        cancelButton.Click += (_, _) => window.Close(false);
        return await window.ShowDialog<bool>(owner);
    }

    private async void OnShowTextAxisDebugClick(object? sender, RoutedEventArgs args)
    {
        if (GetMission() is not { } mission)
        {
            return;
        }

        var content = new Grid
        {
            Margin = new Thickness(16),
            RowDefinitions =
            {
                new RowDefinition(GridLength.Auto),
                new RowDefinition(new GridLength(1, GridUnitType.Star)),
                new RowDefinition(GridLength.Auto),
                new RowDefinition(new GridLength(1, GridUnitType.Star))
            },
            RowSpacing = 8
        };

        var inputLabel = new TextBlock
        {
            Text = "本次完整 Prompt（system + user）",
            FontWeight = FontWeight.SemiBold
        };
        var inputBox = CreateDebugTextBox(mission.TextAxisDebugUserInput);
        Grid.SetRow(inputBox, 1);

        var outputLabel = new TextBlock
        {
            Text = "本次模型原始输出",
            FontWeight = FontWeight.SemiBold,
            Margin = new Thickness(0, 10, 0, 0)
        };
        Grid.SetRow(outputLabel, 2);

        var outputBox = CreateDebugTextBox(mission.TextAxisDebugModelOutput);
        Grid.SetRow(outputBox, 3);

        content.Children.Add(inputLabel);
        content.Children.Add(inputBox);
        content.Children.Add(outputLabel);
        content.Children.Add(outputBox);

        var window = new Window
        {
            Title = "LLM 调试信息",
            Width = 900,
            Height = 680,
            MinWidth = 640,
            MinHeight = 420,
            Content = content
        };

        if (TopLevel.GetTopLevel(this) is Window owner)
        {
            await window.ShowDialog(owner);
        }
        else
        {
            window.Show();
        }
    }

    private static TextBox CreateDebugTextBox(string text) =>
        new()
        {
            Text = string.IsNullOrWhiteSpace(text) ? "（暂无内容。请先提交一次 LLM 解析。）" : text,
            IsReadOnly = true,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap
        };

    private void OnAddCostCheckpointClick(object? sender, RoutedEventArgs args) =>
        GetMission()?.AddCostCheckpoint();

    private void OnAutomaticallySetCostTimelineClick(object? sender, RoutedEventArgs args) =>
        GetMission()?.AutomaticallySetCostTimeline();

    private async void OnRecalculateExSkillCostsClick(object? sender, RoutedEventArgs args)
    {
        if (GetMission() is not { } mission || TopLevel.GetTopLevel(this) is not Window owner)
        {
            return;
        }

        if (await ConfirmationDialog.ShowAsync(
                owner,
                "重算EX费用",
                "这会根据当前费用轴、EX费用变更、复制牌、额外消耗和费用超载重算所有EX费用，并覆盖当前手动费用锁定。该操作可撤销。\n\n是否继续？",
                "重算"))
        {
            mission.RecalculateExSkillCosts();
        }
    }

    private void OnAddDirectCostChangeClick(object? sender, RoutedEventArgs args) =>
        GetMission()?.AddDirectCostChange();

    private void OnCreateDragPointerPressed(object? sender, PointerPressedEventArgs args)
    {
        if (sender is not Control source ||
            source.Tag is not string tag ||
            !args.GetCurrentPoint(source).Properties.IsLeftButtonPressed ||
            GetMission() is not { } mission)
        {
            return;
        }

        if (tag is "ex" or "ex-minus-one" or "ex-half" or "ns" && mission.SelectedStudent is null)
        {
            return;
        }

        var (kind, label) = tag switch
        {
            "recovery" => (TimelineCreatePreviewKind.RecoveryRate, $"回费 {mission.RecoveryResult}"),
            "direct" => (TimelineCreatePreviewKind.DirectCostChange, $"费用 {mission.DirectChangeAmount:+0.####;-0.####;0}"),
            "ex" => (TimelineCreatePreviewKind.Ex, $"EX {mission.SkillExCost}"),
            "ex-minus-one" => (TimelineCreatePreviewKind.ExMinusOne, $"EX {mission.SkillExMinusOneCost}"),
            "ex-half" => (TimelineCreatePreviewKind.ExHalf, $"EX {mission.SkillExHalfCost}"),
            "ns" => (TimelineCreatePreviewKind.Normal, "NS"),
            _ => ((TimelineCreatePreviewKind Kind, string Label)?)null
        } ?? default;

        if (string.IsNullOrEmpty(label))
        {
            return;
        }

        _createDragSource = source;
        _createDragTag = tag;
        _isCreateDragging = true;
        MissionTimeline.BeginCreateDrag(kind, label, mission.SelectedStudent?.Id);
        args.Pointer.Capture(source);
        args.Handled = true;
    }

    private void OnCreateDragPointerMoved(object? sender, PointerEventArgs args)
    {
        if (!_isCreateDragging || GetMission() is not { } mission)
        {
            return;
        }

        var position = args.GetPosition(MissionTimeline);
        var alignedSeconds = mission.SnapTimelineTime(MissionTimeline.TimeAtPosition(position));
        MissionTimeline.UpdateCreateDrag(position, alignedSeconds);
        args.Handled = true;
    }

    private void OnCreateDragPointerReleased(object? sender, PointerReleasedEventArgs args)
    {
        if (!_isCreateDragging)
        {
            return;
        }

        var position = args.GetPosition(MissionTimeline);
        var mission = GetMission();
        if (mission is not null && MissionTimeline.CanDropCreateAt(position))
        {
            var alignedSeconds = mission.SnapTimelineTime(MissionTimeline.TimeAtPosition(position));
            switch (_createDragTag)
            {
                case "recovery":
                    mission.AddCostCheckpointAt(alignedSeconds);
                    break;
                case "direct":
                    mission.AddDirectCostChangeAt(alignedSeconds);
                    break;
                case "ex":
                    mission.AddSkillCastAt(SkillKind.Ex, alignedSeconds, mission.SkillExCost);
                    break;
                case "ex-minus-one":
                    mission.AddSkillCastAt(SkillKind.Ex, alignedSeconds, mission.SkillExMinusOneCost);
                    break;
                case "ex-half":
                    mission.AddSkillCastAt(SkillKind.Ex, alignedSeconds, mission.SkillExHalfCost);
                    break;
                case "ns":
                    mission.AddSkillCastAt(SkillKind.Normal, alignedSeconds, null);
                    break;
            }
        }

        EndCreateDrag();
        args.Pointer.Capture(null);
        args.Handled = true;
    }

    private void OnCreateDragPointerCaptureLost(object? sender, PointerCaptureLostEventArgs args)
    {
        if (_isCreateDragging)
        {
            EndCreateDrag();
        }
    }

    private void EndCreateDrag()
    {
        _isCreateDragging = false;
        _createDragSource = null;
        _createDragTag = null;
        MissionTimeline.EndCreateDrag();
    }

    private async void OnSaveMissionClick(object? sender, RoutedEventArgs args)
    {
        if (DataContext is MainWindowViewModel viewModel && TopLevel.GetTopLevel(this) is Window owner)
        {
            if (File.Exists(viewModel.Mission.MissionSavePath) &&
                !await ConfirmationDialog.ShowAsync(
                    owner,
                    "覆盖作战计划",
                    $"文件已存在：\n{viewModel.Mission.MissionSavePath}\n\n是否覆盖？",
                    "覆盖"))
            {
                return;
            }
            viewModel.Mission.SaveMission();
        }
    }

    private void OnOpenMissionFolderClick(object? sender, RoutedEventArgs args)
    {
        if (DataContext is not MainWindowViewModel viewModel)
        {
            return;
        }

        Directory.CreateDirectory(viewModel.Mission.SaveDirectory);
        Process.Start(new ProcessStartInfo
        {
            FileName = viewModel.Mission.SaveDirectory,
            UseShellExecute = true
        });
    }

    private async void OnResetMissionClick(object? sender, RoutedEventArgs args)
    {
        if (DataContext is MainWindowViewModel viewModel &&
            TopLevel.GetTopLevel(this) is Window owner &&
            await ConfirmationDialog.ShowAsync(
                owner,
                "重置作战计划",
                "当前作战计划中的学生、技能、事件和费用设置都会被清空。是否继续？",
                "重置"))
        {
            viewModel.Mission.ResetMission();
        }
    }

    private async void OnClearStudentsClick(object? sender, RoutedEventArgs args)
    {
        if (GetMission() is not { Students.Count: > 0 } mission || TopLevel.GetTopLevel(this) is not Window owner)
        {
            return;
        }

        if (await ConfirmationDialog.ShowAsync(
                owner,
                "清空学生",
                $"将移除当前 {mission.Students.Count} 名学生及其技能记录。该操作可通过撤销恢复。",
                "清空"))
        {
            mission.ReplaceStudents([]);
        }
    }

    private async void OnExportStudentsClick(object? sender, RoutedEventArgs args)
    {
        if (GetMission() is not { } mission || TopLevel.GetTopLevel(this) is not Window owner)
        {
            return;
        }

        var exportDirectory = mission.GetDefaultStudentExportDirectory();
        var conflicts = mission.GetStudentExportConflicts(exportDirectory);
        if (conflicts.Count > 0 &&
            !await ConfirmationDialog.ShowAsync(
                owner,
                "覆盖学生文件",
                $"导出时将覆盖 {conflicts.Count} 个同名学生文件。是否继续？",
                "覆盖并导出"))
        {
            return;
        }

        mission.ExportStudents(exportDirectory);
    }

    private async void OnOpenStudentSelectionClick(object? sender, RoutedEventArgs args)
    {
        if (DataContext is not MainWindowViewModel viewModel || TopLevel.GetTopLevel(this) is not Window owner)
        {
            return;
        }

        var selectionViewModel = new StudentSelectionViewModel(
            WorkspacePaths.Root,
            viewModel.Mission.Students,
            viewModel.SetNotification);
        var window = new StudentSelectionWindow
        {
            DataContext = selectionViewModel
        };

        if (await window.ShowDialog<bool>(owner))
        {
            var selectedStudents = selectionViewModel.SelectedSnapshots;
            if (selectedStudents.Count > 10 &&
                !await ConfirmationDialog.ShowAsync(
                    owner,
                    "学生人数超过上限",
                    $"当前选择了 {selectedStudents.Count} 名学生。一般战斗建议不超过 6 人，制约解除决战建议不超过 10 人。是否强制继续？",
                    "强制继续"))
            {
                return;
            }

            if (selectedStudents.Count > 6 &&
                selectedStudents.Count < 10 &&
                !viewModel.Mission.IsUnrestrictedBattle &&
                !await ConfirmationDialog.ShowAsync(
                    owner,
                    "建议切换战斗类型",
                    $"当前选择了 {selectedStudents.Count} 名学生。一般战斗通常不超过 6 人，建议勾选“制约解除决战”。是否仍保持当前战斗类型并继续？",
                    "保持当前并继续"))
            {
                return;
            }

            viewModel.Mission.ReplaceStudents(selectedStudents);
        }
    }

    private async void OnOpenStudentReplacementClick(object? sender, RoutedEventArgs args)
    {
        if (DataContext is not MainWindowViewModel viewModel || TopLevel.GetTopLevel(this) is not Window owner)
        {
            return;
        }

        var replacementViewModel = new StudentReplacementViewModel(
            WorkspacePaths.Root,
            viewModel.Mission.Students,
            viewModel.SetNotification);
        var window = new StudentReplacementWindow { DataContext = replacementViewModel };
        if (await window.ShowDialog<bool>(owner) &&
            replacementViewModel.SelectedCurrentStudent is { } current &&
            replacementViewModel.CreateReplacementSnapshot() is { } replacement)
        {
            viewModel.Mission.ReplaceStudent(current.Student.Id, replacement);
        }
    }

    private void OnAddOtherUnitClick(object? sender, RoutedEventArgs args) =>
        GetMission()?.AddOtherUnit();

    private void OnDeleteOtherUnitClick(object? sender, RoutedEventArgs args)
    {
        if (sender is Control { Tag: string unitId })
        {
            GetMission()?.DeleteOtherUnit(unitId);
        }
    }

    private void OnClearOtherUnitsClick(object? sender, RoutedEventArgs args) =>
        GetMission()?.ClearOtherUnits();

    private void OnSelectSkillStudentClick(object? sender, RoutedEventArgs args)
    {
        if (sender is Control { Tag: string studentId } && GetMission() is { } mission)
        {
            mission.SelectedStudentId = studentId;
            MissionTimeline.EnsureStudentVisible(studentId);
            SynchronizeTimelineScrollBar();
        }
    }

    private void OnUnsignedIntegerTextChanged(object? sender, TextChangedEventArgs args)
    {
        if (_isNormalizingText || sender is not TextBox textBox || textBox.Tag is not string rule)
        {
            return;
        }

        var text = textBox.Text ?? string.Empty;
        if (text.Length == 0)
        {
            _lastValidNumericText[textBox] = text;
            return;
        }

        var parts = rule.Split(':');
        if (parts.Length != 2 ||
            !int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var min) ||
            !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var max))
        {
            return;
        }

        if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
        {
            RestoreLastValidText(textBox);
            return;
        }

        SetNormalizedText(textBox, Math.Clamp(value, min, max).ToString(CultureInfo.InvariantCulture));
    }

    private void OnMissionDurationLostFocus(object? sender, RoutedEventArgs args)
    {
        if (DataContext is not MainWindowViewModel viewModel || sender is not TextBox textBox)
        {
            return;
        }

        var value = TimeDisplayFormatter.TryParseUserInput(textBox.Text, out var parsed)
            ? (int)Math.Round(parsed, MidpointRounding.AwayFromZero)
            : viewModel.Mission.MissionDurationSeconds;
        viewModel.Mission.MissionDurationSeconds = value;
        SetNormalizedText(textBox, viewModel.Mission.MissionDurationDisplay);
    }

    private void OnInitialCostDelayLostFocus(object? sender, RoutedEventArgs args)
    {
        if (DataContext is not MainWindowViewModel viewModel || sender is not TextBox textBox)
        {
            return;
        }

        var value = TimeDisplayFormatter.TryParseUserInput(textBox.Text, out var parsed)
            ? (int)Math.Round(parsed, MidpointRounding.AwayFromZero)
            : viewModel.Mission.InitialCostDelaySeconds;
        viewModel.Mission.InitialCostDelaySeconds = value;
        SetNormalizedText(textBox, viewModel.Mission.InitialCostDelayDisplay);
    }

    private void OnSkillExCostLostFocus(object? sender, RoutedEventArgs args)
    {
        if (DataContext is not MainWindowViewModel viewModel || sender is not TextBox textBox)
        {
            return;
        }

        var value = ParseIntOrFallback(textBox.Text, viewModel.Mission.SkillExCost);
        viewModel.Mission.SkillExCost = value;
        SetNormalizedText(textBox, viewModel.Mission.SkillExCost.ToString(CultureInfo.InvariantCulture));
    }

    private void OnSkillTimeTextChanged(object? sender, TextChangedEventArgs args)
    {
        OnClockTextChanged(sender, args);
    }

    private void OnMaxCostTextChanged(object? sender, TextChangedEventArgs args)
    {
        if (_isNormalizingText || sender is not TextBox textBox)
        {
            return;
        }

        var text = textBox.Text ?? string.Empty;
        if (text.Length == 0 || text == "." || text.EndsWith(".", StringComparison.Ordinal))
        {
            _lastValidNumericText[textBox] = text;
            return;
        }

        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out _))
        {
            RestoreLastValidText(textBox);
            return;
        }

        _lastValidNumericText[textBox] = text;
    }

    private void OnMaxCostLostFocus(object? sender, RoutedEventArgs args)
    {
        if (DataContext is not MainWindowViewModel viewModel || sender is not TextBox textBox)
        {
            return;
        }

        var value = double.TryParse(textBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : viewModel.Mission.MissionMaxCost;
        viewModel.Mission.MissionMaxCost = value;
        SetNormalizedText(textBox, viewModel.Mission.MissionMaxCost.ToString("0.0", CultureInfo.InvariantCulture));
    }

    private void OnSkillTimeLostFocus(object? sender, RoutedEventArgs args)
    {
        if (DataContext is not MainWindowViewModel viewModel || sender is not TextBox textBox)
        {
            return;
        }

        var fallback = viewModel.Mission.SkillTimeSeconds;
        var value = TimeDisplayFormatter.TryParseUserInput(textBox.Text, out var parsed)
            ? parsed
            : fallback;
        var clamped = Math.Clamp(value, 0, viewModel.Mission.MissionDurationSeconds);
        var rounded = Math.Round(clamped * TimeTick.TicksPerSecond, MidpointRounding.AwayFromZero) / TimeTick.TicksPerSecond;
        viewModel.Mission.SkillTimeSeconds = rounded;
        SetNormalizedText(textBox, TimeDisplayFormatter.Format(rounded));
    }

    private void OnClockTextChanged(object? sender, TextChangedEventArgs args)
    {
        if (_isNormalizingText || sender is not TextBox textBox)
        {
            return;
        }

        var allowsSigned = textBox.Tag as string == "selected-end" &&
                           GetMission()?.SelectedTimelineAllowsNegativeEnd == true;
        if (!(allowsSigned
                ? TimeDisplayFormatter.IsSignedEditableText(textBox.Text)
                : TimeDisplayFormatter.IsEditableText(textBox.Text)))
        {
            RestoreLastValidText(textBox);
            return;
        }

        _lastValidNumericText[textBox] = textBox.Text ?? string.Empty;
    }

    private void OnSelectedClockLostFocus(object? sender, RoutedEventArgs args)
    {
        if (sender is not TextBox textBox)
        {
            return;
        }

        var allowsSigned = textBox.Tag as string == "selected-end" &&
                           GetMission()?.SelectedTimelineAllowsNegativeEnd == true;
        if (allowsSigned && TimeDisplayFormatter.TryParseSignedUserInput(textBox.Text, out var signedValue))
        {
            SetNormalizedText(textBox, TimeDisplayFormatter.FormatSigned(signedValue));
        }
        else if (!allowsSigned && TimeDisplayFormatter.TryParseUserInput(textBox.Text, out var value))
        {
            SetNormalizedText(textBox, TimeDisplayFormatter.Format(value));
        }
    }

    private void OnSelectedTimelineClockLostFocus(object? sender, RoutedEventArgs args)
    {
        OnSelectedClockLostFocus(sender, args);
        if (GetMission() is not { } mission)
        {
            return;
        }

        if (sender is TextBox { Tag: "selected-time" } timeBox)
        {
            mission.SelectedTimelineTimeText = timeBox.Text ?? string.Empty;
        }
        else if (sender is TextBox { Tag: "selected-end" } endBox)
        {
            mission.SelectedTimelineEndTimeText = endBox.Text ?? string.Empty;
        }

        mission.ApplySelectedTimelineObjectEditsFromEditor();
    }

    private void OnTimelineNumericTextChanged(object? sender, TextChangedEventArgs args)
    {
        if (_isNormalizingText || sender is not TextBox textBox || textBox.Tag is not string rule)
        {
            return;
        }

        var text = textBox.Text ?? string.Empty;
        if (rule.StartsWith("time:", StringComparison.Ordinal))
        {
            OnClockTextChanged(sender, args);
            return;
        }
        var allowsSign = rule.StartsWith("signed:", StringComparison.Ordinal);
        if (text.Length == 0 || text == "." || (allowsSign && text is "-" or "-."))
        {
            _lastValidNumericText[textBox] = text;
            return;
        }

        if (!IsSimpleDecimalInput(text, allowsSign) ||
            !double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ||
            (!allowsSign && value < 0))
        {
            RestoreLastValidText(textBox);
            return;
        }

        if (GetMission() is not { } mission)
        {
            _lastValidNumericText[textBox] = text;
            return;
        }

        var clamped = rule switch
        {
            "time:recovery" or "time:direct" or "time:event-start" or "time:event-end" =>
                Math.Clamp(value, 0, mission.MissionDurationSeconds),
            "time:stage-point" or "time:stage-interval-start" or "time:stage-interval-end" =>
                Math.Clamp(value, 0, mission.MissionDurationSeconds),
            "unsigned:recovery" => Math.Clamp(value, 0, mission.MissionMaxCost),
            "signed:direct" => Math.Clamp(value, -mission.MissionMaxCost, mission.MissionMaxCost),
            _ => value
        };
        if (Math.Abs(value - clamped) > 0.0000001)
        {
            SetNormalizedText(textBox, FormatFrameTime(clamped));
        }
        else
        {
            _lastValidNumericText[textBox] = text;
        }
    }

    private void OnTimelineNumericLostFocus(object? sender, RoutedEventArgs args)
    {
        if (sender is TextBox textBox)
        {
            CommitTimelineNumericTextBox(textBox);
        }
    }

    private void CommitTimelineNumericTextBox(TextBox textBox)
    {
        if (textBox.Tag is not string rule || GetMission() is not { } mission)
        {
            return;
        }

        var fallback = rule switch
        {
            "time:recovery" => mission.RecoveryNodeTimeSeconds,
            "unsigned:recovery" => mission.RecoveryPerSecond,
            "time:direct" => mission.DirectChangeTimeSeconds,
            "signed:direct" => mission.DirectChangeAmount,
            "time:event-start" => mission.EventStartSeconds,
            "time:event-end" => mission.EventEndSeconds,
            "time:stage-point" => mission.StageMechanicPointTimeSeconds,
            "time:stage-interval-start" => mission.StageMechanicIntervalStartSeconds,
            "time:stage-interval-end" => mission.StageMechanicIntervalEndSeconds,
            "time:student-mechanic-trigger" => mission.StudentMechanicTriggerTimeSeconds,
            _ => 0
        };
        var value = rule.StartsWith("time:", StringComparison.Ordinal)
            ? (TimeDisplayFormatter.TryParseUserInput(textBox.Text, out var clock) ? clock : fallback)
            : (double.TryParse(textBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) ? parsed : fallback);

        switch (rule)
        {
            case "time:recovery":
                mission.RecoveryNodeTimeSeconds = value;
                value = mission.RecoveryNodeTimeSeconds;
                break;
            case "unsigned:recovery":
                mission.RecoveryPerSecond = value;
                value = mission.RecoveryPerSecond;
                break;
            case "time:direct":
                mission.DirectChangeTimeSeconds = value;
                value = mission.DirectChangeTimeSeconds;
                break;
            case "signed:direct":
                mission.DirectChangeAmount = value;
                value = mission.DirectChangeAmount;
                break;
            case "time:event-start":
                mission.EventStartSeconds = value;
                value = mission.EventStartSeconds;
                break;
            case "time:event-end":
                mission.EventEndSeconds = value;
                value = mission.EventEndSeconds;
                break;
            case "time:stage-point":
                mission.StageMechanicPointTimeSeconds = value;
                value = mission.StageMechanicPointTimeSeconds;
                break;
            case "time:stage-interval-start":
                mission.StageMechanicIntervalStartSeconds = value;
                value = mission.StageMechanicIntervalStartSeconds;
                break;
            case "time:stage-interval-end":
                mission.StageMechanicIntervalEndSeconds = value;
                value = mission.StageMechanicIntervalEndSeconds;
                break;
            case "time:student-mechanic-trigger":
                mission.StudentMechanicTriggerTimeSeconds = value;
                value = mission.StudentMechanicTriggerTimeSeconds;
                break;
        }

        SetNormalizedText(textBox, rule.StartsWith("time:", StringComparison.Ordinal)
            ? TimeDisplayFormatter.Format(value)
            : FormatFrameTime(value));
    }

    private void OnRecoveryFormulaTextChanged(object? sender, TextChangedEventArgs args)
    {
        if (_isNormalizingText ||
            sender is not TextBox textBox ||
            textBox.Tag is not string tag ||
            GetMission() is not { } mission)
        {
            return;
        }

        var text = textBox.Text ?? string.Empty;
        var field = tag["recovery-formula:".Length..];
        var allowsSign = field is "flat" or "percent";
        var allowsDecimal = field == "percent";
        if (text.Length == 0 || (allowsSign && text == "-") || (allowsDecimal && text is "." or "-."))
        {
            _lastValidNumericText[textBox] = text;
            return;
        }

        if (allowsDecimal)
        {
            if (!IsSimpleDecimalInput(text, allowsSign: true) ||
                !double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var percent))
            {
                RestoreLastValidText(textBox);
                return;
            }

            mission.RecoveryPercent = percent;
            var normalized = mission.RecoveryPercent.ToString("0.0##", CultureInfo.InvariantCulture);
            if (Math.Abs(percent - mission.RecoveryPercent) > 0.0000001)
            {
                SetNormalizedText(textBox, normalized);
            }
            else
            {
                _lastValidNumericText[textBox] = text;
            }
            return;
        }

        if (!IsSimpleIntegerInput(text, allowsSign) ||
            !int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var integer))
        {
            RestoreLastValidText(textBox);
            return;
        }

        var normalizedInteger = field switch
        {
            "units" => SetRecoveryUnits(mission, integer),
            "flat" => SetRecoveryFlat(mission, integer),
            "result" => SetRecoveryResult(mission, integer),
            _ => integer
        };
        if (integer != normalizedInteger)
        {
            SetNormalizedText(textBox, normalizedInteger.ToString(CultureInfo.InvariantCulture));
        }
        else
        {
            _lastValidNumericText[textBox] = text;
        }
    }

    private static int SetRecoveryUnits(MissionPageViewModel mission, int value)
    {
        mission.RecoveryUnitCount = value;
        return mission.RecoveryUnitCount;
    }

    private static int SetRecoveryFlat(MissionPageViewModel mission, int value)
    {
        mission.RecoveryFlatAmount = value;
        return mission.RecoveryFlatAmount;
    }

    private static int SetRecoveryResult(MissionPageViewModel mission, int value)
    {
        mission.RecoveryResult = value;
        return mission.RecoveryResult;
    }

    private void OnRecoveryFormulaLostFocus(object? sender, RoutedEventArgs args)
    {
        if (sender is not TextBox textBox || textBox.Tag is not string tag || GetMission() is not { } mission)
        {
            return;
        }

        var value = tag switch
        {
            "recovery-formula:units" => mission.RecoveryUnitCount.ToString(CultureInfo.InvariantCulture),
            "recovery-formula:flat" => mission.RecoveryFlatAmount.ToString(CultureInfo.InvariantCulture),
            "recovery-formula:percent" => mission.RecoveryPercent.ToString("0.0##", CultureInfo.InvariantCulture),
            "recovery-formula:result" => mission.RecoveryResult.ToString(CultureInfo.InvariantCulture),
            _ => textBox.Text ?? string.Empty
        };
        SetNormalizedText(textBox, value);
    }

    private void RestoreLastValidText(TextBox textBox) =>
        SetNormalizedText(textBox, _lastValidNumericText.GetValueOrDefault(textBox, string.Empty));

    private void SetNormalizedText(TextBox textBox, string text)
    {
        if (textBox.Text == text)
        {
            _lastValidNumericText[textBox] = text;
            return;
        }

        _isNormalizingText = true;
        textBox.Text = text;
        textBox.CaretIndex = text.Length;
        _lastValidNumericText[textBox] = text;
        _isNormalizingText = false;
    }

    private static int ParseIntOrFallback(string? text, int fallback) =>
        int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : fallback;

    private static bool IsSimpleDecimalInput(string text, bool allowsSign)
    {
        var start = allowsSign && text.Length > 0 && text[0] == '-' ? 1 : 0;
        var decimalPoints = 0;
        for (var index = start; index < text.Length; index++)
        {
            var character = text[index];
            if (character == '.')
            {
                decimalPoints++;
                if (decimalPoints > 1)
                {
                    return false;
                }
            }
            else if (!char.IsAsciiDigit(character))
            {
                return false;
            }
        }

        return start < text.Length;
    }

    private static bool IsSimpleIntegerInput(string text, bool allowsSign)
    {
        var start = allowsSign && text.Length > 0 && text[0] == '-' ? 1 : 0;
        if (start >= text.Length)
        {
            return false;
        }

        for (var index = start; index < text.Length; index++)
        {
            if (!char.IsAsciiDigit(text[index]))
            {
                return false;
            }
        }

        return true;
    }

    private static string FormatFrameTime(double value) =>
        value.ToString("0.0##", CultureInfo.InvariantCulture);

    private async Task OpenMissionFileAsync()
    {
        if (DataContext is not MainWindowViewModel viewModel)
        {
            return;
        }

        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel is not Window owner)
        {
            return;
        }

        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "读取本地作战计划",
            AllowMultiple = false,
            SuggestedStartLocation = await FilePickerLocationTracker.ResolveStartFolderAsync(topLevel, PlanFilesPath),
            FileTypeFilter =
            [
                new FilePickerFileType("BATL2 作战计划")
                {
                    Patterns = ["*.json", "*.csv"],
                    MimeTypes = ["application/json", "text/csv"]
                },
                FilePickerFileTypes.All
            ]
        });

        if (files.Count == 0)
        {
            return;
        }

        var path = files[0].TryGetLocalPath();
        if (!string.IsNullOrWhiteSpace(path))
        {
            FilePickerLocationTracker.RememberSelectedFile(PlanFilesPath, path);
        }
        if (!string.IsNullOrWhiteSpace(path) &&
            await ConfirmationDialog.ShowAsync(
                owner,
                "读取作战计划",
                "读取文件会替换当前作战计划。未保存的修改将丢失，是否继续？",
                "读取"))
        {
            viewModel.LoadMissionFromFile(path);
        }
    }
}
