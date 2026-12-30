using AccraRoadAttendance.Data;
using AccraRoadAttendance.Models;
using AccraRoadAttendance.Services;
using AccraRoadAttendance.Views.Pages.Attendance;
using AccraRoadAttendance.Views.Pages.Dashboard;
using AccraRoadAttendance.Views.Pages.Members;
using AccraRoadAttendance.Views.Pages.Reports;
using AccraRoadAttendance.Views.Pages.Users;
using DocumentFormat.OpenXml.Bibliography;
using DocumentFormat.OpenXml.Drawing;
using MaterialDesignThemes.Wpf;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using Microsoft.Win32;
using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;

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
        private bool _allowClose;
        public event PropertyChangedEventHandler? PropertyChanged;
        private readonly PaletteHelper _paletteHelper = new PaletteHelper();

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

        private bool _isDarkTheme;
        public bool IsDarkTheme
        {
            get => _isDarkTheme;
            set
            {
                _isDarkTheme = value;
                OnPropertyChanged();
            }
        }

        protected virtual void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        public MainWindow(INavigationService navigationService, CurrentUserService currentUserService, IServiceProvider serviceProvider, SyncService syncService)
        {
            InitializeComponent();
            _navigationService = navigationService;
            _currentUserService = currentUserService;
            _serviceProvider = serviceProvider;
            _syncService = syncService;
            ((NavigationService)_navigationService).SetContentFrame(MainContent);
            DataContext = this;
            Loaded += OnLoaded;
            StateChanged += (_, _) => UpdateMaximizeIcon();
            Closing += MainWindow_Closing;
            //_googleDriveService = googleDriveService;
        }

        private bool ConfirmLeaveCurrentPage()
        {
            return MainContent.Content is not INavigationGuard guard || guard.ConfirmLeave();
        }

        private void MainWindow_Closing(object? sender, CancelEventArgs e)
        {
            if (_allowClose)
                return;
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
            }
            else
            {
                _navigationService.NavigateTo<Dashboard>();
                SetActiveNav("Dashboard");
            }

            NavUsers.Visibility = _currentUserService.IsInRole("Admin")
                ? Visibility.Visible
                : Visibility.Collapsed;

            MaterialDesignThemes.Wpf.Theme theme = _paletteHelper.GetTheme();
            IsDarkTheme = theme.GetBaseTheme() == BaseTheme.Dark;
            UpdateLogoImage();
            UpdateMaximizeIcon();
        }

        private void UpdateLogoImage()
        {
            logoImage.Source = new BitmapImage(new Uri(
                IsDarkTheme
                    ? "pack://application:,,,/AccraRoadAttendance;component/AppImages/CLogocw.png"
                    : "pack://application:,,,/AccraRoadAttendance;component/AppImages/CLogoc.png"));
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
                        MessageBox.Show("You do not have permission to manage users.", "Access denied", MessageBoxButton.OK, MessageBoxImage.Information);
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

        private void Logout(object sender, RoutedEventArgs e)
        {
            if (MessageBox.Show("Sign out of this account?", "Logout", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                return;

            if (!ConfirmLeaveCurrentPage())
                return;

            _allowClose = true;
            _currentUserService.Logout();
            var login = _serviceProvider.GetRequiredService<Login>();
            login.Show();
            Close();
        }

        private void ExitApp(object sender, RoutedEventArgs e)
        {
            if (MessageBox.Show("Close Accra Road Attendance?", "Exit", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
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
            MaximizeIcon.Kind = WindowState == WindowState.Maximized
                ? PackIconKind.WindowRestore
                : PackIconKind.WindowMaximize;
            MaximizeButton.ToolTip = WindowState == WindowState.Maximized ? "Restore" : "Maximize";
        }

        private void ToggleTheme(object sender, RoutedEventArgs e)
        {
            MaterialDesignThemes.Wpf.Theme theme = _paletteHelper.GetTheme();

            if (IsDarkTheme = theme.GetBaseTheme() == BaseTheme.Dark)
            {
                IsDarkTheme = false;
                theme.SetBaseTheme(BaseTheme.Light);
            }
            else
            {
                IsDarkTheme = true;
                theme.SetBaseTheme(BaseTheme.Dark);
            }

            _paletteHelper.SetTheme(theme);
            UpdateLogoImage();
            // Logic to toggle light/dark theme
        }

        private async void TestGoogleDrive(object sender, RoutedEventArgs e)
        {


            //var dialogHost = this.FindName("SyncDialogHost") as DialogHost;
            //if (dialogHost == null) return;

            //// Store the dialog content separately
            //var dialogContent = (FrameworkElement)dialogHost.DialogContent;

            ////IProgress<string> progress = new Progress<string>(msg =>
            ////{
            ////    //var dialogContent = dialogHost.DialogContent as FrameworkElement;
            ////    var txt = dialogContent?.FindName("SyncStatusText") as TextBlock;
            ////    txt?.Dispatcher.Invoke(() => txt.Text = msg);
            ////});
            //IProgress<string> progress = new Progress<string>(msg =>
            //{
            //    var txt = dialogContent.FindName("SyncStatusText") as TextBlock;
            //    if (txt != null) txt.Text = msg; // No Dispatcher.Invoke needed
            //});

            //// Explicitly specify the DialogOpenedEventHandler type
            //await DialogHost.Show(
            //    dialogContent,
            //    dialogHost.Identifier,
            //    new DialogOpenedEventHandler(async (sender, args) =>
            //    {
            //        try
            //        {
            //            progress.Report("Starting synchronization…");
            //            await Task.Delay(1000);
            //            await Task.Run(() => _syncService.SyncData(progress));
            //            progress.Report("Synchronization complete.");
            //            await Task.Delay(500);
            //        }
            //        catch (Exception ex)
            //        {
            //            MessageBox.Show($"Sync failed: {ex.Message}", "Sync Error",
            //                            MessageBoxButton.OK, MessageBoxImage.Error);
            //        }
            //        finally
            //        {
            //            args.Session.Close();  // Close the dialog
            //        }
            //    })
            //);
            var dialogHost = this.FindName("SyncDialogHost") as DialogHost;
            if (dialogHost == null) return;

            //var dialogContent = (FrameworkElement)dialogHost.DialogContent;
            // Set DataContext for binding (if not already set)
            if (SyncDialogHost.DialogContent is FrameworkElement dialogContent)
            {
                dialogContent.DataContext = this;
            }

            IProgress<string> progress = new Progress<string>(msg =>
            {
                //var txt = dialogContent?.FindName("SyncStatusText") as TextBlock;
                //txt?.Dispatcher.Invoke(() => txt.Text = msg);
                // Update the bound property
                SyncStatusMessage = msg;
            });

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

        //}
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