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
        private bool _isPageLoaded;
        private bool _hasUnsavedChanges;
        private bool _isSaving;
        private DateTime? _loadedDate;
        private ServiceType? _loadedServiceType;
        private int _savedVisitors;
        private int _savedChildren;
        private decimal _savedOffering;
        private string? _loadError;
        private string _cleanSaveStatusText = "Not saved yet";

        public MarkAttendance(AttendanceService attendanceService, IDialogService dialogService)
        {
            InitializeComponent();
            _attendanceService = attendanceService;
            _dialogService = dialogService;
            DataContext = this;
            InitializeSelectors();

            // Subscribe to DataGrid events
            AttachGridEvents();

            // Subscribe to UserControl events
            this.Loaded += MarkAttendance_Loaded;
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

            if (Environment.GetEnvironmentVariable("ATT_DEBUG_LAYOUT") == "1")
                System.IO.File.WriteAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "att-layout.txt"), "preview ctor\n");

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

                    // TEMP layout diagnostic
                    if (Environment.GetEnvironmentVariable("ATT_DEBUG_LAYOUT") == "1")
                    {
                        var lines = new List<string> { $"pageSize={pageSize}" };
                        lines.Add($"sv={_gridScrollViewer?.ActualHeight:0.##} svVp={_gridScrollViewer?.ViewportHeight:0.##} svExt={_gridScrollViewer?.ExtentHeight:0.##} svScrollH={_gridScrollViewer?.ScrollableHeight:0.##} svViewH={_gridScrollViewer?.ViewportHeight:0.##} dg={AttendanceDataGrid.ActualHeight:0.##} pageSize={pageSize} rowsVisible={FindCells<DataGridRow>(AttendanceDataGrid).Count()} items={AttendanceDataGrid.Items.Count}");
                        lines.Add($"gridCellStyle={(AttendanceDataGrid.CellStyle as Style)?.GetHashCode()} col0CellStyle={(AttendanceDataGrid.Columns[0].CellStyle as Style)?.GetHashCode() ?? -1} implicitCellStyle={(Application.Current.TryFindResource(typeof(DataGridCell)) as Style)?.GetHashCode() ?? -1}");
                        lines.Add($"col0type={AttendanceDataGrid.Columns[0].GetType().Name} col2type={AttendanceDataGrid.Columns[2].GetType().Name} col2Style={(AttendanceDataGrid.Columns[2].CellStyle as Style)?.GetHashCode() ?? -1}");
                        lines.Add($"gridStyleIsApp={ReferenceEquals(AttendanceDataGrid.Style, Application.Current.TryFindResource("AppDataGrid"))} implicitCell={(Application.Current.TryFindResource(typeof(DataGridCell)) as Style)?.GetHashCode()} appResCell={(Application.Current.TryFindResource("AppDataGridCell") as Style)?.GetHashCode()}");
                        var probeCell = FindCells<DataGridCell>(AttendanceDataGrid).FirstOrDefault();
                        if (probeCell != null)
                            lines.Add($"probeCellStyle={probeCell.Style?.GetHashCode()} local={probeCell.ReadLocalValue(FrameworkElement.StyleProperty)} isImplicit={ReferenceEquals(probeCell.Style, Application.Current.TryFindResource(typeof(DataGridCell)))} isGrid={ReferenceEquals(probeCell.Style, AttendanceDataGrid.CellStyle)}");
                        AttendanceDataGrid.UpdateLayout();
                        foreach (var row in FindCells<DataGridRow>(AttendanceDataGrid))
                        {
                            lines.Add($"row={row.ActualHeight:0.##} desired={row.DesiredSize.Height:0.##} min={row.MinHeight:0.##}");
                            foreach (var cell in FindCells<DataGridCell>(row))
                            {
                                lines.Add($"  cell={cell.ActualHeight:0.##} content={cell.Content?.GetType().Name} desired={cell.DesiredSize.Height:0.##} styleIsApp={ReferenceEquals(cell.Style, AttendanceDataGrid.CellStyle)} styleHash={cell.Style?.GetHashCode()} implicit={ReferenceEquals(cell.Style, Application.Current.TryFindResource(typeof(DataGridCell)))} padding={cell.Padding}");
                                foreach (var el in FindCells<FrameworkElement>(cell).Where(e => e.ActualHeight > 26))
                                    lines.Add($"    {el.GetType().Name} h={el.ActualHeight:0.##} min={el.MinHeight:0.##} margin={el.Margin}");
                            }
                        }
                        System.IO.File.AppendAllLines(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "att-layout.txt"), lines);
                    }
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

            if (!_hasUnsavedChanges)
                return true;

            return _dialogService.ConfirmAsync(
                OwnerWindow,
                "Unsaved changes",
                "You have unsaved attendance changes. Leave without saving?",
                confirmText: "Leave without saving",
                cancelText: "Stay",
                destructive: true).GetAwaiter().GetResult();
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

            UpdateGridState();
        }

        private async Task LoadAttendanceAsync()
        {
            if (_attendanceService is null)
                return;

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
                    _savedChildren = 0;
                    _savedOffering = 0;
                    ServiceThemeTextBox.Text = string.Empty;
                    _loadedDate = null;
                    _loadedServiceType = null;
                    _loadError = null;
                    _hasUnsavedChanges = false;
                    _cleanSaveStatusText = "Not saved yet";
                    UpdateSaveStatusIndicator();
                    CurrentPage = 1;
                    return;
                }

                var roll = await _attendanceService.LoadRollAsync(serviceDate.Value, selectedType);
                attendanceRecords = roll.Records;
                _savedVisitors = roll.SavedVisitors;
                _savedChildren = roll.SavedChildren;
                _savedOffering = roll.SavedOffering;
                ServiceThemeTextBox.Text = roll.SavedTheme;
                _loadedDate = roll.ServiceDate;
                _loadedServiceType = selectedType;
                _hasUnsavedChanges = false;
                _loadError = null;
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
            if (_hasUnsavedChanges)
            {
                SaveStatusText.Text = "Unsaved changes";
                SaveStatusText.SetResourceReference(TextBlock.ForegroundProperty, "WarningBrush");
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

            if (!_isPageLoaded || _isLoadingAttendance)
                return;

            var serviceDate = ServiceDatePicker.SelectedDate;
            ServiceType? selectedType = ServiceTypeComboBox.SelectedValue is ServiceType type ? type : null;
            if (serviceDate == _loadedDate && selectedType == _loadedServiceType)
                return;

            if (_hasUnsavedChanges)
            {
                var discard = await _dialogService.ConfirmAsync(
                    OwnerWindow,
                    "Unsaved changes",
                    "You have unsaved attendance changes. Reload this service and discard them?",
                    confirmText: "Discard and reload",
                    cancelText: "Keep editing",
                    destructive: true);
                if (!discard)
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
            TotalAbsentText.Text = totalAbsent.ToString();
            TotalExcusedText.Text = totalExcused.ToString();
            TotalVisitorsText.Text = _savedVisitors.ToString();
            TotalChildrenText.Text = _savedChildren.ToString();
            TotalOfferingText.Text = "₵" + _savedOffering.ToString("N2", CultureInfo.InvariantCulture);
            PresentStatChip.ToolTip = $"Men: {totalMalePresent} · Women: {totalFemalePresent}";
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
            UpdateSaveStatusIndicator();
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
            UpdateSaveStatusIndicator();
        }

        private void StatusSelector_StatusChanged(object? sender, EventArgs e)
        {
            if (_isLoadingAttendance)
                return;

            _hasUnsavedChanges = true;
            UpdateTotals();
            UpdateSaveStatusIndicator();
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

            _hasUnsavedChanges = true;
            AttendanceDataGrid.Items.Refresh();
            UpdateTotals();
            UpdateSaveStatusIndicator();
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
            UpdateSaveStatusIndicator();
        }

        private async void SaveAttendance_Click(object sender, RoutedEventArgs e)
        {
            if (_attendanceService is null || _dialogService is null)
                return;

            if (_isSaving || _isLoadingAttendance)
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
            }
        }
    }
}
