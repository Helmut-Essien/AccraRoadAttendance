using System;
using System.ComponentModel;
using System.Windows;
using MaterialDesignThemes.Wpf;
using Microsoft.Win32;

namespace AccraRoadAttendance.Services
{
    /// <summary>
    /// Single owner of theme state: persists the chosen mode, applies the
    /// Material Design palette and swaps the token dictionary at runtime.
    /// Initialize() must run before the first window is created.
    /// </summary>
    public sealed class ThemeService : INotifyPropertyChanged
    {
        private readonly AppSettingsStore _settingsStore;
        private readonly PaletteHelper _paletteHelper = new();
        private AppTheme _theme = AppTheme.System;
        private bool _isDark;

        public ThemeService(AppSettingsStore settingsStore)
        {
            _settingsStore = settingsStore;
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public event EventHandler? ThemeChanged;

        public AppTheme Theme => _theme;

        public bool IsDarkTheme
        {
            get => _isDark;
            private set
            {
                if (_isDark == value)
                    return;
                _isDark = value;
                OnPropertyChanged(nameof(IsDarkTheme));
            }
        }

        public void Initialize()
        {
            _theme = _settingsStore.LoadTheme();
            Apply(_theme, persist: false);
        }

        public void SetTheme(AppTheme theme)
        {
            _theme = theme;
            Apply(theme, persist: true);
        }

        public void Toggle()
        {
            SetTheme(_isDark ? AppTheme.Light : AppTheme.Dark);
        }

        private void Apply(AppTheme theme, bool persist)
        {
            var isDark = theme switch
            {
                AppTheme.Light => false,
                AppTheme.Dark => true,
                _ => IsSystemDark()
            };

            IsDarkTheme = isDark;

            var materialTheme = _paletteHelper.GetTheme();
            materialTheme.SetBaseTheme(isDark ? BaseTheme.Dark : BaseTheme.Light);
            _paletteHelper.SetTheme(materialTheme);

            SwapTokenDictionary(isDark);

            if (persist)
                _settingsStore.SaveTheme(theme);

            OnPropertyChanged(nameof(Theme));
            ThemeChanged?.Invoke(this, EventArgs.Empty);
        }

        private static void SwapTokenDictionary(bool isDark)
        {
            var app = Application.Current;
            if (app is null)
                return;

            var dictionaries = app.Resources.MergedDictionaries;
            var index = -1;
            for (var i = 0; i < dictionaries.Count; i++)
            {
                var source = dictionaries[i].Source;
                if (source is null)
                    continue;

                var name = GetFileName(source);
                if (name.StartsWith("Tokens.", StringComparison.OrdinalIgnoreCase))
                {
                    index = i;
                    break;
                }
            }

            var replacement = new ResourceDictionary
            {
                Source = new Uri(
                    $"pack://application:,,,/AccraRoadAttendance;component/Themes/Tokens.{(isDark ? "Dark" : "Light")}.xaml",
                    UriKind.Absolute)
            };

            if (index >= 0)
            {
                dictionaries.RemoveAt(index);
                dictionaries.Insert(index, replacement);
            }
            else
            {
                dictionaries.Add(replacement);
            }
        }

        private static string GetFileName(Uri source)
        {
            var text = source.OriginalString;
            var slash = text.LastIndexOf('/');
            return slash >= 0 ? text[(slash + 1)..] : text;
        }

        private static bool IsSystemDark()
        {
            try
            {
                var value = Registry.GetValue(
                    @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                    "AppsUseLightTheme",
                    1);
                return value is int appsUseLightTheme && appsUseLightTheme == 0;
            }
            catch
            {
                return false;
            }
        }

        private void OnPropertyChanged(string propertyName) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
