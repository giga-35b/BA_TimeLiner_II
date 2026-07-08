using System;
using System.Collections.Generic;
using System.IO;

namespace BATL2.Desktop;

public static class WorkspacePaths
{
    public static string Root { get; } = ResolveRoot();

    public static string StudentFiles => Path.Combine(Root, "student_files");

    public static string StageFiles => Path.Combine(Root, "mission_files");

    public static string PlanFiles => Path.Combine(Root, "plan_files");

    public static string StudentIcons => Path.Combine(Root, "texture_files", "student_icons");

    public static string EnemyIcons => Path.Combine(Root, "texture_files", "enemy_icons");

    public static string Resolve(string relativePath) =>
        Path.GetFullPath(Path.Combine(Root, relativePath));

    private static string ResolveRoot()
    {
        foreach (var origin in CandidateOrigins())
        {
            for (var directory = new DirectoryInfo(origin); directory is not null; directory = directory.Parent)
            {
                if (LooksLikeSourceRoot(directory.FullName) || LooksLikeDistributionRoot(directory.FullName))
                {
                    return directory.FullName;
                }
            }
        }

        return Path.GetFullPath(AppContext.BaseDirectory);
    }

    private static IEnumerable<string> CandidateOrigins()
    {
        yield return Path.GetFullPath(AppContext.BaseDirectory);
        yield return Path.GetFullPath(Environment.CurrentDirectory);
    }

    private static bool LooksLikeSourceRoot(string path) =>
        File.Exists(Path.Combine(path, "Directory.Build.props")) &&
        Directory.Exists(Path.Combine(path, "src"));

    private static bool LooksLikeDistributionRoot(string path) =>
        Directory.Exists(Path.Combine(path, "student_files")) &&
        Directory.Exists(Path.Combine(path, "texture_files")) &&
        Directory.Exists(Path.Combine(path, "mission_files")) &&
        Directory.Exists(Path.Combine(path, "plan_files"));
}
