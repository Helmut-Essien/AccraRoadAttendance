using AccraRoadAttendance.Data;
using AccraRoadAttendance.Services;
using Microsoft.Win32;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;

namespace AccraRoadAttendance.Views.Pages.Members
{
    public partial class ImportMembersWindow : Window
    {
        private readonly AttendanceDbContext _context;
        private readonly IDialogService _dialogService;
        private MemberImportResult? _result;
        private string? _filePath;

        public int ImportedCount { get; private set; }
        public int StagedCount { get; private set; }
        public int UpdatedIssueCount { get; private set; }
        public int ResolvedIssueCount { get; private set; }
        public int SkippedExistingCount { get; private set; }

        public ImportMembersWindow(AttendanceDbContext context, IDialogService dialogService)
        {
            InitializeComponent();
            _context = context;
            _dialogService = dialogService;
        }

        private void Title_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed)
                DragMove();
        }

        private async void DownloadTemplate_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new SaveFileDialog
            {
                Filter = "Excel files (*.xlsx)|*.xlsx",
                FileName = "MemberImportTemplate.xlsx"
            };

            if (dialog.ShowDialog(this) != true)
                return;

            try
            {
                MemberImportService.SaveTemplate(dialog.FileName);
                await _dialogService.ShowSuccessAsync(this, "Template saved", dialog.FileName);
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
                await _dialogService.ShowErrorAsync(this, "Template not saved", "The template could not be saved.");
            }
        }

        private async void ChooseFile_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog
            {
                Filter = "Excel files (*.xlsx)|*.xlsx",
                Title = "Select member import file"
            };

            if (dialog.ShowDialog(this) != true)
                return;

            try
            {
                _result = await MemberImportService.ReadAsync(dialog.FileName, _context);
                if (!string.IsNullOrWhiteSpace(_result.FileError))
                {
                    _filePath = null;
                    PreviewGrid.ItemsSource = null;
                    ImportButton.IsEnabled = false;
                    ShowFileSummary(dialog.FileName, ready: null, errors: null, existing: null);
                    SummaryText.Text = _result.FileError;
                    SetPreviewVisible(false);
                    await _dialogService.ShowErrorAsync(this, "Import file", _result.FileError);
                    return;
                }

                _filePath = dialog.FileName;
                PreviewGrid.ItemsSource = _result.Rows;
                ImportButton.IsEnabled = _result.ReadyCount > 0 || _result.ErrorCount > 0;
                ImportButton.Content = BuildImportButtonLabel(_result);
                ShowFileSummary(dialog.FileName, _result.ReadyCount, _result.ErrorCount, _result.ExistingCount);
                SummaryText.Text = (_result.ReadyCount, _result.ErrorCount, _result.ExistingCount) switch
                {
                    (0, 0, > 0) => "All rows in this file are already saved as members. Nothing to import.",
                    (_, _, > 0) => "Ready rows are added to Members. Rows with issues are saved to Import issues. Rows already saved as members are skipped.",
                    _ => "Ready rows are added to Members. Rows with issues are saved to Import issues so you can fix and add them later."
                };
                SetPreviewVisible(true);
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
                _filePath = null;
                _result = null;
                PreviewGrid.ItemsSource = null;
                ImportButton.IsEnabled = false;
                ClearFileSummary();
                SummaryText.Text = "The Excel file could not be read.";
                SetPreviewVisible(false);
                await _dialogService.ShowErrorAsync(this, "Could not read file", "The Excel file could not be read.");
            }
        }

        private async void Import_Click(object sender, RoutedEventArgs e)
        {
            if (_result == null || string.IsNullOrWhiteSpace(_filePath) || _result.Rows.Count == 0)
            {
                await _dialogService.ShowErrorAsync(this, "Import members", "Choose an Excel file with member rows first.");
                return;
            }

            ImportButton.IsEnabled = false;
            try
            {
                var saveResult = await MemberImportStagingService.SaveImportAsync(_context, _result, _filePath);
                if (!saveResult.Succeeded)
                {
                    ImportButton.IsEnabled = true;
                    await _dialogService.ShowErrorAsync(this, "Import members", saveResult.Error!);
                    return;
                }

                ImportedCount = saveResult.ImportedCount;
                StagedCount = saveResult.StagedCount;
                UpdatedIssueCount = saveResult.UpdatedIssueCount;
                ResolvedIssueCount = saveResult.ResolvedIssueCount;
                SkippedExistingCount = saveResult.SkippedExistingCount;
                var parts = new List<string>();
                if (ImportedCount > 0)
                    parts.Add($"{ImportedCount:N0} member(s) imported.");
                if (StagedCount > 0)
                    parts.Add($"{StagedCount:N0} new issue(s) saved to Import issues.");
                if (UpdatedIssueCount > 0)
                    parts.Add($"{UpdatedIssueCount:N0} existing import issue(s) updated.");
                if (ResolvedIssueCount > 0)
                    parts.Add($"{ResolvedIssueCount:N0} existing import issue(s) resolved.");
                if (SkippedExistingCount > 0)
                    parts.Add($"{SkippedExistingCount:N0} row(s) already saved as members skipped.");
                var message = parts.Count > 0 ? string.Join(" ", parts) : "Nothing new to import.";
                await _dialogService.ShowSuccessAsync(this, "Members imported", message);
                DialogResult = true;
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
                ImportButton.IsEnabled = true;
                await _dialogService.ShowErrorAsync(this, "Could not import", "The import could not be saved. Choose the file again and try again.");
            }
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }

        private static string BuildImportButtonLabel(MemberImportResult result)
        {
            return (result.ReadyCount, result.ErrorCount) switch
            {
                (0, 0) => "Nothing new to import",
                (> 0, > 0) => $"Import {result.ReadyCount} and save {result.ErrorCount} issues",
                (> 0, 0) => $"Import {result.ReadyCount} members",
                _ => $"Save {result.ErrorCount} to import issues"
            };
        }

        private void ShowFileSummary(string fullPath, int? ready, int? errors, int? existing)
        {
            FileSummary.Visibility = Visibility.Visible;
            FileNameText.Text = Path.GetFileName(fullPath);
            FileNameText.ToolTip = fullPath;
            FileNameText.Visibility = Visibility.Visible;

            if (ready is null || errors is null || existing is null)
            {
                ReadyChip.Visibility = Visibility.Collapsed;
                ErrorChip.Visibility = Visibility.Collapsed;
                ExistingChip.Visibility = Visibility.Collapsed;
                return;
            }

            ReadyChip.Content = $"{ready} ready";
            ErrorChip.Content = $"{errors} with errors";
            ExistingChip.Content = $"{existing} already saved";
            ReadyChip.Visibility = Visibility.Visible;
            ErrorChip.Visibility = Visibility.Visible;
            ExistingChip.Visibility = existing > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void ClearFileSummary()
        {
            FileSummary.Visibility = Visibility.Collapsed;
            FileNameText.Text = string.Empty;
            FileNameText.ToolTip = null;
            FileNameText.Visibility = Visibility.Collapsed;
            ReadyChip.Visibility = Visibility.Collapsed;
            ErrorChip.Visibility = Visibility.Collapsed;
            ExistingChip.Visibility = Visibility.Collapsed;
        }

        private void SetPreviewVisible(bool visible)
        {
            PreviewGrid.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            PreviewEmptyState.Visibility = visible ? Visibility.Collapsed : Visibility.Visible;
        }
    }
}
