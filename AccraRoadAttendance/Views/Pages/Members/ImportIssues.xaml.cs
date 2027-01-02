using AccraRoadAttendance.Data;
using AccraRoadAttendance.Models;
using AccraRoadAttendance.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace AccraRoadAttendance.Views.Pages.Members
{
    public partial class ImportIssues : UserControl
    {
        private readonly AttendanceDbContext _context;
        private readonly INavigationService _navigationService;
        private readonly IDialogService _dialogService;
        private List<MemberImportStaging> _items = [];
        private bool _loadFailed;

        public ImportIssues(AttendanceDbContext context, INavigationService navigationService, IDialogService dialogService)
        {
            InitializeComponent();
            _context = context;
            _navigationService = navigationService;
            _dialogService = dialogService;
            Loaded += ImportIssues_Loaded;
        }

        private Window? OwnerWindow => Window.GetWindow(this);

        private async void ImportIssues_Loaded(object sender, RoutedEventArgs e)
        {
            await LoadIssuesAsync();
        }

        private async Task LoadIssuesAsync()
        {
            try
            {
                _loadFailed = false;
                _items = await MemberImportStagingService.LoadPendingAsync(_context);
            }
            catch (Exception ex)
            {
                _loadFailed = true;
                _items = [];
                Debug.WriteLine($"Import issues load failed: {ex}");
            }

            IssuesGrid.ItemsSource = _items;
            UpdateChrome();
        }

        private void UpdateChrome()
        {
            LoadErrorBanner.Visibility = _loadFailed ? Visibility.Visible : Visibility.Collapsed;
            IssuesGrid.Visibility = _items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            IssuesEmptyState.Visibility = _items.Count > 0 || _loadFailed ? Visibility.Collapsed : Visibility.Visible;
            IssuesFooter.Visibility = _items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            var hasIssues = _items.Count > 0 && !_loadFailed;
            DownloadTemplateButton.Visibility = hasIssues ? Visibility.Visible : Visibility.Collapsed;
            DownloadTemplateButton.IsEnabled = hasIssues;
            ClearAllButton.Visibility = hasIssues ? Visibility.Visible : Visibility.Collapsed;
            ClearAllButton.IsEnabled = hasIssues;

            IssuesSubtitleText.Text = _loadFailed
                ? "The import issues could not be loaded."
                : _items.Count switch
                {
                    0 => "No import issues",
                    1 => "1 row needs attention before it can be added to Members.",
                    _ => $"{_items.Count:N0} rows need attention before they can be added to Members."
                };
            IssuesRangeText.Text = _items.Count == 1 ? "Showing 1 issue" : $"Showing {_items.Count:N0} issues";
        }

        private void Back_Click(object sender, RoutedEventArgs e)
        {
            _navigationService.NavigateTo<Members>();
        }

        private async void RetryLoad_Click(object sender, RoutedEventArgs e)
        {
            await LoadIssuesAsync();
        }

        private async void ResolveIssue_Click(object sender, RoutedEventArgs e)
        {
            var staging = (sender as FrameworkElement)?.Tag as MemberImportStaging;
            if (staging == null)
                return;

            var window = new ResolveImportIssueWindow(_context, _dialogService, staging)
            {
                Owner = OwnerWindow
            };
            window.ShowDialog();
            await LoadIssuesAsync();
        }

        private async void DownloadTemplate_Click(object sender, RoutedEventArgs e)
        {
            if (_items.Count == 0)
                return;

            var dialog = new SaveFileDialog
            {
                Filter = "Excel files (*.xlsx)|*.xlsx",
                FileName = "MemberImportIssues.xlsx",
                Title = "Save import issues template"
            };
            if (dialog.ShowDialog(OwnerWindow) != true)
                return;

            try
            {
                MemberImportService.SaveIssuesTemplate(dialog.FileName, _items);
                await _dialogService.ShowSuccessAsync(
                    OwnerWindow,
                    "Template saved",
                    $"{dialog.FileName} — fix the highlighted cells, then upload it from Import members.");
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Download import issues template failed: {ex}");
                await _dialogService.ShowErrorAsync(
                    OwnerWindow,
                    "Template not saved",
                    "The import issues template could not be saved.");
            }
        }

        private async void ClearAllIssues_Click(object sender, RoutedEventArgs e)
        {
            if (_items.Count == 0)
                return;

            var count = _items.Count;
            var confirmed = await _dialogService.ConfirmAsync(
                OwnerWindow,
                "Clear all import issues",
                $"Discard all {count:N0} pending import issue{(count == 1 ? "" : "s")}? They will be removed from Import issues and will not be added to Members. You can then re-import the corrected Excel file.",
                confirmText: "Clear all",
                cancelText: "Cancel",
                destructive: true);
            if (!confirmed)
                return;

            ClearAllButton.IsEnabled = false;
            try
            {
                await MemberImportStagingService.DiscardAllAsync(_context);
                await LoadIssuesAsync();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Clear import issues failed: {ex}");
                await LoadIssuesAsync();
                await _dialogService.ShowErrorAsync(OwnerWindow, "Could not clear", "The import issues could not be cleared.");
            }
        }

        private async void DiscardIssue_Click(object sender, RoutedEventArgs e)
        {
            var staging = (sender as FrameworkElement)?.Tag as MemberImportStaging;
            if (staging == null)
                return;

            var name = string.IsNullOrWhiteSpace(staging.MemberName) ? $"row {staging.SourceRowNumber}" : staging.MemberName;
            var confirmed = await _dialogService.ConfirmAsync(
                OwnerWindow,
                "Discard import issue",
                $"Discard the import row for {name}? It will be removed from Import issues and will not be added to Members.",
                confirmText: "Discard",
                cancelText: "Cancel",
                destructive: true);
            if (!confirmed)
                return;

            try
            {
                await MemberImportStagingService.DiscardAsync(_context, staging);
                await LoadIssuesAsync();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Discard import issue failed: {ex}");
                await LoadIssuesAsync();
                await _dialogService.ShowErrorAsync(OwnerWindow, "Could not discard", "The import issue could not be discarded.");
            }
        }
    }
}
