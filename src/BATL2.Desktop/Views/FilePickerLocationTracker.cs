using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using BATL2.Desktop;

namespace BATL2.Desktop.Views;

internal static class FilePickerLocationTracker
{
    private static readonly Dictionary<string, string> LastOpenedDirectories =
        new(StringComparer.OrdinalIgnoreCase);
    private static string? _lastOpenedDirectory;

    public static async Task<IStorageFolder?> ResolveStartFolderAsync(TopLevel topLevel, string preferredRelativePath)
    {
        var key = NormalizeKey(preferredRelativePath);
        var preferredPath = WorkspacePaths.Resolve(preferredRelativePath);
        var path = Directory.Exists(preferredPath)
            ? preferredPath
            : LastOpenedDirectories.GetValueOrDefault(key) ?? _lastOpenedDirectory;
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
        {
            return null;
        }

        try
        {
            return await topLevel.StorageProvider.TryGetFolderFromPathAsync(path);
        }
        catch
        {
            return null;
        }
    }

    public static void RememberSelectedFile(string preferredRelativePath, string path)
    {
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(directory) && Directory.Exists(directory))
        {
            LastOpenedDirectories[NormalizeKey(preferredRelativePath)] = directory;
            _lastOpenedDirectory = directory;
        }
    }

    private static string NormalizeKey(string path) =>
        path.Replace(Path.AltDirectorySeparatorChar, Path.DirectorySeparatorChar).TrimEnd(Path.DirectorySeparatorChar);
}
