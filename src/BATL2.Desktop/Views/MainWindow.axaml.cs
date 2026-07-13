using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Avalonia.Styling;
using BATL2.Desktop.Services;
using BATL2.Desktop.ViewModels;
using System;
using System.Linq;
using System.Runtime.InteropServices;

namespace BATL2.Desktop.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnWindowKeyDown, RoutingStrategies.Tunnel);
        AddHandler(PointerPressedEvent, OnWindowPointerPressed, RoutingStrategies.Tunnel);
        Opened += OnWindowOpened;
    }

    private async void OnWindowOpened(object? sender, EventArgs args)
    {
        DiagnosticLog.WriteUserAction(
            "MainWindow.Opened",
            $"os={RuntimeInformation.OSDescription}; version={Environment.OSVersion.Version}");

        if (!IsWindows10())
        {
            return;
        }

        DiagnosticLog.Write("Windows 10 environment detected; showing compatibility warning");
        await ConfirmationDialog.ShowInfoAsync(
            this,
            "Win10 兼容性提醒",
            "检测到当前系统可能是 Windows 10。\n\nBATL2 当前在部分 Win10 测试机上可能出现闪退或卡死。如果遇到问题，请将程序目录下 logs 文件夹中的日志一并反馈，方便后续定位。",
            "我知道了");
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
            DiagnosticLog.WriteUserAction("Hotkey.Undo", "source=MainWindow");
            this.GetVisualDescendants()
                .OfType<MissionPageView>()
                .FirstOrDefault()
                ?.UndoSkillEditWithEditorRefresh();
            args.Handled = true;
        }
        else if (args.Key == Key.Y)
        {
            DiagnosticLog.WriteUserAction("Hotkey.Redo", "source=MainWindow");
            this.GetVisualDescendants()
                .OfType<MissionPageView>()
                .FirstOrDefault()
                ?.RedoSkillEditWithEditorRefresh();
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
        DiagnosticLog.WriteUserAction("Theme.Toggle", viewModel.IsDarkMode ? "dark" : "light");
        Application.Current!.RequestedThemeVariant = viewModel.IsDarkMode ? ThemeVariant.Dark : ThemeVariant.Light;
        Classes.Set("light", viewModel.IsLightMode);
    }

    private static bool IsWindows10()
    {
        if (!OperatingSystem.IsWindows())
        {
            return false;
        }

        var version = Environment.OSVersion.Version;
        return version.Major == 10 && version.Build < 22000;
    }
}
