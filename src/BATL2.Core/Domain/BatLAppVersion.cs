using System.Reflection;

namespace BATL2.Core.Domain;

public static class BatLAppVersion
{
    public static string Current { get; } = ResolveCurrent();

    public static bool IsSynchronized(string? fileVersion) =>
        string.Equals(Normalize(fileVersion), Current, StringComparison.OrdinalIgnoreCase);

    public static string BuildMismatchNotice(string? fileVersion)
    {
        if (IsSynchronized(fileVersion))
        {
            return string.Empty;
        }

        var displayVersion = string.IsNullOrWhiteSpace(fileVersion)
            ? "未记录"
            : $"v{Normalize(fileVersion)}";
        return $"；版本不同步（文件：{displayVersion}，当前：v{Current}）";
    }

    private static string ResolveCurrent()
    {
        var informational = typeof(BatLAppVersion).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
            .InformationalVersion;
        if (!string.IsNullOrWhiteSpace(informational))
        {
            return informational.Split('+', 2)[0];
        }

        return typeof(BatLAppVersion).Assembly.GetName().Version is { } version
            ? $"{version.Major}.{version.Minor}.{version.Build}"
            : "0.0.0";
    }

    private static string Normalize(string? version) =>
        (version ?? string.Empty).Trim().TrimStart('v', 'V').Split('+', 2)[0];
}
