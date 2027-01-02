using AccraRoadAttendance.Data;
using AccraRoadAttendance.Models;
using AccraRoadAttendance.Services;
using System;
using System.ComponentModel.DataAnnotations;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace AccraRoadAttendance.Views.Pages.Members
{
    public partial class ResolveImportIssueWindow : Window
    {
        private readonly AttendanceDbContext _context;
        private readonly IDialogService _dialogService;
        private readonly MemberImportStaging _staging;
        private readonly MemberImportRecord _record;

        public ResolveImportIssueWindow(AttendanceDbContext context, IDialogService dialogService, MemberImportStaging staging)
        {
            InitializeComponent();
            _context = context;
            _dialogService = dialogService;
            _staging = staging;
            _record = MemberImportStagingService.ToRecord(staging);

            InitializeComboBoxes();
            DataContext = _record;
            SourceText.Text = $"Source: {staging.SourceDisplay}";
            ShowErrorText(staging.ValidationErrors);
            Loaded += (_, _) => FirstNameTextBox.Focus();
        }

        private void InitializeComboBoxes()
        {
            GenderComboBox.ItemsSource = Enum.GetValues(typeof(Member.Gender))
                .Cast<Member.Gender>()
                .Select(g => new { Value = (Member.Gender?)g, DisplayName = GetEnumDisplayName(g) })
                .ToList();
            GenderComboBox.DisplayMemberPath = "DisplayName";
            GenderComboBox.SelectedValuePath = "Value";

            var maritalItems = Enum.GetValues(typeof(Member.MaritalStatus))
                .Cast<Member.MaritalStatus>()
                .Select(s => new { Value = (Member.MaritalStatus?)s, DisplayName = GetEnumDisplayName(s) })
                .ToList();
            maritalItems.Insert(0, new { Value = (Member.MaritalStatus?)null, DisplayName = "-- Not set --" });
            MaritalStatusComboBox.ItemsSource = maritalItems;
            MaritalStatusComboBox.DisplayMemberPath = "DisplayName";
            MaritalStatusComboBox.SelectedValuePath = "Value";

            var occupationItems = Enum.GetValues(typeof(Member.OccupationType))
                .Cast<Member.OccupationType>()
                .Select(o => new { Value = (Member.OccupationType?)o, DisplayName = GetEnumDisplayName(o) })
                .ToList();
            occupationItems.Insert(0, new { Value = (Member.OccupationType?)null, DisplayName = "-- Not set --" });
            OccupationTypeComboBox.ItemsSource = occupationItems;
            OccupationTypeComboBox.DisplayMemberPath = "DisplayName";
            OccupationTypeComboBox.SelectedValuePath = "Value";

            var educationItems = Enum.GetValues(typeof(Member.EducationalLevel))
                .Cast<Member.EducationalLevel>()
                .Select(e => new { Value = (Member.EducationalLevel?)e, DisplayName = GetEnumDisplayName(e) })
                .ToList();
            educationItems.Insert(0, new { Value = (Member.EducationalLevel?)null, DisplayName = "-- Not set --" });
            EducationComboBox.ItemsSource = educationItems;
            EducationComboBox.DisplayMemberPath = "DisplayName";
            EducationComboBox.SelectedValuePath = "Value";

            var zoneItems = Enum.GetValues(typeof(Member.Zone))
                .Cast<Member.Zone>()
                .Select(z => new { Value = (Member.Zone?)z, DisplayName = GetEnumDisplayName(z) })
                .ToList();
            zoneItems.Insert(0, new { Value = (Member.Zone?)null, DisplayName = "-- Not set --" });
            ZoneComboBox.ItemsSource = zoneItems;
            ZoneComboBox.DisplayMemberPath = "DisplayName";
            ZoneComboBox.SelectedValuePath = "Value";
        }

        private static string GetEnumDisplayName(Enum value)
        {
            var field = value.GetType().GetField(value.ToString());
            if (field is null) return value.ToString();
            var attribute = Attribute.GetCustomAttribute(field, typeof(DisplayAttribute)) as DisplayAttribute;
            return attribute?.Name ?? value.ToString();
        }

        private void ShowErrorText(string? errors)
        {
            ErrorText.Text = errors ?? string.Empty;
            ErrorBanner.Visibility = string.IsNullOrWhiteSpace(errors) ? Visibility.Collapsed : Visibility.Visible;
        }

        private void Title_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed)
                DragMove();
        }

        private void ComboBox_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            e.Handled = true;
            if (sender is ComboBox comboBox && comboBox.Parent is UIElement parent)
            {
                var scrollEvent = new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
                {
                    RoutedEvent = UIElement.MouseWheelEvent,
                    Source = sender
                };
                parent.RaiseEvent(scrollEvent);
            }
        }

        private async void Save_Click(object sender, RoutedEventArgs e)
        {
            SaveButton.IsEnabled = false;
            try
            {
                var errors = await MemberImportStagingService.SaveResolutionAsync(_context, _staging, _record);
                if (errors.Count > 0)
                {
                    ShowErrorText(string.Join(Environment.NewLine, errors.Distinct()));
                    FormScroll.ScrollToVerticalOffset(0);
                    SaveButton.IsEnabled = true;
                    return;
                }

                var name = $"{_record.FirstName} {_record.LastName}".Trim();
                await _dialogService.ShowSuccessAsync(this, "Member added", $"{name} was added to Members.");
                DialogResult = true;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Resolve import issue failed: {ex}");
                SaveButton.IsEnabled = true;
                await _dialogService.ShowErrorAsync(this, "Could not save", "The import issue could not be saved. Try again.");
            }
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }
    }
}
