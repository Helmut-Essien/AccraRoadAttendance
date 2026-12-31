using AccraRoadAttendance.Data;
using AccraRoadAttendance.Services;
using Microsoft.EntityFrameworkCore;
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

        public int ImportedCount { get; private set; }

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
                    PreviewGrid.ItemsSource = null;
                    ImportButton.IsEnabled = false;
                    ShowFileSummary(dialog.FileName, ready: null, errors: null);
                    SummaryText.Text = _result.FileError;
                    SetPreviewVisible(false);
                    await _dialogService.ShowErrorAsync(this, "Import file", _result.FileError);
                    return;
                }

                PreviewGrid.ItemsSource = _result.Rows;
                ImportButton.IsEnabled = _result.ReadyCount > 0;
                ShowFileSummary(dialog.FileName, _result.ReadyCount, _result.ErrorCount);
                SummaryText.Text = "Only ready rows will be saved.";
                SetPreviewVisible(true);
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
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
            var members = _result?.Rows.Where(r => r.IsValid && r.Member != null).Select(r => r.Member!).ToList() ?? [];
            if (members.Count == 0)
            {
                await _dialogService.ShowErrorAsync(this, "Import members", "There are no valid members to import.");
                return;
            }

            ImportButton.IsEnabled = false;
            try
            {
                var phones = members.Select(m => m.PhoneNumber).Where(p => p != null).ToList();
                var emails = members.Select(m => m.Email).Where(email => email != null).ToList();
                bool phoneTaken = await _context.Members.AnyAsync(m => m.PhoneNumber != null && phones.Contains(m.PhoneNumber));
                bool emailTaken = emails.Count > 0 && await _context.Members.AnyAsync(m => m.Email != null && emails.Contains(m.Email));
                if (phoneTaken || emailTaken)
                {
                    ImportButton.IsEnabled = true;
                    await _dialogService.ShowErrorAsync(
                        this,
                        "Import members",
                        "A phone number or email in this file is already saved. Choose the file again to refresh the preview.");
                    return;
                }

                _context.Members.AddRange(members);
                await _context.SaveChangesAsync();
                ImportedCount = members.Count;
                await _dialogService.ShowSuccessAsync(this, "Members imported", $"{ImportedCount} members imported.");
                DialogResult = true;
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
                foreach (var member in members)
                    _context.Entry(member).State = EntityState.Detached;

                ImportButton.IsEnabled = true;
                await _dialogService.ShowErrorAsync(this, "Could not import", "The members could not be imported.");
            }
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }

        private void ShowFileSummary(string fullPath, int? ready, int? errors)
        {
            FileSummary.Visibility = Visibility.Visible;
            FileNameText.Text = Path.GetFileName(fullPath);
            FileNameText.ToolTip = fullPath;
            FileNameText.Visibility = Visibility.Visible;

            if (ready is null || errors is null)
            {
                ReadyChip.Visibility = Visibility.Collapsed;
                ErrorChip.Visibility = Visibility.Collapsed;
                return;
            }

            ReadyChip.Content = $"{ready} ready";
            ErrorChip.Content = $"{errors} with errors";
            ReadyChip.Visibility = Visibility.Visible;
            ErrorChip.Visibility = Visibility.Visible;
        }

        private void ClearFileSummary()
        {
            FileSummary.Visibility = Visibility.Collapsed;
            FileNameText.Text = string.Empty;
            FileNameText.ToolTip = null;
            FileNameText.Visibility = Visibility.Collapsed;
            ReadyChip.Visibility = Visibility.Collapsed;
            ErrorChip.Visibility = Visibility.Collapsed;
        }

        private void SetPreviewVisible(bool visible)
        {
            PreviewGrid.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            PreviewEmptyState.Visibility = visible ? Visibility.Collapsed : Visibility.Visible;
        }
    }
}
