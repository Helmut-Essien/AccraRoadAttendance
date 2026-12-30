using AccraRoadAttendance.Data;
using AccraRoadAttendance.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Win32;
using System.IO;
using System.Windows;

namespace AccraRoadAttendance.Views.Pages.Members
{
    public partial class ImportMembersWindow : Window
    {
        private readonly AttendanceDbContext _context;
        private MemberImportResult? _result;

        public int ImportedCount { get; private set; }

        public ImportMembersWindow(AttendanceDbContext context)
        {
            InitializeComponent();
            _context = context;
        }

        private void DownloadTemplate_Click(object sender, RoutedEventArgs e)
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
                MessageBox.Show(this, $"Template saved to {dialog.FileName}", "Template saved", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"Could not save the template: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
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
                    SummaryText.Text = _result.FileError;
                    MessageBox.Show(this, _result.FileError, "Import file", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                PreviewGrid.ItemsSource = _result.Rows;
                ImportButton.IsEnabled = _result.ReadyCount > 0;
                SummaryText.Text = $"{Path.GetFileName(dialog.FileName)}: {_result.ReadyCount} ready to import, {_result.ErrorCount} with errors. Only ready rows will be saved.";
            }
            catch (Exception ex)
            {
                PreviewGrid.ItemsSource = null;
                ImportButton.IsEnabled = false;
                SummaryText.Text = "The Excel file could not be read.";
                MessageBox.Show(this, $"Could not read the Excel file: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async void Import_Click(object sender, RoutedEventArgs e)
        {
            var members = _result?.Rows.Where(r => r.IsValid && r.Member != null).Select(r => r.Member!).ToList() ?? [];
            if (members.Count == 0)
            {
                MessageBox.Show(this, "There are no valid members to import.", "Import members", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            ImportButton.IsEnabled = false;
            try
            {
                var phones = members.Select(m => m.PhoneNumber).Where(p => p != null).ToList();
                var emails = members.Select(m => m.Email).Where(e => e != null).ToList();
                bool phoneTaken = await _context.Members.AnyAsync(m => m.PhoneNumber != null && phones.Contains(m.PhoneNumber));
                bool emailTaken = emails.Count > 0 && await _context.Members.AnyAsync(m => m.Email != null && emails.Contains(m.Email));
                if (phoneTaken || emailTaken)
                {
                    ImportButton.IsEnabled = true;
                    MessageBox.Show(this, "A phone number or email in this file is already saved. Choose the file again to refresh the preview.", "Import members", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                _context.Members.AddRange(members);
                await _context.SaveChangesAsync();
                ImportedCount = members.Count;
                DialogResult = true;
            }
            catch (Exception ex)
            {
                foreach (var member in members)
                    _context.Entry(member).State = Microsoft.EntityFrameworkCore.EntityState.Detached;

                ImportButton.IsEnabled = true;
                MessageBox.Show(this, $"Could not import members: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }
    }
}
