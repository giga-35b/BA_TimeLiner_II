using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using BATL2.Core.Domain;

namespace BATL2.Desktop.ViewModels;

public sealed class CardOrderSimulationViewModel
{
    public CardOrderSimulationViewModel(
        IReadOnlyList<CardOrderSimulationRowViewModel> rows,
        int handSize,
        string note)
    {
        Rows = new ObservableCollection<CardOrderSimulationRowViewModel>(rows);
        HandSize = handSize;
        Note = note;
    }

    public ObservableCollection<CardOrderSimulationRowViewModel> Rows { get; }

    public int HandSize { get; }

    public string Note { get; }

    public bool HasRows => Rows.Count > 0;
}

public sealed class CardOrderSimulationRowViewModel
{
    public CardOrderSimulationRowViewModel(
        CardOrderSimulationActionViewModel? action,
        CardOrderSimulationStateViewModel state,
        string message = "")
    {
        Action = action;
        State = state;
        Message = message;
    }

    public CardOrderSimulationActionViewModel? Action { get; }

    public bool HasAction => Action is not null;

    public CardOrderSimulationStateViewModel State { get; }

    public string Message { get; }

    public bool HasMessage => !string.IsNullOrWhiteSpace(Message);
}

public sealed class CardOrderSimulationActionViewModel
{
    public CardOrderSimulationActionViewModel(
        int index,
        string trigger,
        StudentSnapshot student,
        string exLabel,
        string stateHint,
        bool isStateHintWarning,
        string workspaceRoot)
    {
        Index = index;
        Trigger = trigger;
        TriggerColumnText = trigger.EndsWith(".0", StringComparison.Ordinal) ? $"{trigger}  " : trigger;
        DisplayName = student.DisplayName;
        ExLabel = exLabel;
        StateHint = stateHint;
        IsStateHintWarning = isStateHintWarning;
        StateHintBrush = isStateHintWarning ? Brushes.Gold : Brushes.LightSkyBlue;
        Icon = CardOrderSimulationIconLoader.Load(student.ImagePath, workspaceRoot);
        BackgroundBrush = new SolidColorBrush(Color.FromRgb(student.ColorR, student.ColorG, student.ColorB));
    }

    public int Index { get; }

    public string Trigger { get; }

    public string TriggerColumnText { get; }

    public string DisplayName { get; }

    public string ExLabel { get; }

    public string StateHint { get; }

    public bool HasStateHint => !string.IsNullOrWhiteSpace(StateHint);

    public bool IsStateHintWarning { get; }

    public IBrush StateHintBrush { get; }

    public Bitmap? Icon { get; }

    public IBrush BackgroundBrush { get; }
}

public sealed class CardOrderSimulationStateViewModel
{
    public CardOrderSimulationStateViewModel(
        IReadOnlyList<CardOrderSimulationCardViewModel> handCards,
        IReadOnlyList<CardOrderSimulationCardViewModel> deckCards)
    {
        HandCards = new ObservableCollection<CardOrderSimulationCardViewModel>(handCards);
        DeckCards = new ObservableCollection<CardOrderSimulationCardViewModel>(deckCards);
    }

    public ObservableCollection<CardOrderSimulationCardViewModel> HandCards { get; }

    public ObservableCollection<CardOrderSimulationCardViewModel> DeckCards { get; }

    public bool HasDeckCards => DeckCards.Count > 0;
}

public sealed class CardOrderSimulationCardViewModel
{
    public CardOrderSimulationCardViewModel(
        StudentSnapshot student,
        bool isNextExCard,
        bool isCopiedCard,
        bool isCopyTransformPending,
        bool isUnavailable,
        string workspaceRoot)
    {
        DisplayName = isCopyTransformPending
            ? $"{student.DisplayName}（复制前摇中）"
            : isCopiedCard
                ? $"{student.DisplayName}（莉音超链接）"
                : student.DisplayName;
        IsUnavailable = isUnavailable;
        Icon = CardOrderSimulationIconLoader.Load(student.ImagePath, workspaceRoot, isUnavailable);
        BackgroundBrush = isUnavailable
            ? new SolidColorBrush(Color.FromRgb(96, 96, 96))
            : new SolidColorBrush(Color.FromRgb(student.ColorR, student.ColorG, student.ColorB));
        BorderBrush = isNextExCard
            ? Brushes.Gold
            : isCopiedCard
                ? Brushes.LightSkyBlue
                : Brushes.Transparent;
        BorderThickness = isNextExCard
            ? new Thickness(2)
            : isCopiedCard
                ? new Thickness(1)
                : new Thickness(0);
    }

    public string DisplayName { get; }

    public bool IsUnavailable { get; }

    public Bitmap? Icon { get; }

    public IBrush BackgroundBrush { get; }

    public IBrush BorderBrush { get; }

    public Thickness BorderThickness { get; }
}

internal static class CardOrderSimulationIconLoader
{
    private static readonly Dictionary<string, Bitmap> IconCache = new(StringComparer.OrdinalIgnoreCase);

    public static Bitmap? Load(string? imagePath, string workspaceRoot, bool grayscale = false)
    {
        if (string.IsNullOrWhiteSpace(imagePath))
        {
            return null;
        }

        string[] candidates = Path.IsPathFullyQualified(imagePath)
            ? [imagePath]
            : [Path.Combine(workspaceRoot, imagePath), Path.Combine(workspaceRoot, "src", imagePath)];
        foreach (var candidate in candidates)
        {
            try
            {
                if (!File.Exists(candidate))
                {
                    continue;
                }

                var cacheKey = grayscale ? $"{candidate}|grayscale" : candidate;
                if (!IconCache.TryGetValue(cacheKey, out var icon))
                {
                    if (!IconCache.TryGetValue(candidate, out var source))
                    {
                        source = new Bitmap(candidate);
                        IconCache[candidate] = source;
                    }
                    icon = grayscale ? CreateGrayscale(source) : source;
                    IconCache[cacheKey] = icon;
                }
                return icon;
            }
            catch (Exception)
            {
                // Broken/missing icons should not block simulation.
            }
        }

        return null;
    }

    private static Bitmap CreateGrayscale(Bitmap source)
    {
        var bitmap = new WriteableBitmap(
            source.PixelSize,
            source.Dpi,
            PixelFormat.Bgra8888,
            AlphaFormat.Premul);
        using var framebuffer = bitmap.Lock();
        source.CopyPixels(framebuffer);
        var length = framebuffer.RowBytes * framebuffer.Size.Height;
        var pixels = new byte[length];
        Marshal.Copy(framebuffer.Address, pixels, 0, length);
        for (var y = 0; y < framebuffer.Size.Height; y++)
        {
            var row = y * framebuffer.RowBytes;
            for (var x = 0; x < framebuffer.Size.Width; x++)
            {
                var offset = row + x * 4;
                var gray = (byte)((pixels[offset] * 29 + pixels[offset + 1] * 150 + pixels[offset + 2] * 77 + 128) >> 8);
                pixels[offset] = gray;
                pixels[offset + 1] = gray;
                pixels[offset + 2] = gray;
            }
        }
        Marshal.Copy(pixels, 0, framebuffer.Address, length);
        return bitmap;
    }
}
