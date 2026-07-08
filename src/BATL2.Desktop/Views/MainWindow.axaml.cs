using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Avalonia.Styling;
using BATL2.Desktop.ViewModels;

namespace BATL2.Desktop.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnWindowKeyDown, RoutingStrategies.Tunnel);
        AddHandler(PointerPressedEvent, OnWindowPointerPressed, RoutingStrategies.Tunnel);
    }

    private void OnWindowPointerPressed(object? sender, PointerPressedEventArgs args)
    {
        if (args.Source is Visual source && source.FindAncestorOfType<TextBox>(includeSelf: true) is not null)
        {
            return;
        }

        Focus();
    }

    private void OnWindowKeyDown(object? sender, KeyEventArgs args)
    {
        if (MainTabControl.SelectedIndex != 3 ||
            DataContext is not MainWindowViewModel viewModel ||
            args.KeyModifiers != KeyModifiers.Control)
        {
            return;
        }

        if (args.Key == Key.Z)
        {
            viewModel.Mission.UndoSkillEdit();
            args.Handled = true;
        }
        else if (args.Key == Key.Y)
        {
            viewModel.Mission.RedoSkillEdit();
            args.Handled = true;
        }
    }

    private void OnThemeToggleClick(object? sender, RoutedEventArgs args)
    {
        if (DataContext is not MainWindowViewModel viewModel || sender is not CheckBox checkBox)
        {
            return;
        }

        viewModel.IsDarkMode = checkBox.IsChecked == true;
        Application.Current!.RequestedThemeVariant = viewModel.IsDarkMode ? ThemeVariant.Dark : ThemeVariant.Light;
        Classes.Set("light", viewModel.IsLightMode);
    }

}
