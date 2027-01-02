using System;
using System.IO;
using System.Text.Json;

namespace AccraRoadAttendance.Services
{
    public enum AppTheme
    {
        System,
        Light,
        Dark
    }

    /// <summary>
    /// Persists user preferences (currently only the theme) to
    /// %LocalAppData%\AccraRoadAttendance\settings.json.
    /// Failures are deliberately non-fatal: the app falls back to defaults.
    /// </summary>
    public sealed class AppSettingsStore
    {
        private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

        public AppSettingsStore()
            : this(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "AccraRoadAttendance",
                "settings.json"))
        {
        }

        public AppSettingsStore(string filePath)
        {
            FilePath = filePath;
        }

        public string FilePath { get; }

        public AppTheme LoadTheme()
        {
            try
            {
                if (!File.Exists(FilePath))
                    return AppTheme.System;

                var json = File.ReadAllText(FilePath);
                var document = JsonSerializer.Deserialize<SettingsDocument>(json, JsonOptions);
                return Enum.TryParse<AppTheme>(document?.Theme, ignoreCase: true, out var theme)
                    ? theme
                    : AppTheme.System;
            }
            catch
            {
                return AppTheme.System;
            }
        }

        public void SaveTheme(AppTheme theme)
        {
            try
            {
                var directory = Path.GetDirectoryName(FilePath);
                if (!string.IsNullOrEmpty(directory))
                    Directory.CreateDirectory(directory);

                var json = JsonSerializer.Serialize(new SettingsDocument { Theme = theme.ToString() }, JsonOptions);
                File.WriteAllText(FilePath, json);
            }
            catch
            {
                // Preferences must never break the app.
            }
        }

        private sealed class SettingsDocument
        {
            public string? Theme { get; set; }
        }
    }
}
