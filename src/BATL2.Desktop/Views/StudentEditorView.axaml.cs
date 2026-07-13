using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using BATL2.Desktop.ViewModels;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace BATL2.Desktop.Views;

public partial class StudentEditorView : UserControl
{
    private const string StudentFilesPath = "student_files";
    private static readonly string StudentIconsPath = Path.Combine("texture_files", "student_icons");
    private readonly Dictionary<TextBox, string> _lastValidNumericText = [];
    private bool _isNormalizingText;

    public StudentEditorView()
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

    private async void OnOpenStudentFileClick(object? sender, RoutedEventArgs args)
    {
        await OpenStudentFileAsync();
    }

    private async void OnSelectAvatarFileClick(object? sender, RoutedEventArgs args)
    {
        if (DataContext is not StudentEditorViewModel viewModel || TopLevel.GetTopLevel(this) is not { } topLevel)
        {
            return;
        }

        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "选择学生头像",
            AllowMultiple = false,
            SuggestedStartLocation = await FilePickerLocationTracker.ResolveStartFolderAsync(
                topLevel,
                StudentIconsPath),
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
            FilePickerLocationTracker.RememberSelectedFile(StudentIconsPath, path);
            viewModel.SetImagePath(path);
        }
    }

    private async void OnSaveStudentClick(object? sender, RoutedEventArgs args)
    {
        if (DataContext is not StudentEditorViewModel viewModel || TopLevel.GetTopLevel(this) is not Window owner)
        {
            return;
        }

        if (File.Exists(viewModel.SavePath) &&
            !await ConfirmationDialog.ShowAsync(
                owner,
                "覆盖学生文件",
                $"文件已存在：\n{viewModel.SavePath}\n\n是否覆盖？",
                "覆盖"))
        {
            return;
        }

        viewModel.SaveCommand.Execute(null);
    }

    private async void OnResetStudentClick(object? sender, RoutedEventArgs args)
    {
        if (DataContext is StudentEditorViewModel viewModel &&
            TopLevel.GetTopLevel(this) is Window owner &&
            await ConfirmationDialog.ShowAsync(
                owner,
                "重置学生信息",
                "当前页面中尚未保存的学生信息将被清空。是否继续？",
                "重置"))
        {
            viewModel.ResetCommand.Execute(null);
        }
    }

    private void OnOpenSaveFolderClick(object? sender, RoutedEventArgs args)
    {
        if (DataContext is not StudentEditorViewModel viewModel)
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

    private async Task OpenStudentFileAsync()
    {
        if (DataContext is not StudentEditorViewModel viewModel ||
            TopLevel.GetTopLevel(this) is not Window owner)
        {
            return;
        }

        var selectionViewModel = new StudentSelectionViewModel(
            WorkspacePaths.Root,
            [],
            singleSelectionMode: true);
        var window = new StudentSelectionWindow
        {
            Title = "读取本地学生数据",
            DataContext = selectionViewModel
        };
        if (await window.ShowDialog<bool>(owner) &&
            selectionViewModel.SelectedStudents.FirstOrDefault() is { SourcePath: { } path })
        {
            if (!viewModel.IsDefaultTemplateUnmodified() &&
                !await ConfirmationDialog.ShowAsync(
                    owner,
                    "读取学生文件",
                    "读取文件会替换当前页面内容，未保存的修改将丢失。是否继续？",
                    "读取"))
            {
                return;
            }

            viewModel.LoadFromFile(path);
        }
    }

    private async Task OpenStudentFilePickerLegacyAsync()
    {
        if (DataContext is not StudentEditorViewModel viewModel)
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
            Title = "读取本地学生数据",
            AllowMultiple = false,
            SuggestedStartLocation = await FilePickerLocationTracker.ResolveStartFolderAsync(topLevel, StudentFilesPath),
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

        if (files.Count == 0)
        {
            return;
        }

        var path = files[0].TryGetLocalPath();
        if (!string.IsNullOrWhiteSpace(path))
        {
            FilePickerLocationTracker.RememberSelectedFile(StudentFilesPath, path);
        }
        if (!string.IsNullOrWhiteSpace(path) &&
            await ConfirmationDialog.ShowAsync(
                owner,
                "读取学生文件",
                "读取文件会替换当前页面信息。未保存的修改将丢失，是否继续？",
                "读取"))
        {
            viewModel.LoadFromFile(path);
        }
    }

    private void OnNumericTextChanged(object? sender, TextChangedEventArgs args)
    {
        if (_isNormalizingText || sender is not TextBox textBox || textBox.Tag is not string rule)
        {
            return;
        }

        var text = textBox.Text ?? string.Empty;
        if (string.IsNullOrEmpty(text))
        {
            _lastValidNumericText[textBox] = text;
            return;
        }

        var parts = rule.Split(':');
        if (parts.Length != 4)
        {
            return;
        }

        if (parts[0] == "int")
        {
            NormalizeIntegerText(textBox, text, parts);
            return;
        }

        if (parts[0] == "double")
        {
            NormalizeDoubleText(textBox, text, parts);
            return;
        }

        if (parts[0] == "frame")
        {
            NormalizeFrameTimeEditText(textBox, text, parts);
        }
    }

    private void OnFrameTimeLostFocus(object? sender, RoutedEventArgs args)
    {
        if (sender is not TextBox textBox || textBox.Tag is not string rule)
        {
            return;
        }

        var text = textBox.Text ?? string.Empty;
        if (string.IsNullOrWhiteSpace(text) || text == ".")
        {
            return;
        }

        var parts = rule.Split(':');
        if (parts.Length != 4 ||
            parts[0] != "frame" ||
            !double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var min) ||
            !double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var max) ||
            !TimeDisplayFormatter.TryParseUserInput(text, out var value))
        {
            return;
        }

        var clamped = Math.Clamp(value, min, max);
        var rounded = Math.Round(clamped * 30, MidpointRounding.AwayFromZero) / 30;
        SetNormalizedText(textBox, TimeDisplayFormatter.Format(rounded));
        SetViewModelProperty(parts[3], rounded);
    }

    private void OnClockTextChanged(object? sender, TextChangedEventArgs args)
    {
        if (_isNormalizingText || sender is not TextBox textBox)
        {
            return;
        }

        if (!TimeDisplayFormatter.IsEditableText(textBox.Text))
        {
            RestoreLastValidText(textBox);
            return;
        }

        _lastValidNumericText[textBox] = textBox.Text ?? string.Empty;
    }

    private void OnExOptionClockTextChanged(object? sender, TextChangedEventArgs args)
    {
        if (_isNormalizingText || sender is not TextBox textBox)
        {
            return;
        }

        var isAdvancedSeconds = textBox.Tag is "ex-option-projectile" or "ex-option-recovery";
        if (isAdvancedSeconds)
        {
            if (!TimeDisplayFormatter.IsSecondsEditableText(textBox.Text))
            {
                RestoreLastValidText(textBox);
                return;
            }

            _lastValidNumericText[textBox] = textBox.Text ?? string.Empty;
            return;
        }

        OnClockTextChanged(sender, args);
    }

    private void OnExOptionClockLostFocus(object? sender, RoutedEventArgs args)
    {
        if (sender is not TextBox { DataContext: ExSkillEditorItemViewModel option } textBox ||
            textBox.Tag is not string field)
        {
            return;
        }

        var isAdvancedSeconds = field is "ex-option-projectile" or "ex-option-recovery";
        var parsed = isAdvancedSeconds
            ? TimeDisplayFormatter.TryParseSecondsInput(textBox.Text, out var value)
            : TimeDisplayFormatter.TryParseUserInput(textBox.Text, out value);
        if (!parsed)
        {
            SetNormalizedText(textBox, field == "ex-option-projectile"
                ? option.ProjectileDisplay
                : field == "ex-option-recovery"
                    ? option.RecoveryDisplay
                    : textBox.Text ?? string.Empty);
            return;
        }

        if (field == "ex-option-pre")
        {
            option.PreCastSeconds = value;
            SetNormalizedText(textBox, option.PreCastDisplay);
        }
        else if (field == "ex-option-duration")
        {
            option.DurationSeconds = value;
            SetNormalizedText(textBox, option.DurationDisplay);
        }
        else if (field == "ex-option-projectile")
        {
            option.ProjectileSeconds = value;
            SetNormalizedText(textBox, option.ProjectileDisplay);
        }
        else if (field == "ex-option-recovery")
        {
            option.RecoverySeconds = value;
            SetNormalizedText(textBox, option.RecoveryDisplay);
        }
    }

    private void OnSkillEffectClockLostFocus(object? sender, RoutedEventArgs args)
    {
        if (sender is not TextBox { DataContext: SkillEffectEditorItemViewModel effect } textBox ||
            textBox.Tag is not string field ||
            !TimeDisplayFormatter.TryParseUserInput(textBox.Text, out var value))
        {
            return;
        }

        switch (field)
        {
            case "effect-cooldown" when effect.IsPrimaryEffect:
                effect.CooldownSeconds = value;
                SetNormalizedText(textBox, effect.CooldownDisplay);
                break;
            case "effect-pre":
                effect.PreCastSeconds = value;
                SetNormalizedText(textBox, effect.PreCastDisplay);
                break;
            case "effect-duration":
                effect.DurationSeconds = value;
                SetNormalizedText(textBox, effect.DurationDisplay);
                break;
        }
    }

    private void OnNormalCooldownLostFocus(object? sender, RoutedEventArgs args)
    {
        if (sender is not TextBox textBox ||
            DataContext is not StudentEditorViewModel viewModel ||
            !TimeDisplayFormatter.TryParseUserInput(textBox.Text, out var value))
        {
            return;
        }

        viewModel.NormalCooldown = value;
        SetNormalizedText(textBox, viewModel.NormalCooldownDisplay);
    }

    private void NormalizeIntegerText(TextBox textBox, string text, string[] parts)
    {
        if (!int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var min) ||
            !int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var max))
        {
            return;
        }

        if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
        {
            RestoreLastValidText(textBox);
            return;
        }

        var clamped = Math.Clamp(value, min, max);
        var normalized = clamped.ToString(CultureInfo.InvariantCulture);
        SetNormalizedText(textBox, normalized);
        SetViewModelProperty(parts[3], clamped);
    }

    private void NormalizeDoubleText(TextBox textBox, string text, string[] parts)
    {
        if (!double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var min) ||
            !double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var max))
        {
            return;
        }

        if (text == ".")
        {
            _lastValidNumericText[textBox] = text;
            return;
        }

        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
        {
            RestoreLastValidText(textBox);
            return;
        }

        var clamped = Math.Clamp(value, min, max);
        if (value != clamped)
        {
            SetNormalizedText(textBox, FormatDouble(clamped));
        }
        else
        {
            _lastValidNumericText[textBox] = text;
        }

        SetViewModelProperty(parts[3], clamped);
    }

    private void NormalizeFrameTimeEditText(TextBox textBox, string text, string[] parts)
    {
        if (!double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var min) ||
            !double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var max))
        {
            return;
        }

        if (text == "." || text.EndsWith(".", StringComparison.Ordinal))
        {
            _lastValidNumericText[textBox] = text;
            return;
        }

        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
        {
            RestoreLastValidText(textBox);
            return;
        }

        var clamped = Math.Clamp(value, min, max);
        if (value != clamped)
        {
            SetNormalizedText(textBox, FormatDouble(clamped));
        }
        else
        {
            _lastValidNumericText[textBox] = text;
        }
    }

    private void RestoreLastValidText(TextBox textBox)
    {
        var previous = _lastValidNumericText.GetValueOrDefault(textBox, string.Empty);
        SetNormalizedText(textBox, previous);
    }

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

    private static string FormatDouble(double value) =>
        value.ToString("0.############", CultureInfo.InvariantCulture);

    private static string FormatFrameTime(double value) =>
        value.ToString("0.0##", CultureInfo.InvariantCulture);

    private void SetViewModelProperty(string propertyName, object value)
    {
        var property = DataContext?.GetType().GetProperty(propertyName);
        if (property is null || !property.CanWrite)
        {
            return;
        }

        property.SetValue(DataContext, Convert.ChangeType(value, property.PropertyType, CultureInfo.InvariantCulture));
    }
}
