using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using AccraRoadAttendance.Data;
using AccraRoadAttendance.Models;
using AccraRoadAttendance.Services;
using AccraRoadAttendance.Views.Dialogs;
using MaterialDesignThemes.Wpf;
using static AccraRoadAttendance.Models.Member;

namespace AccraRoadAttendance.Views.Pages.Attendance
{
    public sealed record ZoneFilterOption(string Value, string Display);

    public partial class MarkAttendance : UserControl, INotifyPropertyChanged, INavigationGuard
    {
        private readonly AttendanceService _attendanceService;
        private readonly IDialogService _dialogService;
        private List<Models.Attendance> attendanceRecords = [];
        private int pageSize = 7;
        private string _searchQuery = string.Empty;
        private string _zoneFilter = "ALL";
        private bool _isLoadingAttendance;
        private bool _isReloading;
        private bool _isPageLoaded;
        private bool _hasUnsavedChanges;
        private bool _isSaving;
        private DateTime? _loadedDate;
        private ServiceType? _loadedServiceType;
        private int _savedVisitors;
        private bool _hasVisitorRecords;
        private int _savedChildren;
        private decimal _savedOffering;
        private string? _loadError;
        private string _cleanSaveStatusText = "Not saved yet";

        // Draft state: drafts are local-only and auto-saved after edits.
        private readonly DispatcherTimer _draftAutoSaveTimer = new()
        {
            Interval = TimeSpan.FromSeconds(1.5)
        };
        private bool _isSavingDraft;
        private bool _hasDraft;
        private DateTime? _draftSavedUtc;
        private string? _draftSavedByEmail;
        private bool _hasStoredSummaryValues;
        private bool _draftSaveError;
        private long _editVersion;
        private bool _leaving;
        private Task<bool>? _saveDraftFlowTask;

        public MarkAttendance(AttendanceService attendanceService, IDialogService dialogService)
        {
            InitializeComponent();
            _attendanceService = attendanceService;
            _dialogService = dialogService;
            DataContext = this;
            InitializeSelectors();
            _draftAutoSaveTimer.Tick += DraftAutoSaveTimer_Tick;

            // Subscribe to DataGrid events
            AttachGridEvents();

            // Subscribe to UserControl events
            this.Loaded += MarkAttendance_Loaded;
            this.Unloaded += (_, _) => _draftAutoSaveTimer.Stop();
            this.PreviewKeyDown += MarkAttendance_PreviewKeyDown;
            UpdateActionAvailability();
        }

        private void AttachGridEvents()
        {
            AttendanceDataGrid.Loaded += DataGrid_Loaded;
            AttendanceDataGrid.SizeChanged += DataGrid_SizeChanged;
        }

        /// <summary>
        /// Design/gallery preview only: renders sample rows without touching the database.
        /// The DI container resolves the (AttendanceService, IDialogService) constructor.
        /// </summary>
        public MarkAttendance()
        {
            InitializeComponent();
            _attendanceService = null!;
            _dialogService = null!;
            DataContext = this;
            InitializeSelectors();
            AttachGridEvents();

            // Keep selection changes from loading a roll. This constructor has no services.
            _isLoadingAttendance = true;
            _isPageLoaded = true;
            ServiceTypeComboBox.SelectedValue = ServiceType.SundayService;
            _loadedDate = ServiceDatePicker.SelectedDate?.Date;
            _loadedServiceType = ServiceType.SundayService;
            attendanceRecords = CreatePreviewRecords();
            _savedVisitors = 3;
            _savedChildren = 5;
            _savedOffering = 125.50m;
            ServiceThemeTextBox.Text = "Walking in faith";
            _cleanSaveStatusText = "Last saved 14 Dec 2026, 09:40 by admin@accraroad.org";
            _isLoadingAttendance = false;
            UpdateSaveStatusIndicator();

            Loaded += (_, _) =>
            {
                _ = Dispatcher.InvokeAsync(() =>
                {
                    CalculatePageSize();
                    AdjustCurrentPage();
                    RefreshDataGrid();
                    UpdatePagination();
                    UpdateActionAvailability();
                }, DispatcherPriority.ApplicationIdle);
            };
        }

        private static IEnumerable<T> FindCells<T>(DependencyObject root) where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                var child = VisualTreeHelper.GetChild(root, i);
                if (child is T match) yield return match;
                foreach (var inner in FindCells<T>(child)) yield return inner;
            }
        }

        private void InitializeSelectors()
        {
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
        }

        private static List<Models.Attendance> CreatePreviewRecords()
        {
            var today = DateTime.Today;
            var samples = new (string First, string Last, string? Other, Member.Gender Sex, Zone? Zone, AttendanceStatus Status, string? Notes)[]
            {
                ("Kofi", "Mensah", "Kwame", Member.Gender.Male, Zone.GalileaZone, AttendanceStatus.Present, null),
                ("Ama", "Serwaa", null, Member.Gender.Female, Zone.IronCityZone, AttendanceStatus.Present, "Led worship"),
                ("Yaw", "Boateng", "Nana", Member.Gender.Male, Zone.GalileaZone, AttendanceStatus.Absent, null),
                ("Akosua", "Adjei", null, Member.Gender.Female, Zone.AmanfromZone, AttendanceStatus.Excused, "Traveling"),
                ("Kwabena", "Osei", null, Member.Gender.Male, Zone.IronCityZone, AttendanceStatus.Present, null),
                ("Abena", "Nyarko", "Esi", Member.Gender.Female, null, AttendanceStatus.Absent, null),
                ("Kwaku", "Appiah", null, Member.Gender.Male, Zone.AmanfromZone, AttendanceStatus.Present, null)
            };

            return samples.Select(s =>
            {
                var member = new Member
                {
                    FirstName = s.First,
                    LastName = s.Last,
                    OtherNames = s.Other,
                    Sex = s.Sex,
                    zone = s.Zone
                };
                return new Models.Attendance
                {
                    Member = member,
                    MemberId = member.Id,
                    ServiceDate = today,
                    ServiceType = ServiceType.SundayService,
                    Status = s.Status,
                    Notes = s.Notes
                };
            }).ToList();
        }

        private Window? OwnerWindow => Window.GetWindow(this);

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

        private async Task<bool> ConfirmServiceTypeMatchesWeekdayAsync(DateTime date, ServiceType serviceType)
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

            return await _dialogService.ConfirmAsync(
                OwnerWindow,
                "Check service date",
                $"{date:dd MMM yyyy} is a {date.DayOfWeek}. Save anyway as {GetEnumDisplayName(serviceType)}?",
                confirmText: "Save anyway",
                cancelText: "Cancel");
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

        private ScrollViewer? _gridScrollViewer;

        private void AttachGridScrollViewer()
        {
            var scrollViewer = GetScrollViewer(AttendanceDataGrid);
            if (ReferenceEquals(_gridScrollViewer, scrollViewer))
                return;

            if (_gridScrollViewer != null)
                _gridScrollViewer.SizeChanged -= GridScrollViewer_SizeChanged;

            _gridScrollViewer = scrollViewer;
            if (_gridScrollViewer != null)
                _gridScrollViewer.SizeChanged += GridScrollViewer_SizeChanged;
        }

        private void GridScrollViewer_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (Math.Abs(e.NewSize.Height - e.PreviousSize.Height) < 0.5)
                return;

            UpdatePageLayout();
        }

        private void UpdatePageLayout()
        {
            CalculatePageSize();
            AdjustCurrentPage();
            RefreshDataGrid();
            UpdatePagination();
        }

        private void CalculatePageSize()
        {
            AttachGridScrollViewer();
            var scrollViewer = _gridScrollViewer;
            if (scrollViewer != null)
            {
                // The DataGrid's ScrollViewer also hosts the column-header row, so only the
                // space below the header counts toward the visible rows.
                double headerHeight = FindCells<DataGridColumnHeader>(AttendanceDataGrid)
                    .FirstOrDefault(h => h.ActualHeight > 0)?.ActualHeight ?? 38;
                double viewportHeight = scrollViewer.ActualHeight - headerHeight;
                double rowHeight = 0;

                // Prefer a realized row; fall back to the compact-row height used with
                // AppDataGridRowCompact (two-line member cell + 4px vertical padding + 2px margin).
                foreach (var item in AttendanceDataGrid.Items)
                {
                    if (AttendanceDataGrid.ItemContainerGenerator.ContainerFromItem(item) is DataGridRow { ActualHeight: > 0 } row)
                    {
                        rowHeight = row.ActualHeight + row.Margin.Top + row.Margin.Bottom;
                        break;
                    }
                }

                if (rowHeight <= 0)
                    rowHeight = 43;

                pageSize = viewportHeight > 0
                    ? Math.Max(1, (int)(viewportHeight / rowHeight))
                    : 1;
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
            if (_dialogService is null)
                return true;

            if (_isSaving)
                return false;

            // Let an in-flight auto-save finish (pumping the dispatcher so its UI
            // continuation can run) before deciding whether anything is still unsaved.
            WaitForPendingDraftSave();

            if (!_hasUnsavedChanges)
                return true;

            var choice = _dialogService.ConfirmThreeWayAsync(
                OwnerWindow,
                "Unsaved attendance marks",
                "You have attendance changes that have not been saved as a draft yet. Save the draft before leaving?",
                primaryText: "Save draft & continue",
                secondaryText: "Discard changes",
                cancelText: "Stay",
                destructiveSecondary: true).GetAwaiter().GetResult();

            if (choice == DialogChoice.Cancel)
                return false;

            if (choice == DialogChoice.Secondary)
            {
                // Keep any previously saved draft; only the in-memory edits are discarded.
                _leaving = true;
                _draftAutoSaveTimer.Stop();
                _hasUnsavedChanges = false;
                return true;
            }

            // Primary: Save draft & continue.
            if (_attendanceService is null || _isLoadingAttendance || _isSaving)
                return false;

            AttendanceDataGrid.CommitEdit(DataGridEditingUnit.Cell, true);
            AttendanceDataGrid.CommitEdit(DataGridEditingUnit.Row, true);

            if (!TryBuildDraftRequest(out var request, out var error))
            {
                _dialogService.ShowMessageAsync(
                    OwnerWindow,
                    "Draft not saved",
                    error ?? "The draft could not be saved.").GetAwaiter().GetResult();
                return false;
            }

            _leaving = true;
            _draftAutoSaveTimer.Stop();
            try
            {
                // Task.Run keeps the database work off the UI thread so blocking here
                // (navigation guards are synchronous) cannot deadlock the dispatcher.
                var result = Task.Run(() => _attendanceService.SaveDraftAsync(request!)).GetAwaiter().GetResult();
                _hasDraft = true;
                _draftSavedUtc = DateTime.SpecifyKind(result.SavedAtUtc, DateTimeKind.Utc);
                _draftSavedByEmail = result.LastModifiedByEmail;
                _draftSaveError = false;
                _hasUnsavedChanges = false;
                return true;
            }
            catch (Exception ex)
            {
                _leaving = false;
                Debug.WriteLine(ex);
                _dialogService.ShowErrorAsync(
                    OwnerWindow,
                    "Draft not saved",
                    "The draft could not be saved. Stay on this page and try again.").GetAwaiter().GetResult();
                if (_hasUnsavedChanges)
                    ScheduleDraftAutoSave();
                return false;
            }
        }

        private void WaitForPendingDraftSave()
        {
            var task = _saveDraftFlowTask;
            if (task == null || task.IsCompleted)
                return;

            var frame = new DispatcherFrame();
            _ = task.ContinueWith(
                _ => Dispatcher.BeginInvoke(new Action(() => frame.Continue = false)),
                TaskScheduler.Default);
            Dispatcher.PushFrame(frame);
        }

        private void RevertServiceSelection()
        {
            _isLoadingAttendance = true;
            ServiceDatePicker.SelectedDate = _loadedDate;
            if (_loadedServiceType.HasValue)
                ServiceTypeComboBox.SelectedValue = _loadedServiceType.Value;
            else
                ServiceTypeComboBox.SelectedIndex = -1;
            _isLoadingAttendance = false;
            UpdateActionAvailability();
        }

        private void MarkDirty()
        {
            _editVersion++;
            _hasUnsavedChanges = true;
            _draftSaveError = false;
            UpdateSaveStatusIndicator();
            ScheduleDraftAutoSave();
        }

        private void ScheduleDraftAutoSave()
        {
            if (_attendanceService is null || _dialogService is null || _leaving || _isSaving || _isLoadingAttendance)
                return;
            _draftAutoSaveTimer.Stop();
            _draftAutoSaveTimer.Start();
        }

        private async void DraftAutoSaveTimer_Tick(object? sender, EventArgs e)
        {
            _draftAutoSaveTimer.Stop();
            if (_leaving || _isLoadingAttendance || _isSaving || !_hasUnsavedChanges)
                return;
            await SaveDraftAsync(userInitiated: false);
        }

        private bool TryBuildDraftRequest(out AttendanceDraftSaveRequest? request, out string? error)
        {
            request = null;
            error = null;

            if (_loadedDate is not DateTime serviceDate || _loadedServiceType is not ServiceType serviceType)
            {
                error = "Select a service date and type before saving a draft.";
                return false;
            }

            if (serviceDate.Date > DateTime.Today)
            {
                error = "Attendance cannot be saved for a future date.";
                return false;
            }

            var notesTooLong = attendanceRecords.FirstOrDefault(
                r => (r.Notes?.Trim().Length ?? 0) > AttendanceService.MaxNotesLength);
            if (notesTooLong != null)
            {
                error = $"Notes for {notesTooLong.Member.FullName} cannot exceed {AttendanceService.MaxNotesLength} characters.";
                return false;
            }

            if ((ServiceThemeTextBox.Text?.Trim().Length ?? 0) > AttendanceService.MaxThemeLength)
            {
                error = $"Service theme cannot exceed {AttendanceService.MaxThemeLength} characters.";
                return false;
            }

            request = new AttendanceDraftSaveRequest
            {
                ServiceDate = serviceDate.Date,
                ServiceType = serviceType,
                Entries = attendanceRecords
                    .Select(r => new AttendanceEntry(r.MemberId ?? string.Empty, r.Status, r.Notes))
                    .ToList(),
                ServiceTheme = ServiceThemeTextBox.Text,
                Visitors = _hasVisitorRecords || _hasStoredSummaryValues ? _savedVisitors : null,
                Children = _hasStoredSummaryValues ? _savedChildren : null,
                OfferingAmount = _hasStoredSummaryValues ? _savedOffering : null
            };
            return true;
        }

        private Task<bool> SaveDraftAsync(bool userInitiated)
        {
            var previous = _saveDraftFlowTask;
            var task = SaveDraftFlowAsync(previous, userInitiated);
            _saveDraftFlowTask = task;
            return task;
        }

        private async Task<bool> SaveDraftFlowAsync(Task<bool>? previous, bool userInitiated)
        {
            if (previous != null)
            {
                try { await previous; }
                catch { /* the previous flow reports its own errors */ }
            }

            if (_leaving)
                return false;
            if (_attendanceService is null || _dialogService is null)
                return false;
            if (_isLoadingAttendance || _isSaving)
                return false;
            if (!_hasUnsavedChanges && !userInitiated)
                return true;

            // Commit in-progress cell edits so notes/status are included.
            AttendanceDataGrid.CommitEdit(DataGridEditingUnit.Cell, true);
            AttendanceDataGrid.CommitEdit(DataGridEditingUnit.Row, true);

            if (!TryBuildDraftRequest(out var request, out var error))
            {
                _draftSaveError = true;
                UpdateSaveStatusIndicator();
                if (userInitiated && error != null)
                    await _dialogService.ShowMessageAsync(OwnerWindow, "Draft not saved", error);
                return false;
            }

            long savedVersion = _editVersion;
            _isSavingDraft = true;
            UpdateSaveStatusIndicator();
            UpdateActionAvailability();
            try
            {
                var result = await Task.Run(() => _attendanceService.SaveDraftAsync(request!));
                // A service switch or reload can finish while this write is in flight.
                // Do not paint the previous service's draft caption onto the new roll.
                if (_leaving || _isLoadingAttendance)
                    return true;
                if (_loadedDate != request!.ServiceDate.Date || _loadedServiceType != request.ServiceType)
                    return true;

                _hasDraft = true;
                _draftSavedUtc = DateTime.SpecifyKind(result.SavedAtUtc, DateTimeKind.Utc);
                _draftSavedByEmail = result.LastModifiedByEmail;
                _draftSaveError = false;
                if (_editVersion == savedVersion)
                    _hasUnsavedChanges = false;
                return true;
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
                if (!_leaving)
                {
                    _draftSaveError = true;
                    if (userInitiated)
                    {
                        await _dialogService.ShowErrorAsync(
                            OwnerWindow,
                            "Draft not saved",
                            "The draft could not be saved. Your changes are still on screen; try again.");
                    }
                }
                return false;
            }
            finally
            {
                _isSavingDraft = false;
                if (!_leaving)
                {
                    UpdateSaveStatusIndicator();
                    UpdateActionAvailability();
                    if (_hasUnsavedChanges && !_isSaving)
                        ScheduleDraftAutoSave();
                }
            }
        }

        private async void SaveDraft_Click(object sender, RoutedEventArgs e)
        {
            if (_attendanceService is null || _dialogService is null)
                return;
            if (_isSaving || _isLoadingAttendance || _isSavingDraft)
                return;
            await SaveDraftAsync(userInitiated: true);
        }

        private void RefreshDataGrid()
        {
            var visibleRecords = VisibleRecords;
            AttendanceDataGrid.ItemsSource = visibleRecords
                .Skip((CurrentPage - 1) * pageSize)
                .Take(pageSize)
                .ToList();
            UpdateTotals();
            UpdateGridState();
        }

        private void UpdateRangeText()
        {
            int totalVisible = VisibleRecords.Count;
            if (totalVisible == 0)
            {
                RangeTextTextBlock.Text = string.Empty;
                return;
            }

            int start = (CurrentPage - 1) * pageSize + 1;
            int end = Math.Min(start + pageSize - 1, totalVisible);
            var text = $"Showing {start}–{end} of {totalVisible}";
            bool filtered = !string.IsNullOrWhiteSpace(_searchQuery) || _zoneFilter != "ALL";
            if (filtered && attendanceRecords.Count != totalVisible)
                text += $" · totals cover all {attendanceRecords.Count} in the roll";

            RangeTextTextBlock.Text = text;
        }

        private void UpdateGridState()
        {
            if (GridStateOverlay is null)
                return;

            bool isLoading = _isLoadingAttendance;
            GridLoadingState.Visibility = isLoading ? Visibility.Visible : Visibility.Collapsed;

            bool showEmpty = false;
            if (!isLoading)
            {
                var hasSelection = ServiceTypeComboBox.SelectedValue is ServiceType && ServiceDatePicker.SelectedDate is not null;
                if (!hasSelection || VisibleRecords.Count == 0)
                {
                    showEmpty = true;
                    if (_loadError != null)
                    {
                        GridEmptyState.Kind = PackIconKind.AlertCircleOutline;
                        GridEmptyState.Title = "Couldn't load this roll";
                        GridEmptyState.Message = _loadError;
                    }
                    else if (!hasSelection || _loadedDate == null || _loadedServiceType == null)
                    {
                        GridEmptyState.Kind = PackIconKind.CalendarQuestionOutline;
                        GridEmptyState.Title = "Choose a service";
                        GridEmptyState.Message = "Pick a service date and type to load the roll.";
                    }
                    else if (attendanceRecords.Count == 0)
                    {
                        GridEmptyState.Kind = PackIconKind.AccountGroupOutline;
                        GridEmptyState.Title = "No active members";
                        GridEmptyState.Message = "Add active members before taking attendance for this service.";
                    }
                    else
                    {
                        GridEmptyState.Kind = PackIconKind.MagnifyClose;
                        GridEmptyState.Title = "No members match your filters";
                        GridEmptyState.Message = "Try a different search term or zone.";
                    }
                }
            }

            GridEmptyState.Visibility = showEmpty ? Visibility.Visible : Visibility.Collapsed;
            GridStateOverlay.Visibility = (isLoading || showEmpty) ? Visibility.Visible : Visibility.Collapsed;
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

            UpdateRangeText();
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
            // Draft auto-save uses the scoped context off the UI thread. Keep the
            // pickers disabled so a service switch cannot start a load beside that write.
            bool interactionEnabled = !_isLoadingAttendance && !_isSaving && !_isReloading && !_isSavingDraft;
            bool ready = hasSelection && selectionIsLoaded && interactionEnabled;

            AttendanceDataGrid.IsEnabled = ready;
            SaveAttendanceButton.IsEnabled = ready && !_isSavingDraft;
            SaveDraftButton.IsEnabled = ready && !_isSavingDraft;
            ManageVisitorsButton.IsEnabled = ready && !_isSavingDraft;
            MarkAllPresentButton.IsEnabled = ready && attendanceRecords.Count > 0;
            ResetAbsentButton.IsEnabled = ready && attendanceRecords.Count > 0;

            ServiceTypeComboBox.IsEnabled = interactionEnabled;
            ServiceDatePicker.IsEnabled = interactionEnabled;
            ServiceThemeTextBox.IsEnabled = interactionEnabled;
            AttendanceSearchTextBox.IsEnabled = interactionEnabled;
            ZoneFilterComboBox.IsEnabled = interactionEnabled;

            UpdateGridState();
        }

        private async Task LoadAttendanceAsync()
        {
            if (_attendanceService is null)
                return;

            _draftAutoSaveTimer.Stop();
            _editVersion++;
            _isLoadingAttendance = true;
            UpdateActionAvailability();
            try
            {
                var serviceDate = ServiceDatePicker.SelectedDate;
                ServiceType? selectedType = ServiceTypeComboBox.SelectedValue is ServiceType type ? type : null;
                if (serviceDate is null || selectedType is null)
                {
                    attendanceRecords = [];
                    _savedVisitors = 0;
                    _hasVisitorRecords = false;
                    _savedChildren = 0;
                    _savedOffering = 0;
                    ServiceThemeTextBox.Text = string.Empty;
                    _loadedDate = null;
                    _loadedServiceType = null;
                    _loadError = null;
                    _hasUnsavedChanges = false;
                    _hasDraft = false;
                    _draftSavedUtc = null;
                    _draftSavedByEmail = null;
                    _hasStoredSummaryValues = false;
                    _draftSaveError = false;
                    _cleanSaveStatusText = "Not saved yet";
                    UpdateSaveStatusIndicator();
                    CurrentPage = 1;
                    return;
                }

                var roll = await _attendanceService.LoadRollAsync(serviceDate.Value, selectedType);
                attendanceRecords = roll.Records;
                _savedVisitors = roll.SavedVisitors;
                _hasVisitorRecords = roll.HasVisitorRecords;
                _savedChildren = roll.SavedChildren;
                _savedOffering = roll.SavedOffering;
                ServiceThemeTextBox.Text = roll.SavedTheme;
                _loadedDate = roll.ServiceDate;
                _loadedServiceType = selectedType;
                _hasUnsavedChanges = false;
                _hasDraft = roll.HasDraft;
                _draftSavedUtc = roll.DraftLastModifiedUtc;
                _draftSavedByEmail = roll.DraftLastModifiedByEmail;
                _hasStoredSummaryValues = roll.HasSummaryValues;
                _draftSaveError = false;
                _loadError = null;
                CurrentPage = 1;
                UpdateSaveStatusText(roll);
            }
            catch (Exception ex)
            {
                // Never leave a previous service's roll active under the newly selected service.
                attendanceRecords = [];
                _savedVisitors = 0;
                _hasVisitorRecords = false;
                _savedChildren = 0;
                _savedOffering = 0;
                ServiceThemeTextBox.Text = string.Empty;
                _loadedDate = null;
                _loadedServiceType = null;
                _hasUnsavedChanges = false;
                _hasDraft = false;
                _draftSavedUtc = null;
                _draftSavedByEmail = null;
                _hasStoredSummaryValues = false;
                _draftSaveError = false;
                _loadError = "The roll could not be loaded. Check the database and try again.";
                _cleanSaveStatusText = "Not saved yet";
                UpdateSaveStatusIndicator();
                CurrentPage = 1;
                Debug.WriteLine(ex);
                await _dialogService.ShowErrorAsync(OwnerWindow, "Could not load attendance", _loadError);
            }
            finally
            {
                _isLoadingAttendance = false;
                RefreshDataGrid();
                UpdatePagination();
                UpdateActionAvailability();
            }
        }

        private void UpdateSaveStatusIndicator()
        {
            if (SaveStatusText is null)
                return;

            if (_isSavingDraft)
            {
                SaveStatusText.Text = "Saving draft…";
                SaveStatusText.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            }
            else if (_hasUnsavedChanges)
            {
                SaveStatusText.Text = _draftSaveError
                    ? "Unsaved changes — draft not saved"
                    : "Unsaved changes";
                SaveStatusText.SetResourceReference(TextBlock.ForegroundProperty, "WarningBrush");
            }
            else if (_hasDraft)
            {
                var text = _draftSavedUtc == null
                    ? "Draft saved"
                    : $"Draft saved {_draftSavedUtc.Value.ToLocalTime().ToString("dd MMM yyyy, HH:mm", CultureInfo.CurrentCulture)}";
                if (!string.IsNullOrWhiteSpace(_draftSavedByEmail))
                    text += $" by {_draftSavedByEmail}";
                SaveStatusText.Text = text;
                SaveStatusText.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            }
            else
            {
                SaveStatusText.Text = _cleanSaveStatusText;
                SaveStatusText.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            }
        }

        private void UpdateSaveStatusText(AttendanceRoll roll)
        {
            if (roll.LastSavedUtc == null)
            {
                _cleanSaveStatusText = "Not saved yet";
            }
            else
            {
                var localTime = roll.LastSavedUtc.Value.ToLocalTime().ToString("dd MMM yyyy, HH:mm", CultureInfo.CurrentCulture);
                _cleanSaveStatusText = string.IsNullOrWhiteSpace(roll.LastModifiedByEmail)
                    ? $"Last saved {localTime}"
                    : $"Last saved {localTime} by {roll.LastModifiedByEmail}";
            }

            UpdateSaveStatusIndicator();
        }

        private async Task ReloadAttendanceIfNeededAsync()
        {
            if (_attendanceService is null || _dialogService is null)
                return;

            if (!_isPageLoaded || _isLoadingAttendance || _isReloading)
                return;

            var serviceDate = ServiceDatePicker.SelectedDate;
            ServiceType? selectedType = ServiceTypeComboBox.SelectedValue is ServiceType type ? type : null;
            if (serviceDate == _loadedDate && selectedType == _loadedServiceType)
                return;

            _isReloading = true;
            UpdateActionAvailability();
            try
            {
                if (_hasUnsavedChanges)
                {
                    // Saving the current service's draft is automatic when switching services;
                    // only ask if the draft write itself failed (for example DB unavailable).
                    var savedDraft = await SaveDraftAsync(userInitiated: false);
                    if (!savedDraft)
                    {
                        var discard = await _dialogService.ConfirmAsync(
                            OwnerWindow,
                            "Draft not saved",
                            "Your changes for the current service could not be saved as a draft. Reload and discard them?",
                            confirmText: "Discard and reload",
                            cancelText: "Keep editing",
                            destructive: true);
                        if (!discard)
                        {
                            RevertServiceSelection();
                            return;
                        }

                        _draftAutoSaveTimer.Stop();
                        _editVersion++;
                        _hasUnsavedChanges = false;
                        _draftSaveError = false;
                        UpdateSaveStatusIndicator();
                    }
                }

                await LoadAttendanceAsync();
                AdjustCurrentPage();
                RefreshDataGrid();
                UpdatePagination();
            }
            finally
            {
                _isReloading = false;
                UpdateActionAvailability();
            }
        }

        private void UpdateTotals()
        {
            int totalPresent = attendanceRecords.Count(r => r.Status == AttendanceStatus.Present);
            int totalMalePresent = attendanceRecords.Count(r => r.Status == AttendanceStatus.Present && r.Member.Sex == Member.Gender.Male);
            int totalFemalePresent = attendanceRecords.Count(r => r.Status == AttendanceStatus.Present && r.Member.Sex == Member.Gender.Female);
            int totalAbsent = attendanceRecords.Count(r => r.Status == AttendanceStatus.Absent);
            int totalExcused = attendanceRecords.Count(r => r.Status == AttendanceStatus.Excused);

            TotalPresentText.Text = totalPresent.ToString();
            TotalAbsentText.Text = totalAbsent.ToString();
            TotalExcusedText.Text = totalExcused.ToString();
            TotalVisitorsText.Text = _savedVisitors.ToString();
            ManageVisitorsCountText.Text = $"({_savedVisitors})";
            TotalChildrenText.Text = _savedChildren.ToString();
            TotalOfferingText.Text = "₵" + _savedOffering.ToString("N2", CultureInfo.InvariantCulture);
            PresentStatChip.ToolTip = $"Men: {totalMalePresent} · Women: {totalFemalePresent}";
        }

        private async void ServiceTypeComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (ServiceTypeComboBox == null || ServiceDatePicker == null || AttendanceDataGrid == null || ServiceThemeTextBox == null)
                return;
            if (_isLoadingAttendance || _isReloading)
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
            if (_isLoadingAttendance || _isReloading)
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

            MarkDirty();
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
            if (_isLoadingAttendance)
                return;

            UpdateTotals();
            MarkDirty();
        }

        private void StatusSelector_StatusChanged(object? sender, EventArgs e)
        {
            if (_isLoadingAttendance)
                return;

            UpdateTotals();
            MarkDirty();
        }

        private async void MarkAllPresent_Click(object sender, RoutedEventArgs e) => await ApplyBulkStatusAsync(AttendanceStatus.Present);

        private async void ResetAbsent_Click(object sender, RoutedEventArgs e) => await ApplyBulkStatusAsync(AttendanceStatus.Absent);

        private async Task ApplyBulkStatusAsync(AttendanceStatus status)
        {
            if (_isSaving || _isLoadingAttendance)
                return;

            var targets = VisibleRecords;
            if (targets.Count == 0)
                return;

            bool filtered = !string.IsNullOrWhiteSpace(_searchQuery) || _zoneFilter != "ALL";
            if (filtered)
            {
                var label = status == AttendanceStatus.Present ? "present" : "absent";
                var confirmed = await _dialogService.ConfirmAsync(
                    OwnerWindow,
                    "Confirm bulk change",
                    $"Set {targets.Count} filtered member(s) to {label}?",
                    confirmText: "Set status",
                    cancelText: "Cancel");
                if (!confirmed)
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

            AttendanceDataGrid.Items.Refresh();
            UpdateTotals();
            MarkDirty();
        }

        private void MarkAttendance_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (_isSaving || _isLoadingAttendance)
                return;

            if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control)
            {
                if (SaveDraftButton.IsEnabled)
                {
                    e.Handled = true;
                    SaveDraft_Click(SaveDraftButton, new RoutedEventArgs());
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

            AttendanceDataGrid.Items.Refresh();
            UpdateTotals();
            MarkDirty();
        }

        private void ManageVisitors_Click(object sender, RoutedEventArgs e)
        {
            if (_attendanceService is null || _dialogService is null)
                return;
            if (_isSaving || _isLoadingAttendance || _isSavingDraft || _isReloading)
                return;
            if (_loadedDate is not DateTime serviceDate || _loadedServiceType is not ServiceType serviceType)
                return;
            if (ServiceDatePicker.SelectedDate?.Date != serviceDate ||
                ServiceTypeComboBox.SelectedValue is not ServiceType selectedType ||
                selectedType != serviceType)
            {
                return;
            }

            AttendanceDataGrid.CommitEdit(DataGridEditingUnit.Cell, true);
            AttendanceDataGrid.CommitEdit(DataGridEditingUnit.Row, true);

            var previousCount = _savedVisitors;
            var previousHasVisitorRecords = _hasVisitorRecords;
            // ShowDialog pumps the dispatcher, so stop auto-save until the dialog returns.
            _draftAutoSaveTimer.Stop();
            var window = new VisitorRecordsWindow(
                _attendanceService,
                _dialogService,
                serviceDate,
                serviceType,
                _hasVisitorRecords)
            {
                Owner = OwnerWindow
            };
            window.ShowDialog();

            // A failed load leaves ActiveVisitorCount at 0. Do not replace a real count with that.
            if (window.VisitorsLoaded && window.HasVisitorRecords)
            {
                _hasVisitorRecords = true;
                _savedVisitors = window.ActiveVisitorCount;
            }

            UpdateTotals();
            if (_hasVisitorRecords != previousHasVisitorRecords || _savedVisitors != previousCount)
                MarkDirty();
            else if (_hasUnsavedChanges && !_isSaving && !_leaving)
                ScheduleDraftAutoSave();
        }

        private async void SaveAttendance_Click(object sender, RoutedEventArgs e)
        {
            if (_attendanceService is null || _dialogService is null)
                return;

            if (_isSaving || _isLoadingAttendance || _isSavingDraft)
                return;

            var owner = OwnerWindow;

            if (ServiceTypeComboBox.SelectedValue is not ServiceType serviceType)
            {
                await _dialogService.ShowMessageAsync(owner, "Attendance not saved", "Select a service type before saving.");
                return;
            }

            if (ServiceDatePicker.SelectedDate is not DateTime selectedDate)
            {
                await _dialogService.ShowMessageAsync(owner, "Attendance not saved", "Select a service date before saving.");
                return;
            }

            DateTime? selectedDateOnly = selectedDate.Date;
            if (serviceType != _loadedServiceType || selectedDateOnly != _loadedDate)
            {
                await _dialogService.ShowMessageAsync(
                    owner,
                    "Attendance not saved",
                    "The attendance roll is still loading or could not be loaded for this selection. Reselect the service date or type and try again.");
                return;
            }

            var serviceDate = selectedDate.Date;
            if (serviceDate > DateTime.Today)
            {
                await _dialogService.ShowMessageAsync(owner, "Attendance not saved", "Attendance cannot be saved for a future date.");
                return;
            }

            if (!await ConfirmServiceTypeMatchesWeekdayAsync(serviceDate, serviceType))
                return;

            // Commit any in-progress cell edit so notes/status are included.
            AttendanceDataGrid.CommitEdit(DataGridEditingUnit.Cell, true);
            AttendanceDataGrid.CommitEdit(DataGridEditingUnit.Row, true);

            var notesTooLong = attendanceRecords.FirstOrDefault(
                r => (r.Notes?.Trim().Length ?? 0) > AttendanceService.MaxNotesLength);
            if (notesTooLong != null)
            {
                await _dialogService.ShowMessageAsync(
                    owner,
                    "Attendance not saved",
                    $"Notes for {notesTooLong.Member.FullName} cannot exceed {AttendanceService.MaxNotesLength} characters.");
                return;
            }

            // Set the guard before the first await so rapid double-clicks / Ctrl+S cannot start
            // a second dialog or save while this flow is checking the DB or showing the dialog.
            _isSaving = true;
            _draftAutoSaveTimer.Stop();
            UpdateActionAvailability();
            try
            {
                // Wait for any in-flight auto-save so a late draft write can never land
                // after the finalise transaction and leave a stale draft behind.
                var pendingDraftSave = _saveDraftFlowTask;
                if (pendingDraftSave != null)
                {
                    try { await pendingDraftSave; }
                    catch (Exception ex) { Debug.WriteLine(ex); }
                }

                bool hasExistingRecords;
                try
                {
                    hasExistingRecords = await _attendanceService.HasExistingRecordsAsync(serviceDate, serviceType);
                }
                catch (Exception ex)
                {
                    Debug.WriteLine(ex);
                    await _dialogService.ShowErrorAsync(owner, "Could not check existing attendance", "Attendance could not be checked. Try again.");
                    return;
                }

                if (hasExistingRecords)
                {
                    var overwrite = await _dialogService.ConfirmAsync(
                        owner,
                        "Attendance already exists",
                        "Attendance records already exist for this service. Do you want to update them?",
                        confirmText: "Update records",
                        cancelText: "Cancel");
                    if (!overwrite)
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
                if (_hasVisitorRecords)
                    visitorsWindow.UseRecordedVisitors(_savedVisitors);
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

                    // Reload the roll so the page shows the persisted state and audit caption.
                    await LoadAttendanceAsync();
                    if (_loadError == null)
                    {
                        await _dialogService.ShowSuccessAsync(
                            owner,
                            "Attendance saved",
                            $"Attendance was saved for {serviceType.GetDisplayName()} on {serviceDate:dd MMM yyyy}.");
                    }

                    AdjustCurrentPage();
                    RefreshDataGrid();
                    UpdatePagination();
                }
                catch (Exception ex)
                {
                    Debug.WriteLine(ex);
                    await _dialogService.ShowErrorAsync(owner, "Could not save attendance", "Attendance could not be saved. Try again.");
                }
            }
            finally
            {
                _isSaving = false;
                UpdateActionAvailability();
                if (_hasUnsavedChanges)
                    ScheduleDraftAutoSave();
            }
        }
    }
}
