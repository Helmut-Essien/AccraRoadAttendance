using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using AccraRoadAttendance.Services;
using AccraRoadAttendance.Views.Pages.Attendance;

namespace AccraRoadAttendance.Views.Dev
{
    /// <summary>
    /// DEBUG-only gallery of tokens, text styles, controls and states in both themes.
    /// Open with: dotnet run --project AccraRoadAttendance -- --ui-gallery
    /// </summary>
    public partial class ThemeGallery : Window, IDataErrorInfo
    {
        public ThemeGallery()
        {
            InitializeComponent();
            DataContext = this;

            // QA helper: UI_GALLERY_SCROLL=<offset> opens the gallery pre-scrolled.
            Loaded += (_, _) =>
            {
                if (double.TryParse(
                        Environment.GetEnvironmentVariable("UI_GALLERY_SCROLL"),
                        System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture,
                        out var offset))
                {
                    Dispatcher.InvokeAsync(
                        () => GalleryScroll.ScrollToVerticalOffset(offset),
                        System.Windows.Threading.DispatcherPriority.Loaded);
                }
            };
        }

        public ObservableCollection<SampleRow> SampleRows { get; } = new()
        {
            new SampleRow("Kofi Mensah", "Admin", "Active"),
            new SampleRow("Ama Serwaa", "User", "Active"),
            new SampleRow("Yaw Boateng", "User", "Active"),
            new SampleRow("Akosua Adjei", "User", "Active")
        };

        public string InvalidText { get; set; } = "Invalid value";

        public string Error => string.Empty;

        public string this[string columnName] =>
            columnName == nameof(InvalidText) ? "This field is required." : string.Empty;

        private void ToggleTheme_Click(object sender, RoutedEventArgs e)
        {
            if (Application.Current is App app)
                app.ThemeService.Toggle();
        }

        private async void ShowConfirmDialog_Click(object sender, RoutedEventArgs e)
        {
            await new DialogService().ConfirmAsync(
                this,
                "Delete member",
                "Delete Kofi Mensah? This cannot be undone.",
                confirmText: "Delete",
                cancelText: "Cancel",
                destructive: true);
        }

        private async void ShowMessageDialog_Click(object sender, RoutedEventArgs e)
        {
            await new DialogService().ShowMessageAsync(
                this,
                "Sign-in help",
                "Sign in with the email and password for your church account.\n\nIf you cannot sign in, ask an administrator to reset your password.");
        }

        private void ShowSaveAttendanceDialog_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new VisitorsInputWindow
            {
                Owner = this,
                Visitors = 3,
                Children = 5,
                OfferingAmount = 125.50m,
                ServiceTheme = "Walking in faith"
            };
            dialog.SetRollSummary(12, 2, 0, 14);
            dialog.ShowDialog();
        }
    }

    public sealed record SampleRow(string Name, string Role, string Status);
}
