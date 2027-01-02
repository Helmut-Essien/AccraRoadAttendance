using AccraRoadAttendance.Services;
using DocumentFormat.OpenXml.Wordprocessing;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.NetworkInformation;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace AccraRoadAttendance.Views
{
    /// <summary>
    /// Interaction logic for SplashScreen.xaml
    /// </summary>
    public partial class SplashScreen : Window
    {
        private readonly SyncService _syncService;
        private readonly IServiceProvider _serviceProvider;
        private CancellationTokenSource? _syncCts;

        public SplashScreen(SyncService syncService, IServiceProvider serviceProvider)
        {
            InitializeComponent();
            _syncService = syncService;
            _serviceProvider = serviceProvider;
            Loaded += OnLoaded;
        }

        private async void OnLoaded(object sender, RoutedEventArgs e)
        {
            // Trigger fade-in animation
            var fadeIn = (Storyboard)this.Resources["FadeInStoryboard"];
            fadeIn.Begin(this);

            // Small delay to ensure the animation starts smoothly
            await Task.Delay(50);

            _syncCts = new CancellationTokenSource();
            var token = _syncCts.Token;

            // Create a progress reporter to update the UI
            var progress = new Progress<string>(message =>
            {
                if (!token.IsCancellationRequested)
                    StatusText.Text = message;
            });

            try
            {
                // Initial status
                StatusText.Text = "Checking internet connection...";
                await Task.Delay(1000, token); // Short delay to let the user read the message

                if (await Task.Run(IsInternetAvailable, token))
                {
                    StatusText.Text = "Internet connected. Synchronizing data...";
                    await Task.Delay(1000, token);
                    try
                    {
                        // Run sync on a background thread with progress reporting
                        await Task.Run(() => _syncService.SyncDataAsync(progress, token), token);
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (Exception)
                    {
                        if (!token.IsCancellationRequested)
                            StatusText.Text = "Sync failed. Continuing with local data. You can try Sync later.";
                    }
                }
                else
                {
                    StatusText.Text = "No internet connection. Skipping sync.";
                    await Task.Delay(1000, token);
                    StatusText.Text = "Offline mode. Data may not be up to date.";
                }
                // Wait to show the final message, then transition
                await Task.Delay(1000, token);
            }
            catch (OperationCanceledException)
            {
                StatusText.Text = "Sync skipped. Continuing with local data.";
                SkipSyncButton.IsEnabled = false;
                await Task.Delay(300);
            }
            finally
            {
                _syncCts?.Dispose();
                _syncCts = null;
                SkipSyncButton.IsEnabled = false;
            }

            await ShowLoginAndCloseAsync();
        }

        private void SkipSync_Click(object sender, RoutedEventArgs e)
        {
            if (_syncCts == null || _syncCts.IsCancellationRequested)
                return;

            SkipSyncButton.IsEnabled = false;
            StatusText.Text = "Skipping sync...";
            _syncCts.Cancel();
        }

        
        public async Task FadeOutAsync()
        {
            var tcs = new TaskCompletionSource<object?>();
            Dispatcher.Invoke(() =>
            {
                var fadeOut = (Storyboard)this.Resources["FadeOutStoryboard"];
                fadeOut.Completed += (s, e) => tcs.SetResult(null);
                fadeOut.Begin(this);
            });
            await tcs.Task;
        }

        private async Task ShowLoginAndCloseAsync()
        {
            // Create login window first
            var login = _serviceProvider.GetRequiredService<Login>();

            // Fade out splash (without closing yet)
            await FadeOutAsync();

            // Show login BEFORE closing splash
            login.Show();
            login.Activate();
            Application.Current.MainWindow = login;

            // Now close splash
            this.Close();
        }
        private bool IsInternetAvailable()
        {
            try
            {
                using (var ping = new Ping())
                {
                    var reply = ping.Send("www.google.com", 1000);
                    return reply.Status == IPStatus.Success;
                }
            }
            catch
            {
                return false;
            }
        }

        
    }
}
