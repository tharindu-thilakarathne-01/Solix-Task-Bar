using System.IO;

namespace SolixTaskbar.Core;

/// <summary>
/// Application-wide constants and safe storage paths.
/// </summary>
public static class AppConstants
{
    public const string AppName = "Solix Taskbar";
    public const string AppVersion = "0.1.0";
    // Set this to your public GitHub Releases API URL when publishing, e.g.:
    // "https://api.github.com/repos/<owner>/<repo>/releases/latest"
    public const string UpdateReleaseApiUrl = "https://api.github.com/repos/tharindu-thilakarathne-01/Solix-Task-Bar/releases/latest";
    public const string DeveloperGitHubUrl = "https://github.com/tharindu-thilakarathne-01/Solix-Task-Bar";
    public const string SingleInstanceMutexName = @"Local\SolixTaskbar.SingleInstance.Mutex";
    public const int CurrentSettingsSchemaVersion = 1;
    public const long MaxLogFileBytes = 2 * 1024 * 1024; // 2 MB cap per log file

    public static string DataDirectory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "SolixTaskbar");

    public static string SettingsFilePath { get; } = Path.Combine(DataDirectory, "settings.json");
    public static string SettingsBackupPath { get; } = Path.Combine(DataDirectory, "settings.bak.json");
    public static string LogsDirectory { get; } = Path.Combine(DataDirectory, "Logs");
    public static string LogFilePath { get; } = Path.Combine(LogsDirectory, "solix-taskbar.log");
}

