using AccraRoadAttendance.Data;
using AccraRoadAttendance.Models;
using AccraRoadAttendance.Services;
using AccraRoadAttendance.Views.Pages.Members;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Navigation;
using System.Windows.Threading;

namespace AccraRoadAttendance.Views.Pages.Dashboard
{
    public partial class Dashboard : UserControl, INotifyPropertyChanged
    {
        private readonly AttendanceDbContext _context;
        private readonly INavigationService _navigationService;

        public Dashboard(AttendanceDbContext context, INavigationService navigationService)
        {
            InitializeComponent();
            _context = context;
            _navigationService = navigationService;
            DataContext = this;
            LoadDashboardData();
        }

        private void LoadDashboardData()
        {
            try
            {
                // Load total members
                var totalMembers = _context.Members.Count();
                // Load total men and women
                var totalMen = _context.Members.Count(m => m.Sex == Member.Gender.Male);
                var totalWomen = _context.Members.Count(m => m.Sex == Member.Gender.Female);

                // Initialize display values
                DisplayTotalMembers = 0;
                DisplayMen = 0;
                DisplayWomen = 0;

                // Start animation
                int steps = 50;
                int duration = 100; // 1 second
                int stepTime = duration / steps; // 20ms
                int currentStep = 0;

                var timer = new DispatcherTimer();
                timer.Interval = TimeSpan.FromMilliseconds(stepTime);
                timer.Tick += (s, e) =>
                {
                    currentStep++;
                    if (currentStep <= steps)
                    {
                        double progress = (double)currentStep / steps;
                        DisplayTotalMembers = (int)(progress * totalMembers);
                        DisplayMen = (int)(progress * totalMen);
                        DisplayWomen = (int)(progress * totalWomen);
                    }
                    else
                    {
                        // Ensure final values are exact
                        DisplayTotalMembers = totalMembers;
                        DisplayMen = totalMen;
                        DisplayWomen = totalWomen;
                        timer.Stop();
                    }
                };
                timer.Start();

                // Load last Sunday attendance
                var lastSundaySummary = _context.ChurchAttendanceSummaries
                    .Where(s => s.ServiceType == ServiceType.SundayService)
                    .OrderByDescending(s => s.SummaryDate)
                    .FirstOrDefault();
                if (lastSundaySummary != null)
                {
                    LastSundayDate = lastSundaySummary.SummaryDate.ToShortDateString();
                    LastSundayMen = lastSundaySummary.TotalMalePresent.ToString();
                    LastSundayWomen = lastSundaySummary.TotalFemalePresent.ToString();
                    LastSundayTotal = lastSundaySummary.TotalPresent.ToString();
                    //LastSundayOffering = lastSundaySummary.OfferingAmount.ToString("C");
                    // Format with Ghanaian Cedi(₵) using en-GH culture
                    LastSundayOffering = lastSundaySummary.OfferingAmount.ToString("C", CultureInfo.GetCultureInfo("en-GH"));
                }
                else
                {
                    LastSundayDate = "N/A";
                    LastSundayMen = "0";
                    LastSundayWomen = "0";
                    LastSundayTotal = "0";
                    LastSundayOffering = 0m.ToString("C", CultureInfo.GetCultureInfo("en-GH"));
                }

                // Load absent members (2+ weeks). New members are excluded until they have been
                // on the roll for two weeks, and last-attended stays empty when they have never been present.
                var twoWeeksAgo = DateTime.Today.AddDays(-14);
                var absentMembers = _context.Members
                    .Where(m => m.IsActive)
                    .Select(m => new
                    {
                        Member = m,
                        LastAttendanceDate = _context.Attendances
                            .Where(a => a.MemberId == m.Id && a.Status == AttendanceStatus.Present)
                            .Max(a => (DateTime?)a.ServiceDate),
                        MembershipStartDate = m.MembershipStartDate
                    })
                    .Where(m =>
                        (m.LastAttendanceDate.HasValue && m.LastAttendanceDate.Value < twoWeeksAgo) ||
                        (!m.LastAttendanceDate.HasValue && m.MembershipStartDate < twoWeeksAgo))
                    .ToList();
                AbsentMembersList.ItemsSource = absentMembers;

                // Load attendance trends for the past six Sundays

                // 1) Pull down just the latest six, ordered descending
                var recentSix = _context.ChurchAttendanceSummaries
                    .Where(s => s.ServiceType == ServiceType.SundayService)
                    .OrderByDescending(s => s.SummaryDate)
                    .Take(6)
                    .ToList();   // <-- execute the SQL here

                // 2) Now reorder ascending in memory
                var lastSixSundays = recentSix
                    .OrderBy(s => s.SummaryDate)
                    .ToList();

                //var lastSixSundays = _context.ChurchAttendanceSummaries
                //    .Where(s => s.ServiceType == ServiceType.SundayService)
                //    .OrderByDescending(s => s.SummaryDate)
                //    .Take(6)
                //    .OrderBy(s => s.SummaryDate)
                //    .ToList();

                var dates = lastSixSundays.Select(s => s.SummaryDate.ToString("dd/MM/yyyy")).ToArray();
                var counts = lastSixSundays.Select(s => (double)s.TotalPresent).ToArray();

                var maxCount = counts.DefaultIfEmpty(0).Max();
                var scale = maxCount <= 0 ? 1 : 220.0 / maxCount;
                AttendanceBars = dates.Zip(counts, (date, count) => new AttendanceBarPoint
                {
                    Date = date,
                    Count = count.ToString("N0"),
                    BarHeight = Math.Max(4, count * scale)
                }).ToList();
                OnPropertyChanged(nameof(AttendanceBars));
            }
            catch (Exception ex)
            {
                // Basic error handling - you might want to log this or show a message to the user
                Console.WriteLine($"Error loading dashboard data: {ex.Message}");
            }
        }

        public IReadOnlyList<AttendanceBarPoint> AttendanceBars { get; private set; } = [];

        private string _lastSundayDate = "N/A";
        public string LastSundayDate
        {
            get => _lastSundayDate;
            set { _lastSundayDate = value; OnPropertyChanged(nameof(LastSundayDate)); }
        }

        private string _lastSundayMen = "0";
        public string LastSundayMen
        {
            get => _lastSundayMen;
            set { _lastSundayMen = value; OnPropertyChanged(nameof(LastSundayMen)); }
        }

        private string _lastSundayWomen = "0";
        public string LastSundayWomen
        {
            get => _lastSundayWomen;
            set { _lastSundayWomen = value; OnPropertyChanged(nameof(LastSundayWomen)); }
        }

        private string _lastSundayTotal = "0";
        public string LastSundayTotal
        {
            get => _lastSundayTotal;
            set { _lastSundayTotal = value; OnPropertyChanged(nameof(LastSundayTotal)); }
        }

        private string _lastSundayOffering = string.Empty;
        public string LastSundayOffering
        {
            get => _lastSundayOffering;
            set { _lastSundayOffering = value; OnPropertyChanged(nameof(LastSundayOffering)); }
        }

        // Displayed values for animation
        private int _displayTotalMembers;
        public int DisplayTotalMembers
        {
            get => _displayTotalMembers;
            set
            {
                _displayTotalMembers = value;
                OnPropertyChanged(nameof(DisplayTotalMembers));
            }
        }

        private int _displayMen;
        public int DisplayMen
        {
            get => _displayMen;
            set
            {
                _displayMen = value;
                OnPropertyChanged(nameof(DisplayMen));
            }
        }

        private int _displayWomen;
        public int DisplayWomen
        {
            get => _displayWomen;
            set
            {
                _displayWomen = value;
                OnPropertyChanged(nameof(DisplayWomen));
            }
        }

        private void NavigateToMemberDetails_Click(object sender, RoutedEventArgs e)
        {
            var button = sender as Button;
            var memberWrapper = button?.CommandParameter as dynamic;
            if (memberWrapper?.Member is Member member)
            {
                _navigationService.NavigateTo<MemberDetails>(member);
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        protected void OnPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }

    public sealed class AttendanceBarPoint
    {
        public string Date { get; init; } = string.Empty;
        public string Count { get; init; } = string.Empty;
        public double BarHeight { get; init; }
    }
}
