using System;
using System.Linq;
using Avalonia;
using Avalonia.Styling;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using BATL2.Desktop.ViewModels;

namespace BATL2.Desktop.Views;

public partial class StudentSelectionWindow : Window
{
    private const string StudentFilesPath = "student_files";
    private Border? _draggedCard;
    private StudentSelectionItemViewModel? _draggedStudent;
    private Point _dragStart;
    private bool _isDragging;

    public StudentSelectionWindow()
    {
        InitializeComponent();
        Classes.Set("light", Application.Current?.RequestedThemeVariant == ThemeVariant.Light);
    }

    private void OnAvailableStudentClick(object? sender, RoutedEventArgs args)
    {
        if (DataContext is StudentSelectionViewModel viewModel &&
            sender is Button { Tag: StudentSelectionItemViewModel item })
        {
            viewModel.Add(item);
            if (viewModel.IsSingleSelectionMode)
            {
                Close(true);
            }
        }
    }

    private void OnRemoveStudentClick(object? sender, RoutedEventArgs args)
    {
        if (DataContext is StudentSelectionViewModel viewModel &&
            sender is Button { Tag: StudentSelectionItemViewModel item })
        {
            viewModel.Remove(item);
        }
    }

    private void OnSelectedStudentPointerPressed(object? sender, PointerPressedEventArgs args)
    {
        if (sender is not Border { Tag: StudentSelectionItemViewModel item } card ||
            args.GetCurrentPoint(card).Properties.PointerUpdateKind != PointerUpdateKind.LeftButtonPressed)
        {
            return;
        }
        if ((args.Source as Control)?.FindAncestorOfType<CheckBox>() is not null)
        {
            return;
        }

        _draggedCard = card;
        _draggedStudent = item;
        _dragStart = args.GetPosition(card);
        args.Pointer.Capture(card);
    }

    private void OnSelectedStudentPointerMoved(object? sender, PointerEventArgs args)
    {
        if (_draggedCard is null || _draggedStudent is null)
        {
            return;
        }

        var position = args.GetPosition(_draggedCard);
        if (!_isDragging && Math.Abs(position.Y - _dragStart.Y) + Math.Abs(position.X - _dragStart.X) >= 4)
        {
            _isDragging = true;
            _draggedCard.Opacity = 0.55;
        }
    }

    private void OnSelectedStudentPointerReleased(object? sender, PointerReleasedEventArgs args)
    {
        if (_draggedCard is null || _draggedStudent is null)
        {
            return;
        }

        if (_isDragging && DataContext is StudentSelectionViewModel viewModel)
        {
            var pointerY = args.GetPosition(SelectedStudentItems).Y;
            var cards = SelectedStudentItems.GetVisualDescendants()
                .OfType<Border>()
                .Where(card => card.Classes.Contains("selected-student-card"))
                .Select(card => new
                {
                    Card = card,
                    Top = card.TranslatePoint(new Point(0, 0), SelectedStudentItems)?.Y ?? double.MaxValue
                })
                .OrderBy(item => item.Top)
                .ToArray();
            var insertionIndex = Array.FindIndex(cards, item => pointerY < item.Top + item.Card.Bounds.Height / 2);
            viewModel.MoveSelected(_draggedStudent, insertionIndex < 0 ? cards.Length : insertionIndex);
        }

        args.Pointer.Capture(null);
        ResetSelectedStudentDrag();
    }

    private void OnSelectedStudentPointerCaptureLost(object? sender, PointerCaptureLostEventArgs args) =>
        ResetSelectedStudentDrag();

    private void ResetSelectedStudentDrag()
    {
        if (_draggedCard is not null)
        {
            _draggedCard.Opacity = 1;
        }
        _draggedCard = null;
        _draggedStudent = null;
        _isDragging = false;
    }

    private async void OnOpenExternalStudentClick(object? sender, RoutedEventArgs args)
    {
        if (DataContext is not StudentSelectionViewModel viewModel)
        {
            return;
        }

        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "读取外部学生数据",
            AllowMultiple = false,
            SuggestedStartLocation = await FilePickerLocationTracker.ResolveStartFolderAsync(this, StudentFilesPath),
            FileTypeFilter =
            [
                new FilePickerFileType("BATL2 学生文件")
                {
                    Patterns = ["*.json", "*.csv"],
                    MimeTypes = ["application/json", "text/csv"]
                },
                FilePickerFileTypes.All
            ]
        });

        if (files.Count > 0 && files[0].TryGetLocalPath() is { } path)
        {
            FilePickerLocationTracker.RememberSelectedFile(StudentFilesPath, path);
            if (viewModel.AddExternalFile(path) && viewModel.IsSingleSelectionMode)
            {
                Close(true);
            }
        }
    }

    private void OnCancelClick(object? sender, RoutedEventArgs args) => Close(false);

    private void OnConfirmClick(object? sender, RoutedEventArgs args) => Close(true);
}
