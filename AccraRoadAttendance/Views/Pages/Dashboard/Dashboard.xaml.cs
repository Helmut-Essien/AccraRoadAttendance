using AccraRoadAttendance.Data;
using AccraRoadAttendance.Models;
using AccraRoadAttendance.Services;
using AccraRoadAttendance.Views.Pages.Members;
using AccraRoadAttendance.Views.Pages.Reports;
using Microsoft.EntityFrameworkCore;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace AccraRoadAttendance.Views.Pages.Dashboard
{
    public partial class Dashboard : UserControl, INotifyPropertyChanged
    {
        private readonly AttendanceDbContext _context;
        private readonly INavigationService _navigationService;
        private readonly IDialogService _dialogService;
        private static readonly CultureInfo Ghana = CultureInfo.GetCultureInfo("en-GH");
        private IReadOnlyList<AbsentMemberRow> _absentMemberRows = [];
        private bool _isExportingAbsentPdf;

        public Dashboard(
            AttendanceDbContext context,
            INavigationService navigationService,
            IDialogService dialogService)
        {
            InitializeComponent();
            _context = context;
            _navigationService = navigationService;
            _dialogService = dialogService;
            DataContext = this;
            AbsentMembersList.MouseLeftButtonUp += AbsentMembersList_OpenMember;
            AbsentMembersList.KeyDown += AbsentMembersList_KeyDown;
            Loaded += async (_, _) => await LoadDashboardDataAsync();
        }

        private async void Retry_Click(object sender, RoutedEventArgs e) => await LoadDashboardDataAsync();

        private async void DownloadAbsentPdf_Click(object sender, RoutedEventArgs e)
        {
            if (_isExportingAbsentPdf || _absentMemberRows.Count == 0)
                return;

            var saveFileDialog = new SaveFileDialog
            {
                Filter = "PDF files (*.pdf)|*.pdf",
                FileName = $"Absent_14_plus_days_{DateTime.Now:yyyyMMdd}.pdf",
                Title = "Save Absent 14+ Days report"
            };
            if (saveFileDialog.ShowDialog() != true)
                return;

            _isExportingAbsentPdf = true;
            DownloadAbsentPdfButton.IsEnabled = false;
            try
            {
                var rows = _absentMemberRows
                    .Select(r => new AbsenteeListReportRow
                    {
                        FullName = r.Name,
                        PhoneNumber = string.IsNullOrWhiteSpace(r.Member.PhoneNumber) ? "—" : r.Member.PhoneNumber,
                        Zone = r.Member.zone.HasValue ? r.Member.zone.Value.GetDisplayName() : "—",
                        Address = string.IsNullOrWhiteSpace(r.Member.Address) ? "—" : r.Member.Address,
                        LastAttendance = r.ExactLastAttended
                    })
                    .ToList();

                var generator = new ReportGenerator();
                generator.GenerateAbsentFourteenDaysReport(rows, DateTime.Now, saveFileDialog.FileName);
                await _dialogService.ShowSuccessAsync(
                    Window.GetWindow(this),
                    "PDF saved",
                    saveFileDialog.FileName);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
                await _dialogService.ShowErrorAsync(
                    Window.GetWindow(this),
                    "Download PDF",
                    "The Absent 14+ days report could not be saved.");
            }
            finally
            {
                _isExportingAbsentPdf = false;
                DownloadAbsentPdfButton.IsEnabled = _absentMemberRows.Count > 0;
            }
        }

        private async Task LoadDashboardDataAsync()
        {
            LoadingText.Visibility = Visibility.Visible;
            LoadErrorBanner.Visibility = Visibility.Collapsed;
            try
            {
                var activeMembers = await _context.Members.AsNoTracking().CountAsync(m => m.IsActive);
                var men = await _context.Members.AsNoTracking().CountAsync(m => m.IsActive && m.Sex == Member.Gender.Male);
                var women = await _context.Members.AsNoTracking().CountAsync(m => m.IsActive && m.Sex == Member.Gender.Female);
                ActiveMemberCount = activeMembers.ToString("N0");
                MenCount = men.ToString("N0");
                WomenCount = women.ToString("N0");
                UpdatedText = $"Active roll · updated {DateTime.Now:HH:mm}";

                var lastSunday = await _context.ChurchAttendanceSummaries
                    .AsNoTracking()
                    .Where(s => s.ServiceType == ServiceType.SundayService)
                    .OrderByDescending(s => s.SummaryDate)
                    .FirstOrDefaultAsync();
                if (lastSunday != null)
                {
                    LastSundayDate = lastSunday.SummaryDate.ToString("ddd, d MMM yyyy");
                    LastSundaySummary =
                        $"{lastSunday.TotalPresent:N0} present · {lastSunday.TotalMalePresent:N0} men · {lastSunday.TotalFemalePresent:N0} women · {lastSunday.OfferingAmount.ToString("C", Ghana)}";
                }
                else
                {
                    LastSundayDate = "No Sunday saved yet";
                    LastSundaySummary = "Totals appear after the first Sunday service is saved.";
                }

                var twoWeeksAgo = DateTime.Today.AddDays(-14);
                var absent = await _context.Members
                    .AsNoTracking()
                    .Where(m => m.IsActive)
                    .Select(m => new
                    {
                        Member = m,
                        LastAttendanceDate = _context.Attendances
                            .Where(a => a.MemberId == m.Id && a.Status == AttendanceStatus.Present)
                            .Max(a => (DateTime?)a.ServiceDate),
                        m.MembershipStartDate
                    })
                    .Where(m =>
                        (m.LastAttendanceDate.HasValue && m.LastAttendanceDate.Value < twoWeeksAgo) ||
                        (!m.LastAttendanceDate.HasValue && m.MembershipStartDate < twoWeeksAgo))
                    .ToListAsync();

                var rows = absent
                    .Select(m => new AbsentMemberRow(m.Member, m.LastAttendanceDate))
                    .OrderBy(m => m.Name)
                    .ToList();
                _absentMemberRows = rows;
                AbsentMembersList.ItemsSource = rows;
                AbsentMembersList.Visibility = rows.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
                AbsentEmptyState.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
                DownloadAbsentPdfButton.IsEnabled = rows.Count > 0;

                var recentSix = await _context.ChurchAttendanceSummaries
                    .AsNoTracking()
                    .Where(s => s.ServiceType == ServiceType.SundayService)
                    .OrderByDescending(s => s.SummaryDate)
                    .Take(6)
                    .ToListAsync();

                var lastSix = recentSix.OrderBy(s => s.SummaryDate).ToList();
                var maxCount = lastSix.Count == 0 ? 0 : lastSix.Max(s => s.TotalPresent);
                var scale = maxCount <= 0 ? 1 : 150.0 / maxCount;
                AttendanceBars = lastSix.Select(s => new AttendanceBarPoint
                {
                    Date = s.SummaryDate.ToString("d MMM"),
                    Count = s.TotalPresent.ToString("N0"),
                    BarHeight = Math.Max(4, s.TotalPresent * scale)
                }).ToList();
                ChartScaleLabel = lastSix.Count == 0 ? string.Empty : $"Highest {maxCount:N0}";
                ChartEmptyState.Visibility = AttendanceBars.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
                OnPropertyChanged(nameof(AttendanceBars));
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Dashboard load failed: {ex}");
                LoadErrorBanner.Visibility = Visibility.Visible;
            }
            finally
            {
                LoadingText.Visibility = Visibility.Collapsed;
            }
        }

        public IReadOnlyList<AttendanceBarPoint> AttendanceBars { get; private set; } = [];

        private string _updatedText = "Active roll";
        public string UpdatedText
        {
            get => _updatedText;
            private set { _updatedText = value; OnPropertyChanged(nameof(UpdatedText)); }
        }

        private string _activeMemberCount = "—";
        public string ActiveMemberCount
        {
            get => _activeMemberCount;
            private set { _activeMemberCount = value; OnPropertyChanged(nameof(ActiveMemberCount)); }
        }

        private string _menCount = "—";
        public string MenCount
        {
            get => _menCount;
            private set { _menCount = value; OnPropertyChanged(nameof(MenCount)); }
        }

        private string _womenCount = "—";
        public string WomenCount
        {
            get => _womenCount;
            private set { _womenCount = value; OnPropertyChanged(nameof(WomenCount)); }
        }

        private string _lastSundayDate = "—";
        public string LastSundayDate
        {
            get => _lastSundayDate;
            private set { _lastSundayDate = value; OnPropertyChanged(nameof(LastSundayDate)); }
        }

        private string _lastSundaySummary = string.Empty;
        public string LastSundaySummary
        {
            get => _lastSundaySummary;
            private set { _lastSundaySummary = value; OnPropertyChanged(nameof(LastSundaySummary)); }
        }

        private string _chartScaleLabel = string.Empty;
        public string ChartScaleLabel
        {
            get => _chartScaleLabel;
            private set { _chartScaleLabel = value; OnPropertyChanged(nameof(ChartScaleLabel)); }
        }

        private void AbsentMembersList_OpenMember(object sender, MouseButtonEventArgs e) => OpenSelectedAbsentee();

        private void AbsentMembersList_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
                OpenSelectedAbsentee();
        }

        private void OpenSelectedAbsentee()
        {
            if (AbsentMembersList.SelectedItem is AbsentMemberRow row)
                _navigationService.NavigateTo<MemberDetails>(row.Member);
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        private void OnPropertyChanged(string propertyName) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    public sealed class AttendanceBarPoint
    {
        public string Date { get; init; } = string.Empty;
        public string Count { get; init; } = string.Empty;
        public double BarHeight { get; init; }
    }

    public sealed class AbsentMemberRow
    {
        public AbsentMemberRow(Member member, DateTime? lastAttendance)
        {
            Member = member;
            Name = member.FullName;
            if (lastAttendance is null)
            {
                RelativeLastAttended = "Never";
                ExactLastAttended = "Never";
            }
            else
            {
                var days = (DateTime.Today - lastAttendance.Value.Date).Days;
                RelativeLastAttended = days <= 1 ? "1 day ago" : $"{days:N0} days ago";
                ExactLastAttended = lastAttendance.Value.ToString("d MMM yyyy");
            }
        }

        public Member Member { get; }
        public string Name { get; }
        public string RelativeLastAttended { get; }
        public string ExactLastAttended { get; }
    }
}
