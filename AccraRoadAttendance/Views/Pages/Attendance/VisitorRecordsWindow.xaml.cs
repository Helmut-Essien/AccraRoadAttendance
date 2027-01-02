using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AccraRoadAttendance.Models;
using AccraRoadAttendance.Services;
using AccraRoadAttendance.Views.Dialogs;

namespace AccraRoadAttendance.Views.Pages.Attendance
{
    public partial class VisitorRecordsWindow : Window
    {
        private readonly AttendanceService _attendanceService;
        private readonly IDialogService _dialogService;
        private readonly DateTime _serviceDate;
        private readonly ServiceType _serviceType;
        private bool _isBusy;

        public VisitorRecordsWindow(
            AttendanceService attendanceService,
            IDialogService dialogService,
            DateTime serviceDate,
            ServiceType serviceType,
            bool hasVisitorRecords)
        {
            InitializeComponent();

            _attendanceService = attendanceService;
            _dialogService = dialogService;
            _serviceDate = serviceDate.Date;
            _serviceType = serviceType;
            HasVisitorRecords = hasVisitorRecords;

            ServiceText.Text = $"{serviceType.GetDisplayName()} · {serviceDate:dd MMM yyyy}";

            Loaded += VisitorRecordsWindow_Loaded;
        }

        public int ActiveVisitorCount { get; private set; }

        public bool HasVisitorRecords { get; private set; }

        /// <summary>True only after a successful load. A failed load must not report a zero count.</summary>
        public bool VisitorsLoaded { get; private set; }

        private async void VisitorRecordsWindow_Loaded(object sender, RoutedEventArgs e)
        {
            await RunBusyAsync(
                LoadVisitorsCoreAsync,
                "Could not load visitors",
                "The visitor list could not be loaded. Close this window and try again.");
        }

        private async Task LoadVisitorsCoreAsync()
        {
            var visitors = await _attendanceService.GetVisitorsAsync(_serviceDate, _serviceType);
            VisitorsLoaded = true;
            if (visitors.Count > 0)
                HasVisitorRecords = true;

            ActiveVisitorCount = visitors.Count;
            var rows = visitors.Select(v => new VisitorRow(v)).ToList();
            VisitorsDataGrid.ItemsSource = rows;
            VisitorsDataGrid.SelectedItem = null;

            CountText.Text = visitors.Count == 1 ? "1 visitor" : $"{visitors.Count} visitors";
            EmptyText.Visibility = visitors.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            UpdateSelectionButtons();
        }

        private void SetBusy(bool isBusy)
        {
            _isBusy = isBusy;
            AddVisitorButton.IsEnabled = !isBusy;
            CloseButton.IsEnabled = !isBusy;
            VisitorsDataGrid.IsEnabled = !isBusy;
            UpdateSelectionButtons();
        }

        private void UpdateSelectionButtons()
        {
            var hasSelection = !_isBusy && VisitorsDataGrid.SelectedItem is VisitorRow;
            EditVisitorButton.IsEnabled = hasSelection;
            RemoveVisitorButton.IsEnabled = hasSelection;
        }

        private async Task RunBusyAsync(Func<Task> action, string errorTitle, string errorMessage)
        {
            if (_isBusy)
                return;

            SetBusy(true);
            try
            {
                await action();
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
                await _dialogService.ShowErrorAsync(this, errorTitle, errorMessage);
            }
            finally
            {
                SetBusy(false);
            }
        }

        private async void AddVisitor_Click(object sender, RoutedEventArgs e)
        {
            if (_isBusy)
                return;

            var form = new VisitorFormWindow(_serviceDate, _serviceType)
            {
                Owner = this
            };
            if (form.ShowDialog() != true || form.Request == null)
                return;

            var request = form.Request;
            await RunBusyAsync(
                async () =>
                {
                    await _attendanceService.SaveVisitorAsync(request);
                    await LoadVisitorsCoreAsync();
                },
                "Could not save visitor",
                "The visitor details could not be saved. Try again.");
        }

        private async void EditVisitor_Click(object sender, RoutedEventArgs e)
        {
            await EditSelectedVisitorAsync();
        }

        private async Task EditSelectedVisitorAsync()
        {
            if (_isBusy || VisitorsDataGrid.SelectedItem is not VisitorRow row)
                return;

            var form = new VisitorFormWindow(_serviceDate, _serviceType, row.Visitor)
            {
                Owner = this
            };
            if (form.ShowDialog() != true || form.Request == null)
                return;

            var request = form.Request;
            await RunBusyAsync(
                async () =>
                {
                    await _attendanceService.SaveVisitorAsync(request);
                    await LoadVisitorsCoreAsync();
                },
                "Could not save visitor",
                "The visitor details could not be saved. Try again.");
        }

        private async void RemoveVisitor_Click(object sender, RoutedEventArgs e)
        {
            if (_isBusy || VisitorsDataGrid.SelectedItem is not VisitorRow row)
                return;

            var confirmed = await _dialogService.ConfirmAsync(
                this,
                "Remove visitor",
                $"Remove {row.Visitor.FullName} from this service? The record will also be removed online on the next sync.",
                confirmText: "Remove",
                cancelText: "Cancel",
                destructive: true);
            if (!confirmed)
                return;

            var visitorId = row.Visitor.Id;
            await RunBusyAsync(
                async () =>
                {
                    await _attendanceService.DeleteVisitorAsync(visitorId);
                    await LoadVisitorsCoreAsync();
                },
                "Could not remove visitor",
                "The visitor record could not be removed. Try again.");
        }

        private async void VisitorsDataGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left)
                return;
            await EditSelectedVisitorAsync();
        }

        private void VisitorsDataGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            UpdateSelectionButtons();
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            if (!_isBusy)
                Close();
        }

        private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed)
                DragMove();
        }

        private void Window_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape && !_isBusy)
                Close();
        }

        private sealed record VisitorRow(Visitor Visitor)
        {
            public string Name => Visitor.FullName;

            public string ContactDisplay =>
                string.IsNullOrWhiteSpace(Visitor.Contact) ? "—" : Visitor.Contact;

            public string PurposeDisplay => Visitor.Purpose.GetDisplayName();

            public string ChurchDisplay
            {
                get
                {
                    if (Visitor.IsChurchMember)
                    {
                        return string.IsNullOrWhiteSpace(Visitor.CongregationName)
                            ? "Church of Christ"
                            : $"Church of Christ — {Visitor.CongregationName}";
                    }

                    if (Visitor.AttendsOtherChurch == true)
                    {
                        return string.IsNullOrWhiteSpace(Visitor.OtherChurchName)
                            ? "Attends another church"
                            : $"Attends another church — {Visitor.OtherChurchName}";
                    }

                    return "Not a member · no other church";
                }
            }

            public string AddressDisplay =>
                string.IsNullOrWhiteSpace(Visitor.ResidentialAddress) ? "—" : Visitor.ResidentialAddress;
        }
    }
}
