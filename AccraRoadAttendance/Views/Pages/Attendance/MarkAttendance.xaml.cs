using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using AccraRoadAttendance.Data;
using AccraRoadAttendance.Models;
using AccraRoadAttendance.Services;
using static AccraRoadAttendance.Models.Member;

namespace AccraRoadAttendance.Views.Pages.Attendance
{
    public sealed record ZoneFilterOption(string Value, string Display);

    public partial class MarkAttendance : UserControl, INotifyPropertyChanged, INavigationGuard
    {
        private readonly AttendanceService _attendanceService;
        private List<Models.Attendance> attendanceRecords = [];
        private int pageSize = 7;
        private string _searchQuery = string.Empty;
        private string _zoneFilter = "ALL";
        private bool _isLoadingAttendance;
        private bool _isPageLoaded;
        private bool _hasUnsavedChanges;
        private bool _isSaving;
        private DateTime? _loadedDate;
        private ServiceType? _loadedServiceType;
        private int _savedVisitors;
        private int _savedChildren;
        private decimal _savedOffering;

        public MarkAttendance(AttendanceService attendanceService)
        {
            InitializeComponent();
            _attendanceService = attendanceService;
            DataContext = this;

            ServiceDatePicker.DisplayDateEnd = DateTime.Today;
            _isLoadingAttendance = true;
            ServiceDatePicker.SelectedDate = DateTime.Today;

            // Initialize ServiceType ComboBox
            var serviceTypeItems = Enum.GetValues(typeof(ServiceType))
                .Cast<ServiceType>()
                .Select(st => new
                {
                    Value = st,
                    DisplayName = GetEnumDisplayName(st)
                }).ToList();

            ServiceTypeComboBox.ItemsSource = serviceTypeItems;
            ServiceTypeComboBox.DisplayMemberPath = "DisplayName";
            ServiceTypeComboBox.SelectedValuePath = "Value";

            var zoneOptions = new List<ZoneFilterOption>
            {
                new("ALL", "All zones"),
                new("NONE", "No zone")
            };
            zoneOptions.AddRange(Enum.GetValues(typeof(Zone))
                .Cast<Zone>()
                .Select(z => new ZoneFilterOption(z.ToString(), GetEnumDisplayName(z))));
            ZoneFilterComboBox.ItemsSource = zoneOptions;
            ZoneFilterComboBox.DisplayMemberPath = "Display";
            ZoneFilterComboBox.SelectedValuePath = "Value";
            ZoneFilterComboBox.SelectedValue = "ALL";
            _isLoadingAttendance = false;

            // Subscribe to DataGrid events
            AttendanceDataGrid.Loaded += DataGrid_Loaded;
            AttendanceDataGrid.SizeChanged += DataGrid_SizeChanged;

            // Subscribe to UserControl events
            this.Loaded += MarkAttendance_Loaded;
            this.PreviewKeyDown += MarkAttendance_PreviewKeyDown;
            UpdateActionAvailability();
        }

        private static string GetEnumDisplayName(Enum value)
        {
            var field = value.GetType().GetField(value.ToString());
            if (field is null) return value.ToString();
            var attribute = Attribute.GetCustomAttribute(field, typeof(System.ComponentModel.DataAnnotations.DisplayAttribute)) as System.ComponentModel.DataAnnotations.DisplayAttribute;
            return attribute?.Name ?? value.ToString();
        }

        private static ServiceType? SuggestServiceType(DateTime date) => date.DayOfWeek switch
        {
            DayOfWeek.Sunday => ServiceType.SundayService,
            DayOfWeek.Wednesday => ServiceType.WednesdayPrayer,
            DayOfWeek.Thursday => ServiceType.ThursdayBibleStudy,
            _ => null
        };

        private static bool ConfirmServiceTypeMatchesWeekday(DateTime date, ServiceType serviceType)
        {
            DayOfWeek? expected = serviceType switch
            {
                ServiceType.SundayService => DayOfWeek.Sunday,
                ServiceType.WednesdayPrayer => DayOfWeek.Wednesday,
                ServiceType.ThursdayBibleStudy => DayOfWeek.Thursday,
                _ => null
            };

            if (expected == null || date.DayOfWeek == expected.Value)
                return true;

            var result = MessageBox.Show(
                $"{date:dd MMM yyyy} is a {date.DayOfWeek}. Save anyway as {GetEnumDisplayName(serviceType)}?",
                "Check service date",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);
            return result == MessageBoxResult.Yes;
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        protected virtual void OnPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        private bool _isPaginationVisible;
        public bool IsPaginationVisible
        {
            get => _isPaginationVisible;
            set
            {
                _isPaginationVisible = value;
                OnPropertyChanged(nameof(IsPaginationVisible));
            }
        }

        private List<int> _pageNumbers = [];
        public List<int> PageNumbers
        {
            get => _pageNumbers;
            set
            {
                _pageNumbers = value;
                OnPropertyChanged(nameof(PageNumbers));
            }
        }

        private int _lastPageNumber;
        public int LastPageNumber
        {
            get => _lastPageNumber;
            set
            {
                _lastPageNumber = value;
                OnPropertyChanged(nameof(LastPageNumber));
            }
        }

        private int _currentPage = 1;
        public int CurrentPage
        {
            get => _currentPage;
            set
            {
                _currentPage = value;
                OnPropertyChanged(nameof(CurrentPage));
            }
        }

        // Helper method to find the ScrollViewer in the DataGrid
        private ScrollViewer? GetScrollViewer(DependencyObject depObj)
        {
            if (depObj is ScrollViewer scrollViewer)
                return scrollViewer;

            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(depObj); i++)
            {
                var child = VisualTreeHelper.GetChild(depObj, i);
                var result = GetScrollViewer(child);
                if (result != null)
                    return result;
            }
            return null;
        }

        private void CalculatePageSize()
        {
            var scrollViewer = GetScrollViewer(AttendanceDataGrid);
            if (scrollViewer != null)
            {
                double viewportHeight = scrollViewer.ActualHeight;
                double rowHeight = 0;

                if (AttendanceDataGrid.Items.Count > 0)
                {
                    var firstItem = AttendanceDataGrid.Items[0];
                    var row = (DataGridRow)AttendanceDataGrid.ItemContainerGenerator.ContainerFromItem(firstItem);
                    if (row != null)
                    {
                        rowHeight = row.ActualHeight;
                    }
                }

                if (rowHeight == 0)
                {
                    rowHeight = 30; // Default row height
                }

                if (viewportHeight > 0 && rowHeight > 0)
                {
                    int newPageSize = (int)(viewportHeight / rowHeight);
                    pageSize = Math.Max(1, newPageSize);
                }
                else
                {
                    pageSize = 1;
                }
            }
            else
            {
                pageSize = 1;
            }
        }

        private List<Models.Attendance> VisibleRecords => attendanceRecords
            .Where(r => MatchesZone(r.Member))
            .Where(r => string.IsNullOrWhiteSpace(_searchQuery) || MemberMatchesSearch(r.Member, _searchQuery))
            .ToList();

        private bool MatchesZone(Member? member)
        {
            return _zoneFilter switch
            {
                "ALL" => true,
                "NONE" => member?.zone == null,
                _ => member?.zone != null && member.zone.Value.ToString() == _zoneFilter
            };
        }

        private static bool MemberMatchesSearch(Member member, string query)
        {
            var zoneName = member.zone.HasValue ? member.zone.Value.GetDisplayName() : string.Empty;
            return (member.FirstName?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false) ||
                   (member.LastName?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false) ||
                   (member.OtherNames?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false) ||
                   (member.PhoneNumber?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false) ||
                   (member.FullName?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false) ||
                   zoneName.Contains(query, StringComparison.OrdinalIgnoreCase);
        }

        private void AdjustCurrentPage()
        {
            if (attendanceRecords == null) return;

            int totalPages = (int)Math.Ceiling((double)VisibleRecords.Count / pageSize);
            if (totalPages == 0)
            {
                CurrentPage = 1;
            }
            else
            {
                CurrentPage = Math.Max(1, Math.Min(CurrentPage, totalPages));
            }
        }

        private void DataGrid_Loaded(object sender, RoutedEventArgs e)
        {
            CalculatePageSize();
            AdjustCurrentPage();
            RefreshDataGrid();
            UpdatePagination();
        }

        private void DataGrid_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            CalculatePageSize();
            AdjustCurrentPage();
            RefreshDataGrid();
            UpdatePagination();
        }

        private async void MarkAttendance_Loaded(object sender, RoutedEventArgs e)
        {
            if (ServiceTypeComboBox.SelectedValue == null &&
                ServiceDatePicker.SelectedDate is DateTime selectedDate &&
                SuggestServiceType(selectedDate) is ServiceType suggested)
            {
                _isLoadingAttendance = true;
                ServiceTypeComboBox.SelectedValue = suggested;
                _isLoadingAttendance = false;
            }

            await LoadAttendanceAsync();
            _isPageLoaded = true;
            RefreshDataGrid();

            // Schedule pagination calculation after UI rendering
            _ = Dispatcher.InvokeAsync(() =>
            {
                CalculatePageSize();
                AdjustCurrentPage();
                RefreshDataGrid();
                UpdatePagination();
            }, DispatcherPriority.Render);

            UpdateActionAvailability();
        }

        public bool ConfirmLeave()
        {
            if (_isSaving)
                return false;

            if (!_hasUnsavedChanges)
                return true;

            var result = MessageBox.Show(
                "You have unsaved attendance changes. Leave without saving?",
                "Unsaved changes",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);
            return result == MessageBoxResult.Yes;
        }

        private void RefreshDataGrid()
        {
            var visibleRecords = VisibleRecords;
            AttendanceDataGrid.ItemsSource = visibleRecords
                .Skip((CurrentPage - 1) * pageSize)
                .Take(pageSize)
                .ToList();
            UpdateTotals();
        }

        private void UpdatePagination()
        {
            if (attendanceRecords == null) return;

            int totalPages = (int)Math.Ceiling((double)VisibleRecords.Count / pageSize);
            IsPaginationVisible = totalPages > 1;

            if (IsPaginationVisible)
            {
                int maxPagesToShow = 4;
                int startPage = 1;
                int endPage;

                if (totalPages > maxPagesToShow)
                {
                    if (CurrentPage <= maxPagesToShow / 2)
                    {
                        startPage = 1;
                        endPage = maxPagesToShow;
                    }
                    else if (CurrentPage > totalPages - maxPagesToShow / 2)
                    {
                        startPage = totalPages - maxPagesToShow + 1;
                        endPage = totalPages;
                    }
                    else
                    {
                        startPage = CurrentPage - maxPagesToShow / 2;
                        endPage = CurrentPage + maxPagesToShow / 2 - 1;
                    }

                    if (endPage >= totalPages)
                    {
                        endPage = totalPages - 1;
                    }
                }
                else
                {
                    endPage = totalPages - 1;
                }

                List<int> pages = new List<int>();

                for (int i = startPage; i <= endPage; i++)
                {
                    pages.Add(i);
                }

                if (endPage < totalPages - 1)
                {
                    pages.Add(-1);
                }

                PageNumbers = pages;
                LastPageNumber = totalPages;
            }
        }

        private void PreviousPage_Click(object sender, RoutedEventArgs e)
        {
            if (CurrentPage > 1)
            {
                CurrentPage--;
                RefreshDataGrid();
                UpdatePagination();
            }
        }

        private void NextPage_Click(object sender, RoutedEventArgs e)
        {
            int totalPages = (int)Math.Ceiling((double)VisibleRecords.Count / pageSize);
            if (CurrentPage < totalPages)
            {
                CurrentPage++;
                RefreshDataGrid();
                UpdatePagination();
            }
        }

        private void PageNumberButton_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && int.TryParse(btn.Content.ToString(), out int pageNumber))
            {
                if (pageNumber != -1)
                {
                    CurrentPage = pageNumber;
                    RefreshDataGrid();
                    UpdatePagination();
                }
            }
        }

        public void ReceiveParameter(object parameter)
        {
            // Attendance page does not take navigation parameters.
        }

        private void UpdateActionAvailability()
        {
            DateTime? selectedDate = ServiceDatePicker.SelectedDate?.Date;
            ServiceType? selectedType = ServiceTypeComboBox.SelectedValue is ServiceType type ? type : null;
            bool hasSelection = selectedType.HasValue && selectedDate.HasValue;
            // A roll is only actionable once the loaded date/service actually matches the pickers.
            // This prevents saving a stale roll under a different service after a failed or
            // interrupted reload.
            bool selectionIsLoaded = hasSelection && _loadedDate == selectedDate && _loadedServiceType == selectedType;
            bool interactionEnabled = !_isLoadingAttendance && !_isSaving;
            bool ready = hasSelection && selectionIsLoaded && interactionEnabled;

            AttendanceDataGrid.IsEnabled = ready;
            SaveAttendanceButton.IsEnabled = ready;
            MarkAllPresentButton.IsEnabled = ready && attendanceRecords.Count > 0;
            ResetAbsentButton.IsEnabled = ready && attendanceRecords.Count > 0;

            ServiceTypeComboBox.IsEnabled = interactionEnabled;
            ServiceDatePicker.IsEnabled = interactionEnabled;
            ServiceThemeTextBox.IsEnabled = interactionEnabled;
            AttendanceSearchTextBox.IsEnabled = interactionEnabled;
            ZoneFilterComboBox.IsEnabled = interactionEnabled;
        }

        private async Task LoadAttendanceAsync()
        {
            _isLoadingAttendance = true;
            UpdateActionAvailability();
            try
            {
                var serviceDate = ServiceDatePicker.SelectedDate ?? DateTime.Today;
                ServiceType? selectedType = ServiceTypeComboBox.SelectedValue is ServiceType type ? type : null;

                var roll = await _attendanceService.LoadRollAsync(serviceDate, selectedType);
                attendanceRecords = roll.Records;
                _savedVisitors = roll.SavedVisitors;
                _savedChildren = roll.SavedChildren;
                _savedOffering = roll.SavedOffering;
                ServiceThemeTextBox.Text = roll.SavedTheme;
                _loadedDate = roll.ServiceDate;
                _loadedServiceType = selectedType;
                _hasUnsavedChanges = false;
                CurrentPage = 1;
                UpdateSaveStatusText(roll);
            }
            catch (Exception ex)
            {
                // Never leave a previous service's roll active under the newly selected service.
                attendanceRecords = [];
                _savedVisitors = 0;
                _savedChildren = 0;
                _savedOffering = 0;
                ServiceThemeTextBox.Text = string.Empty;
                _loadedDate = null;
                _loadedServiceType = null;
                _hasUnsavedChanges = false;
                CurrentPage = 1;
                SaveStatusText.Text = "Not saved yet";
                MessageBox.Show($"Error loading attendance: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                _isLoadingAttendance = false;
                RefreshDataGrid();
                UpdatePagination();
                UpdateActionAvailability();
            }
        }

        private void UpdateSaveStatusText(AttendanceRoll roll)
        {
            if (roll.LastSavedUtc == null)
            {
                SaveStatusText.Text = "Not saved yet";
                return;
            }

            var localTime = roll.LastSavedUtc.Value.ToLocalTime().ToString("dd MMM yyyy, HH:mm", CultureInfo.CurrentCulture);
            SaveStatusText.Text = string.IsNullOrWhiteSpace(roll.LastModifiedByEmail)
                ? $"Last saved {localTime}"
                : $"Last saved {localTime} by {roll.LastModifiedByEmail}";
        }

        private async Task ReloadAttendanceIfNeededAsync()
        {
            if (!_isPageLoaded || _isLoadingAttendance)
                return;

            var serviceDate = ServiceDatePicker.SelectedDate;
            ServiceType? selectedType = ServiceTypeComboBox.SelectedValue is ServiceType type ? type : null;
            if (serviceDate == _loadedDate && selectedType == _loadedServiceType)
                return;

            if (_hasUnsavedChanges)
            {
                var result = MessageBox.Show(
                    "You have unsaved attendance changes. Reload this service and discard them?",
                    "Unsaved changes",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);
                if (result != MessageBoxResult.Yes)
                {
                    _isLoadingAttendance = true;
                    ServiceDatePicker.SelectedDate = _loadedDate;
                    if (_loadedServiceType.HasValue)
                        ServiceTypeComboBox.SelectedValue = _loadedServiceType.Value;
                    else
                        ServiceTypeComboBox.SelectedIndex = -1;
                    _isLoadingAttendance = false;
                    UpdateActionAvailability();
                    return;
                }
            }

            await LoadAttendanceAsync();
            AdjustCurrentPage();
            RefreshDataGrid();
            UpdatePagination();
        }

        private void UpdateTotals()
        {
            int totalPresent = attendanceRecords.Count(r => r.Status == AttendanceStatus.Present);
            int totalMalePresent = attendanceRecords.Count(r => r.Status == AttendanceStatus.Present && r.Member.Sex == Member.Gender.Male);
            int totalFemalePresent = attendanceRecords.Count(r => r.Status == AttendanceStatus.Present && r.Member.Sex == Member.Gender.Female);
            int totalAbsent = attendanceRecords.Count(r => r.Status == AttendanceStatus.Absent);
            int totalExcused = attendanceRecords.Count(r => r.Status == AttendanceStatus.Excused);

            TotalPresentText.Text = totalPresent.ToString();
            TotalMalePresentText.Text = totalMalePresent.ToString();
            TotalFemalePresentText.Text = totalFemalePresent.ToString();
            TotalAbsentText.Text = totalAbsent.ToString();
            TotalExcusedText.Text = totalExcused.ToString();
            TotalVisitorsText.Text = _savedVisitors.ToString();
            TotalChildrenText.Text = _savedChildren.ToString();
        }

        private async void ServiceTypeComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (ServiceTypeComboBox == null || ServiceDatePicker == null || AttendanceDataGrid == null || ServiceThemeTextBox == null)
                return;
            if (_isLoadingAttendance)
                return;

            UpdateActionAvailability();
            if (!_isPageLoaded)
                return;

            await ReloadAttendanceIfNeededAsync();
        }

        private async void ServiceDatePicker_SelectedDateChanged(object sender, SelectionChangedEventArgs e)
        {
            if (ServiceTypeComboBox == null || ServiceDatePicker == null || AttendanceDataGrid == null)
                return;
            if (_isLoadingAttendance)
                return;

            UpdateActionAvailability();
            if (!_isPageLoaded)
                return;

            if (ServiceTypeComboBox.SelectedValue == null && ServiceDatePicker.SelectedDate is DateTime selectedDate)
            {
                var suggested = SuggestServiceType(selectedDate);
                if (suggested.HasValue)
                {
                    _isLoadingAttendance = true;
                    ServiceTypeComboBox.SelectedValue = suggested.Value;
                    _isLoadingAttendance = false;
                    UpdateActionAvailability();
                }
            }

            await ReloadAttendanceIfNeededAsync();
        }

        private void ZoneFilterComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (ZoneFilterComboBox == null || _isLoadingAttendance || !_isPageLoaded)
                return;

            _zoneFilter = ZoneFilterComboBox.SelectedValue as string ?? "ALL";
            CurrentPage = 1;
            AdjustCurrentPage();
            RefreshDataGrid();
            UpdatePagination();
        }

        private void AttendanceSearchTextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            _searchQuery = AttendanceSearchTextBox.Text?.Trim() ?? string.Empty;
            CurrentPage = 1;
            AdjustCurrentPage();
            RefreshDataGrid();
            UpdatePagination();
        }

        private void ServiceThemeTextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_isLoadingAttendance || !_isPageLoaded)
                return;

            _hasUnsavedChanges = true;
        }

        private void ComboBox_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            // Prevent ComboBox from processing scroll events
            e.Handled = true;

            // Forward the scroll event to the parent ScrollViewer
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

        private void AttendanceDataGrid_CellEditEnding(object sender, DataGridCellEditEndingEventArgs e)
        {
            _hasUnsavedChanges = true;
            UpdateTotals();
        }

        private void StatusComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isLoadingAttendance || e.RemovedItems.Count == 0)
                return;

            if (sender is ComboBox comboBox && comboBox.DataContext is Models.Attendance)
            {
                _hasUnsavedChanges = true;
                UpdateTotals();
            }
        }

        private void MarkAllPresent_Click(object sender, RoutedEventArgs e) => ApplyBulkStatus(AttendanceStatus.Present);

        private void ResetAbsent_Click(object sender, RoutedEventArgs e) => ApplyBulkStatus(AttendanceStatus.Absent);

        private void ApplyBulkStatus(AttendanceStatus status)
        {
            if (_isSaving || _isLoadingAttendance)
                return;

            var targets = VisibleRecords;
            if (targets.Count == 0)
                return;

            bool filtered = !string.IsNullOrWhiteSpace(_searchQuery) || _zoneFilter != "ALL";
            if (filtered)
            {
                var label = status == AttendanceStatus.Present ? "Present" : "Absent";
                var result = MessageBox.Show(
                    $"Set {targets.Count} filtered member(s) to {label}?",
                    "Confirm bulk change",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);
                if (result != MessageBoxResult.Yes)
                    return;
            }

            bool changed = false;
            foreach (var record in targets)
            {
                if (record.Status != status)
                {
                    record.Status = status;
                    changed = true;
                }
            }

            if (!changed)
                return;

            _hasUnsavedChanges = true;
            AttendanceDataGrid.Items.Refresh();
            UpdateTotals();
        }

        private void MarkAttendance_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (_isSaving || _isLoadingAttendance)
                return;

            if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control)
            {
                if (SaveAttendanceButton.IsEnabled)
                {
                    e.Handled = true;
                    SaveAttendance_Click(SaveAttendanceButton, new RoutedEventArgs());
                }
                return;
            }

            if (Keyboard.Modifiers != ModifierKeys.None)
                return;

            var focused = Keyboard.FocusedElement;
            if (focused is TextBox or ComboBox or ComboBoxItem)
                return;

            var selectedRecords = AttendanceDataGrid.SelectedItems
                .OfType<Models.Attendance>()
                .ToList();
            if (selectedRecords.Count == 0)
                return;

            AttendanceStatus? newStatus = e.Key switch
            {
                Key.P => AttendanceStatus.Present,
                Key.A => AttendanceStatus.Absent,
                Key.E => AttendanceStatus.Excused,
                _ => null
            };

            if (newStatus == null)
                return;

            e.Handled = true;
            bool changed = false;
            foreach (var record in selectedRecords)
            {
                if (record.Status == newStatus.Value)
                    continue;
                record.Status = newStatus.Value;
                changed = true;
            }

            if (!changed)
                return;

            _hasUnsavedChanges = true;
            AttendanceDataGrid.Items.Refresh();
            UpdateTotals();
        }

        private async void SaveAttendance_Click(object sender, RoutedEventArgs e)
        {
            if (_isSaving || _isLoadingAttendance)
                return;

            if (ServiceTypeComboBox.SelectedValue is not ServiceType serviceType)
            {
                MessageBox.Show("Please select a service type.", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (ServiceDatePicker.SelectedDate is not DateTime selectedDate)
            {
                MessageBox.Show("Please select a service date.", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            DateTime? selectedDateOnly = selectedDate.Date;
            if (serviceType != _loadedServiceType || selectedDateOnly != _loadedDate)
            {
                MessageBox.Show("The attendance roll is still loading or could not be loaded for this selection. Please reselect the service date or type.", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var serviceDate = selectedDate.Date;
            if (serviceDate > DateTime.Today)
            {
                MessageBox.Show("Attendance cannot be saved for a future date.", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (!ConfirmServiceTypeMatchesWeekday(serviceDate, serviceType))
                return;

            // Commit any in-progress cell edit so notes/status are included.
            AttendanceDataGrid.CommitEdit(DataGridEditingUnit.Cell, true);
            AttendanceDataGrid.CommitEdit(DataGridEditingUnit.Row, true);

            var notesTooLong = attendanceRecords.FirstOrDefault(
                r => (r.Notes?.Trim().Length ?? 0) > AttendanceService.MaxNotesLength);
            if (notesTooLong != null)
            {
                MessageBox.Show(
                    $"Notes for {notesTooLong.Member.FullName} cannot exceed {AttendanceService.MaxNotesLength} characters.",
                    "Validation Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return;
            }

            // Set the guard before the first await so rapid double-clicks / Ctrl+S cannot start
            // a second dialog or save while this flow is checking the DB or showing the dialog.
            _isSaving = true;
            UpdateActionAvailability();
            try
            {
                bool hasExistingRecords;
                try
                {
                    hasExistingRecords = await _attendanceService.HasExistingRecordsAsync(serviceDate, serviceType);
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Could not check existing attendance: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                if (hasExistingRecords)
                {
                    var result = MessageBox.Show(
                        "Attendance records already exist for this service. Do you want to update them?",
                        "Attendance Exists",
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Question);
                    if (result != MessageBoxResult.Yes)
                        return;
                }

                int presentCount = attendanceRecords.Count(r => r.Status == AttendanceStatus.Present);
                int absentCount = attendanceRecords.Count(r => r.Status == AttendanceStatus.Absent);
                int excusedCount = attendanceRecords.Count(r => r.Status == AttendanceStatus.Excused);

                var visitorsWindow = new VisitorsInputWindow
                {
                    Owner = Window.GetWindow(this),
                    ServiceTheme = ServiceThemeTextBox.Text,
                    Visitors = _savedVisitors,
                    Children = _savedChildren,
                    OfferingAmount = _savedOffering
                };
                visitorsWindow.SetRollSummary(presentCount, absentCount, excusedCount, attendanceRecords.Count);

                if (visitorsWindow.ShowDialog() != true)
                    return;

                // The dialog was prefilled from the theme text box, so its value is authoritative
                // (including when the user clears the theme there).
                var serviceTheme = visitorsWindow.ServiceTheme;

                var request = new AttendanceSaveRequest
                {
                    ServiceDate = serviceDate,
                    ServiceType = serviceType,
                    Entries = attendanceRecords
                        .Select(r => new AttendanceEntry(r.MemberId ?? string.Empty, r.Status, r.Notes))
                        .ToList(),
                    Visitors = visitorsWindow.Visitors,
                    Children = visitorsWindow.Children,
                    OfferingAmount = visitorsWindow.OfferingAmount,
                    ServiceTheme = serviceTheme
                };

                try
                {
                    await _attendanceService.SaveAsync(request);
                    MessageBox.Show("Attendance saved successfully!", "Success", MessageBoxButton.OK, MessageBoxImage.Information);

                    // Reload the roll so the page shows the persisted state and audit caption.
                    await LoadAttendanceAsync();
                    AdjustCurrentPage();
                    RefreshDataGrid();
                    UpdatePagination();
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"An error occurred while saving attendance: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
            finally
            {
                _isSaving = false;
                UpdateActionAvailability();
            }
        }
    }
}
