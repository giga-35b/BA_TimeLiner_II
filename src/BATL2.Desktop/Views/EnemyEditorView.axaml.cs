using System.Diagnostics;
using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using BATL2.Desktop.ViewModels;

namespace BATL2.Desktop.Views;

public partial class EnemyEditorView : UserControl
{
    private const string StageFilesPath = "mission_files";
    private static readonly string EnemyIconsPath = Path.Combine("texture_files", "enemy_icons");

    public EnemyEditorView()
    {
        InitializeComponent();
        AddHandler(PointerPressedEvent, OnPagePointerPressed, RoutingStrategies.Tunnel);
    }

    private void OnPagePointerPressed(object? sender, PointerPressedEventArgs args)
    {
        if (args.Source is Visual source && source.FindAncestorOfType<TextBox>(includeSelf: true) is null)
        {
            Focus();
        }
    }

    private async void OnOpenEnemyFileClick(object? sender, RoutedEventArgs args)
    {
        if (DataContext is not EnemyEditorViewModel viewModel || TopLevel.GetTopLevel(this) is not { } topLevel)
        {
            return;
        }

        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "读取敌人/关卡文件",
            AllowMultiple = false,
            SuggestedStartLocation = await FilePickerLocationTracker.ResolveStartFolderAsync(topLevel, StageFilesPath),
            FileTypeFilter =
            [
                new FilePickerFileType("JSON 文件")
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
            viewModel.LoadFromFile(path);
        }
    }

    private async void OnSelectMainEnemyImageClick(object? sender, RoutedEventArgs args)
    {
        if (DataContext is not EnemyEditorViewModel viewModel || TopLevel.GetTopLevel(this) is not { } topLevel)
        {
            return;
        }

        Directory.CreateDirectory(WorkspacePaths.EnemyIcons);
        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "选择主敌人头像",
            AllowMultiple = false,
            SuggestedStartLocation = await FilePickerLocationTracker.ResolveStartFolderAsync(topLevel, EnemyIconsPath),
            FileTypeFilter =
            [
                new FilePickerFileType("图片文件")
                {
                    Patterns = ["*.png", "*.jpg", "*.jpeg", "*.bmp", "*.webp"],
                    MimeTypes = ["image/png", "image/jpeg", "image/bmp", "image/webp"]
                },
                FilePickerFileTypes.All
            ]
        });

        if (files.Count > 0 && files[0].TryGetLocalPath() is { } path)
        {
            FilePickerLocationTracker.RememberSelectedFile(EnemyIconsPath, path);
            viewModel.SetMainEnemyImagePath(path);
        }
    }

    private async void OnSaveEnemyFileClick(object? sender, RoutedEventArgs args)
    {
        if (DataContext is not EnemyEditorViewModel viewModel || TopLevel.GetTopLevel(this) is not Window owner)
        {
            return;
        }

        if (File.Exists(viewModel.SavePath) &&
            !await ConfirmationDialog.ShowAsync(
                owner,
                "覆盖敌人/关卡文件",
                $"文件已存在：\n{viewModel.SavePath}\n\n是否覆盖？",
                "覆盖"))
        {
            return;
        }

        viewModel.SaveCommand.Execute(null);
    }

    private async void OnResetEnemyFileClick(object? sender, RoutedEventArgs args)
    {
        if (DataContext is EnemyEditorViewModel viewModel &&
            TopLevel.GetTopLevel(this) is Window owner &&
            await ConfirmationDialog.ShowAsync(
                owner,
                "重置敌人/关卡信息",
                "当前页面中尚未保存的敌人/关卡信息将被清空。是否继续？",
                "重置"))
        {
            viewModel.ResetCommand.Execute(null);
        }
    }

    private void OnOpenSaveFolderClick(object? sender, RoutedEventArgs args)
    {
        if (DataContext is not EnemyEditorViewModel viewModel)
        {
            return;
        }

        Directory.CreateDirectory(viewModel.SaveDirectory);
        Process.Start(new ProcessStartInfo
        {
            FileName = viewModel.SaveDirectory,
            UseShellExecute = true
        });
    }
}
