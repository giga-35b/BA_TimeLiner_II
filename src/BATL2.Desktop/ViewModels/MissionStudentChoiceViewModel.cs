using System;
using System.Collections.Generic;
using System.IO;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using BATL2.Core.Domain;

namespace BATL2.Desktop.ViewModels;

public sealed class MissionStudentChoiceViewModel : ViewModelBase
{
    private static readonly Dictionary<string, Bitmap> IconCache = new(StringComparer.OrdinalIgnoreCase);
    private bool _isSelected;

    public MissionStudentChoiceViewModel(StudentSnapshot student, string workspaceRoot)
    {
        Student = student;
        Icon = LoadIcon(student.ImagePath, workspaceRoot);
        BackgroundBrush = new SolidColorBrush(Color.FromRgb(student.ColorR, student.ColorG, student.ColorB));
    }

    public StudentSnapshot Student { get; }

    public string Id => Student.Id;

    public string DisplayName => Student.DisplayName;

    public Bitmap? Icon { get; }

    public IBrush BackgroundBrush { get; }

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (SetProperty(ref _isSelected, value))
            {
                OnPropertyChanged(nameof(BorderBrush));
            }
        }
    }

    public IBrush BorderBrush => IsSelected ? Brushes.White : Brushes.Transparent;

    private static Bitmap? LoadIcon(string? imagePath, string workspaceRoot)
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

                if (!IconCache.TryGetValue(candidate, out var icon))
                {
                    icon = new Bitmap(candidate);
                    IconCache[candidate] = icon;
                }
                return icon;
            }
            catch (Exception)
            {
                // A missing/broken icon must not block mission editing.
            }
        }

        return null;
    }
}
