using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using BATL2.Desktop.ViewModels;

namespace BATL2.Desktop.Views;

public partial class TextAxisCandidatePreviewWindow : Window
{
    public TextAxisCandidatePreviewWindow()
    {
        InitializeComponent();
        AddHandler(PointerPressedEvent, OnWindowPointerPressed, RoutingStrategies.Tunnel);
    }

    private void OnWindowPointerPressed(object? sender, PointerPressedEventArgs args)
    {
        if (args.Source is not Visual source || source.FindAncestorOfType<TextBox>(includeSelf: true) is null)
        {
            Focus();
        }
    }

    private static void OnTriggerInputLostFocus(object? sender, RoutedEventArgs args)
    {
        if (sender is TextBox { Tag: TextAxisImportPreviewItemViewModel item })
        {
            item.CommitTriggerInputs();
        }
    }

    private static TextAxisImportPreviewItemViewModel? GetItem(object? sender) =>
        sender is Button { Tag: TextAxisImportPreviewItemViewModel item } ? item : null;

    private void OnEditTitleClick(object? sender, RoutedEventArgs args) =>
        GetItem(sender)?.ToggleTitleEditor();

    private void OnResetTitleClick(object? sender, RoutedEventArgs args) =>
        GetItem(sender)?.ResetTitle();

    private void OnInsertItemClick(object? sender, RoutedEventArgs args)
    {
        if (DataContext is MissionPageViewModel mission && GetItem(sender) is { } item)
        {
            mission.InsertTextAxisImportPreviewItemAfter(item);
        }
    }

    private void OnDeleteItemClick(object? sender, RoutedEventArgs args)
    {
        if (DataContext is MissionPageViewModel mission && GetItem(sender) is { } item)
        {
            mission.RemoveTextAxisImportPreviewItem(item);
        }
    }

    private void OnImportClick(object? sender, RoutedEventArgs args) => Close(true);

    private void OnCancelClick(object? sender, RoutedEventArgs args) => Close(false);
}
