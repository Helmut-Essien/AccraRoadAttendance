using AccraRoadAttendance.Services;
using AccraRoadAttendance.Views.Pages.Attendance;
using AccraRoadAttendance.Views.Pages.Dashboard;
using AccraRoadAttendance.Views.Pages.Members;
using AccraRoadAttendance.Views.Pages.Reports;
using AccraRoadAttendance.Views.Pages.Users;
using MaterialDesignThemes.Wpf;
using Microsoft.Extensions.DependencyInjection;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;

namespace AccraRoadAttendance.Views
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow : Window, INotifyPropertyChanged
    {
        private readonly INavigationService _navigationService;
        private readonly CurrentUserService _currentUserService;
        private readonly IServiceProvider _serviceProvider;
        private readonly SyncService _syncService;
        private readonly ThemeService _themeService;
        private readonly IDialogService _dialogService;
        private bool _allowClose;
        private HwndSource? _hwndSource;

        public event PropertyChangedEventHandler? PropertyChanged;

        private string _syncStatusMessage = "Initializing...";
        public string SyncStatusMessage
        {
            get => _syncStatusMessage;
            set
            {
                _syncStatusMessage = value;
                OnPropertyChanged();
            }
        }

        protected virtual void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        public MainWindow(
            INavigationService navigationService,
            CurrentUserService currentUserService,
            IServiceProvider serviceProvider,
            SyncService syncService,
            ThemeService themeService,
            IDialogService dialogService)
        {
            InitializeComponent();
            _navigationService = navigationService;
            _currentUserService = currentUserService;
            _serviceProvider = serviceProvider;
            _syncService = syncService;
            _themeService = themeService;
            _dialogService = dialogService;

            ((NavigationService)_navigationService).SetContentFrame(MainContent);
            DataContext = this;
            Loaded += OnLoaded;
            StateChanged += (_, _) => UpdateMaximizeIcon();
            Closing += MainWindow_Closing;
            _themeService.ThemeChanged += OnThemeChanged;
            Closed += (_, _) => _themeService.ThemeChanged -= OnThemeChanged;
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            _hwndSource = PresentationSource.FromVisual(this) as HwndSource;
            _hwndSource?.AddHook(WndProc);
        }

        protected override void OnClosed(EventArgs e)
        {
            _hwndSource?.RemoveHook(WndProc);
            _hwndSource = null;
            base.OnClosed(e);
        }

        // WindowStyle=None windows maximize to the full monitor by default, covering the
        // taskbar. Ask Windows to maximize to the work area of whichever monitor hosts
        // the window instead (and keep working when the window moves between monitors).
        private static IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WmGetMinMaxInfo)
            {
                ApplyWorkAreaMaximizedBounds(hwnd, lParam);
                handled = true;
            }
            return IntPtr.Zero;
        }

        private static void ApplyWorkAreaMaximizedBounds(IntPtr hwnd, IntPtr lParam)
        {
            var mmi = Marshal.PtrToStructure<MinMaxInfo>(lParam);
            var monitor = MonitorFromWindow(hwnd, MonitorDefaultToNearest);
            if (monitor != IntPtr.Zero)
            {
                var monitorInfo = new MonitorInfo
                {
                    cbSize = Marshal.SizeOf<MonitorInfo>()
                };
                if (GetMonitorInfo(monitor, ref monitorInfo))
                {
                    var workArea = monitorInfo.rcWork;
                    var monitorArea = monitorInfo.rcMonitor;
                    mmi.ptMaxPosition.X = Math.Abs(workArea.Left - monitorArea.Left);
                    mmi.ptMaxPosition.Y = Math.Abs(workArea.Top - monitorArea.Top);
                    mmi.ptMaxSize.X = Math.Abs(workArea.Right - workArea.Left);
                    mmi.ptMaxSize.Y = Math.Abs(workArea.Bottom - workArea.Top);
                    Marshal.StructureToPtr(mmi, lParam, true);
                }
            }
        }

        private const int WmGetMinMaxInfo = 0x0024;
        private const uint MonitorDefaultToNearest = 0x00000002;

        [StructLayout(LayoutKind.Sequential)]
        private struct Point
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MinMaxInfo
        {
            public Point ptReserved;
            public Point ptMaxSize;
            public Point ptMaxPosition;
            public Point ptMinTrackSize;
            public Point ptMaxTrackSize;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Rect
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MonitorInfo
        {
            public int cbSize;
            public Rect rcMonitor;
            public Rect rcWork;
            public uint dwFlags;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo lpmi);

        private bool ConfirmLeaveCurrentPage()
        {
            return MainContent.Content is not INavigationGuard guard || guard.ConfirmLeave();
        }

        private void MainWindow_Closing(object? sender, CancelEventArgs e)
        {
            if (_allowClose)
                return;

            // The title-bar Exit button confirms before Shutdown sets _allowClose.
            // Alt+F4 and the taskbar close reach this handler directly. Ask about closing
            // first, then check the page guard, so cancelling the close never leaves the
            // current page in a "leaving" state after its draft has been saved.
            var confirmed = _dialogService.ConfirmAsync(
                this,
                "Exit Accra Road Attendance",
                "Close the application?",
                "Exit",
                "Cancel").GetAwaiter().GetResult();
            if (!confirmed)
            {
                e.Cancel = true;
                return;
            }

            if (!ConfirmLeaveCurrentPage())
                e.Cancel = true;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            if (!_currentUserService.IsLoggedIn)
            {
                var login = _serviceProvider.GetRequiredService<Login>();
                login.Show();
                Close();
                return;
            }

            SidebarUserName.Text = _currentUserService.GetUserNameOrEmail() ?? "Signed in";
            SidebarUserRole.Text = _currentUserService.IsInRole("Admin") ? "Administrator" : "User";
            SidebarUserName.ToolTip = _currentUserService.GetUserEmail();

            NavUsers.Visibility = _currentUserService.IsInRole("Admin")
                ? Visibility.Visible
                : Visibility.Collapsed;

            UpdateThemeButton();
            UpdateMaximizeIcon();

            _navigationService.NavigateTo<Dashboard>();
            SetActiveNav("Dashboard");
        }

        private void OnThemeChanged(object? sender, EventArgs e) => UpdateThemeButton();

        private void UpdateThemeButton()
        {
            var isDark = _themeService.IsDarkTheme;
            ThemeIcon.Kind = isDark ? PackIconKind.WhiteBalanceSunny : PackIconKind.WeatherNight;
            var label = isDark ? "Switch to light theme" : "Switch to dark theme";
            ThemeButton.ToolTip = label;
            AutomationProperties.SetName(ThemeButton, label);
        }

        private async void Navigate(object sender, RoutedEventArgs e)
        {
            var button = sender as Button;
            var viewName = button?.CommandParameter as string;

            switch (viewName)
            {
                case "Dashboard":
                    if (_navigationService.NavigateTo<Dashboard>())
                        SetActiveNav(viewName);
                    break;
                case "Members":
                    if (_navigationService.NavigateTo<Members>())
                        SetActiveNav(viewName);
                    break;
                case "MarkAttendance":
                    if (_navigationService.NavigateTo<MarkAttendance>())
                        SetActiveNav(viewName);
                    break;
                case "Reports":
                    if (_navigationService.NavigateTo<ReportsPage>())
                        SetActiveNav(viewName);
                    break;
                case "Users":
                    if (_currentUserService.IsInRole("Admin"))
                    {
                        if (_navigationService.NavigateTo<UsersManagement>())
                            SetActiveNav(viewName);
                    }
                    else
                    {
                        await _dialogService.ShowMessageAsync(this, "Access denied", "You do not have permission to manage user accounts.");
                    }
                    break;
            }
        }

        private void SetActiveNav(string? viewName)
        {
            foreach (var button in new[] { NavDashboard, NavAttendance, NavReports, NavMembers, NavUsers })
                button.Tag = null;

            var active = viewName switch
            {
                "Dashboard" => NavDashboard,
                "MarkAttendance" => NavAttendance,
                "Reports" => NavReports,
                "Members" => NavMembers,
                "Users" => NavUsers,
                _ => null
            };
            if (active != null)
                active.Tag = "Active";
        }

        private async void Logout(object sender, RoutedEventArgs e)
        {
            var confirmed = await _dialogService.ConfirmAsync(
                this,
                "Sign out",
                "Sign out of this account?",
                "Sign out",
                "Cancel");
            if (!confirmed)
                return;

            if (!ConfirmLeaveCurrentPage())
                return;

            _allowClose = true;
            _currentUserService.Logout();
            var login = _serviceProvider.GetRequiredService<Login>();
            login.Show();
            Close();
        }

        private async void ExitApp(object sender, RoutedEventArgs e)
        {
            var confirmed = await _dialogService.ConfirmAsync(
                this,
                "Exit Accra Road Attendance",
                "Close the application?",
                "Exit",
                "Cancel");
            if (!confirmed)
                return;

            if (!ConfirmLeaveCurrentPage())
                return;

            _allowClose = true;
            Application.Current.Shutdown();
        }

        private void MinimizeWindow(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

        private void MaximizeRestoreWindow(object sender, RoutedEventArgs e)
        {
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
            UpdateMaximizeIcon();
        }

        private void CloseWindow(object sender, RoutedEventArgs e) => ExitApp(sender, e);

        private void UpdateMaximizeIcon()
        {
            var maximized = WindowState == WindowState.Maximized;
            MaximizeIcon.Kind = maximized ? PackIconKind.WindowRestore : PackIconKind.WindowMaximize;
            var label = maximized ? "Restore window" : "Maximize window";
            MaximizeButton.ToolTip = maximized ? "Restore" : "Maximize";
            AutomationProperties.SetName(MaximizeButton, label);
        }

        private void ToggleTheme(object sender, RoutedEventArgs e)
        {
            _themeService.Toggle();
        }

        private async void TestGoogleDrive(object sender, RoutedEventArgs e)
        {
            var dialogHost = this.FindName("SyncDialogHost") as DialogHost;
            if (dialogHost == null)
                return;

            if (SyncDialogHost.DialogContent is FrameworkElement dialogContent)
                dialogContent.DataContext = this;

            IProgress<string> progress = new Progress<string>(msg => SyncStatusMessage = msg);

            if (dialogHost.DialogContent is null || dialogHost.Identifier is null)
                return;

            await DialogHost.Show(
                dialogHost.DialogContent,
                dialogHost.Identifier,
                new DialogOpenedEventHandler(async (sender, args) =>
                {
                    try
                    {
                        progress.Report("Starting synchronization…");
                        await Task.Delay(1000);
                        await Task.Run(() => _syncService.SyncDataAsync(progress));
                        await Task.Delay(1000);
                    }
                    catch (Exception)
                    {
                        progress.Report("Synchronization failed.");
                        await Task.Delay(3000);
                    }
                    finally
                    {
                        args.Session.Close();
                    }
                })
            );
        }

        private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
            {
                MaximizeRestoreWindow(sender, e);
                e.Handled = true;
            }
            else
            {
                DragMove();
            }
        }
    }
}
