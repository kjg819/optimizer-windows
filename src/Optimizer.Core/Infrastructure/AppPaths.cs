namespace Optimizer.Core.Infrastructure;

/// <summary>앱이 사용하는 로컬 데이터 경로.</summary>
public static class AppPaths
{
    public static string Root { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Optimizer");

    public static string Logs => Path.Combine(Root, "logs");
    public static string Journal => Path.Combine(Root, "journal");
    public static string Icons => Path.Combine(Root, "cache", "icons");
    public static string SettingsFile => Path.Combine(Root, "settings.json");
    public static string UpdateCheck => Path.Combine(Root, "update-check.json");
    public static string Definitions => Path.Combine(Root, "definitions");
    public static string CleanupDefinitions => Path.Combine(Definitions, "cleanup.json");

    public static void EnsureCreated()
    {
        Directory.CreateDirectory(Root);
        Directory.CreateDirectory(Logs);
        Directory.CreateDirectory(Journal);
        Directory.CreateDirectory(Icons);
        Directory.CreateDirectory(Definitions);
    }
}
