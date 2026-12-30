using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using AccraRoadAttendance.Data;
using AccraRoadAttendance.Models;
using AccraRoadAttendance.Services;
using MaterialDesignThemes.Wpf;
using Microsoft.EntityFrameworkCore;
using Microsoft.Win32;

namespace AccraRoadAttendance.Views.Pages.Reports
{
    public partial class ReportsPage : UserControl
    {
        private readonly AttendanceDbContext _context;

        public ReportsPage(AttendanceDbContext context)
        {
            InitializeComponent();
            _context = context;
        }

        private DatePicker? _startDatePicker;
        private DatePicker? _endDatePicker;


        private void ReportTypeComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (ReportTypeComboBox.SelectedItem == null) return;

            // The grid data belongs to the previously selected report type/parameters;
            // clear it so Print/Export cannot run a different report over stale rows.
            ClearGeneratedReport();

            var selectedReport = (ReportTypeComboBox.SelectedItem as ComboBoxItem)?.Content.ToString();
            ParametersPanel.Children.Clear();

            // We'll use a Grid for better alignment
            var parametersGrid = new Grid
            {
                Margin = new Thickness(16) // outer margin around the entire grid
            };

            // Define columns (you can adjust widths as needed)
            parametersGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            parametersGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            parametersGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            parametersGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            // Common date labels/pickers
            var startDateLabel = new TextBlock
            {
                Text = "Start Date:",
                Margin = new Thickness(0, 0, 0, 4),
                FontSize = 14,
                FontWeight = FontWeights.Medium
            };
            _startDatePicker = new DatePicker
            {
                Name = "StartDatePicker",
                SelectedDate = DateTime.Today.AddMonths(-1),
                Margin = new Thickness(0, 0, 20, 0),
                // Swap to a different MD style here if you like:
                Style = (Style)Application.Current.FindResource("MaterialDesignOutlinedDatePicker")
            };
            HintAssist.SetHint(_startDatePicker, "Enter Date");

            var endDateLabel = new TextBlock
            {
                Text = "End Date:",
                Margin = new Thickness(0, 0, 0, 4),
                FontSize = 14,
                FontWeight = FontWeights.Medium
            };
            _endDatePicker = new DatePicker
            {
                Name = "EndDatePicker",
                SelectedDate = DateTime.Today,
                Margin = new Thickness(0, 0, 20, 0),
                // Swap to a different MD style here if you like:
                Style = (Style)Application.Current.FindResource("MaterialDesignOutlinedDatePicker")
            };
            HintAssist.SetHint(_endDatePicker, "Enter Date");

            switch (selectedReport)
            {
                case "Individual Attendance":
                    // Column 0: Member label + combo
                    var memberStack = new StackPanel { Margin = new Thickness(0, 0, 50, 0) };

                    var memberLabel = new TextBlock
                    {
                        Text = "Select Member:",
                        Margin = new Thickness(0, 0, 0, 4),
                        FontSize = 14,
                        FontWeight = FontWeights.Medium
                    };

                    // The search-enabled ComboBox
                    var memberComboBox = new ComboBox
                    {
                        Name = "MemberComboBox",
                        IsEditable = true,
                        IsTextSearchEnabled = false,
                        StaysOpenOnEdit = true,
                        // Increase the width so full names are visible
                        Width = 250,
                        Style = (Style)Application.Current.FindResource("MaterialDesignOutlinedComboBox")
                    };
                    HintAssist.SetHint(memberComboBox, "Select Member");

                    // Retrieve and filter members as before
                    var members = _context.Members.ToList();
                    var memberView = CollectionViewSource.GetDefaultView(members);
                    memberComboBox.ItemsSource = memberView;
                    memberComboBox.DisplayMemberPath = "FullName";

                    // Add text-changed handler for filtering
                    memberComboBox.AddHandler(TextBoxBase.TextChangedEvent, new TextChangedEventHandler((s2, e2) =>
                    {
                        string filter = memberComboBox.Text;
                        if (string.IsNullOrWhiteSpace(filter))
                        {
                            memberView.Filter = null;
                        }
                        else
                        {
                            memberView.Filter = o =>
                            {
                                var m = o as Member;
                                return m != null && m.FullName.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0;
                            };
                        }
                        memberView.Refresh();
                    }));

                    memberStack.Children.Add(memberLabel);
                    memberStack.Children.Add(memberComboBox);

                    // Place this stack in column 0
                    Grid.SetColumn(memberStack, 0);
                    parametersGrid.Children.Add(memberStack);

                    // Column 1: Start Date
                    var startStack = new StackPanel();
                    startStack.Children.Add(startDateLabel);
                    startStack.Children.Add(_startDatePicker);
                    Grid.SetColumn(startStack, 1);
                    parametersGrid.Children.Add(startStack);

                    // Column 2: End Date
                    var endStack = new StackPanel();
                    endStack.Children.Add(endDateLabel);
                    endStack.Children.Add(_endDatePicker);
                    Grid.SetColumn(endStack, 2);
                    parametersGrid.Children.Add(endStack);

                    break;

                case "Church Attendance Summary":
                case "Service Type Report":
                case "Demographic Report":
                case "Offering Report":
                case "Visitor and Newcomer Report":
                    // We only need Start/End Date columns for these
                    var startStack2 = new StackPanel { Margin = new Thickness(0, 0, 50, 0) };
                    startStack2.Children.Add(startDateLabel);
                    startStack2.Children.Add(_startDatePicker);
                    Grid.SetColumn(startStack2, 0);
                    parametersGrid.Children.Add(startStack2);

                    var endStack2 = new StackPanel();
                    endStack2.Children.Add(endDateLabel);
                    endStack2.Children.Add(_endDatePicker);
                    Grid.SetColumn(endStack2, 1);
                    parametersGrid.Children.Add(endStack2);

                    if (selectedReport == "Service Type Report")
                    {
                        // Additional service type selection in column 2
                        var serviceTypeStack = new StackPanel();
                        var serviceTypeLabel = new TextBlock
                        {
                            Text = "Service Type:",
                            Margin = new Thickness(0, 0, 0, 4),
                            FontSize = 14,
                            FontWeight = FontWeights.Medium
                        };
                        var serviceTypeComboBox = new ComboBox
                        {
                            Name = "ServiceTypeComboBox",
                            Style = (Style)Application.Current.FindResource("MaterialDesignOutlinedComboBox"),
                            DisplayMemberPath = "DisplayName", // Show friendly names
                            SelectedValuePath = "Value", // Store the enum value
                            ItemsSource = Enum.GetValues(typeof(ServiceType))
                             .Cast<ServiceType>()
                             .Select(st => new
                                 {
                                    Value = st,
                                    DisplayName = st.GetDisplayName() // Use your extension method
                                  })
                                .ToList(),
                            Width = 200
                        };
                        HintAssist.SetHint(serviceTypeComboBox, "Select Service Type");
                        serviceTypeStack.Children.Add(serviceTypeLabel);
                        serviceTypeStack.Children.Add(serviceTypeComboBox);
                        Grid.SetColumn(serviceTypeStack, 2);
                        parametersGrid.Children.Add(serviceTypeStack);
                    }
                    break;

                case "Absentee Report":
                    // Column 0: Threshold
                    var thresholdStack = new StackPanel { Margin = new Thickness(0, 0, 50, 0) };
                    var thresholdLabel = new TextBlock
                    {
                        Text = "Absent Threshold (%):",
                        Margin = new Thickness(0, 0, 0, 4),
                        FontSize = 14,
                        FontWeight = FontWeights.Medium
                    };
                    var thresholdTextBox = new TextBox
                    {
                        Name = "ThresholdTextBox",
                        Text = "50",
                        Width = 60,
                        Style = (Style)Application.Current.FindResource("MaterialDesignTextBox")
                    };
                    HintAssist.SetHint(thresholdTextBox, "Absent Threshold (%)");

                    thresholdStack.Children.Add(thresholdLabel);
                    thresholdStack.Children.Add(thresholdTextBox);
                    Grid.SetColumn(thresholdStack, 0);
                    parametersGrid.Children.Add(thresholdStack);

                    // Column 1: Start date
                    var startStack3 = new StackPanel { Margin = new Thickness(0, 0, 50, 0) };
                    startStack3.Children.Add(startDateLabel);
                    startStack3.Children.Add(_startDatePicker);
                    Grid.SetColumn(startStack3, 1);
                    parametersGrid.Children.Add(startStack3);

                    // Column 2: End date
                    var endStack3 = new StackPanel { Margin = new Thickness(0, 0, 50, 0) };
                    endStack3.Children.Add(endDateLabel);
                    endStack3.Children.Add(_endDatePicker);
                    Grid.SetColumn(endStack3, 2);
                    parametersGrid.Children.Add(endStack3);

                    // Column 3: Optional service type filter
                    var absenteeServiceTypeStack = new StackPanel();
                    var absenteeServiceTypeLabel = new TextBlock
                    {
                        Text = "Service Type:",
                        Margin = new Thickness(0, 0, 0, 4),
                        FontSize = 14,
                        FontWeight = FontWeights.Medium
                    };
                    var absenteeServiceTypeComboBox = new ComboBox
                    {
                        Name = "AbsenteeServiceTypeComboBox",
                        Width = 200,
                        Style = (Style)Application.Current.FindResource("MaterialDesignOutlinedComboBox"),
                        DisplayMemberPath = "DisplayName",
                        SelectedValuePath = "Value",
                        ItemsSource = BuildServiceTypeFilterOptions(),
                        SelectedIndex = 0
                    };
                    HintAssist.SetHint(absenteeServiceTypeComboBox, "Service type");
                    absenteeServiceTypeStack.Children.Add(absenteeServiceTypeLabel);
                    absenteeServiceTypeStack.Children.Add(absenteeServiceTypeComboBox);
                    Grid.SetColumn(absenteeServiceTypeStack, 3);
                    parametersGrid.Children.Add(absenteeServiceTypeStack);
                    break;
            }

            // Finally, add the parametersGrid to your panel
            ParametersPanel.Children.Add(parametersGrid);
        }






        //private void ReportTypeComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        //{
        //    if (ReportTypeComboBox.SelectedItem == null) return;

        //    var selectedReport = (ReportTypeComboBox.SelectedItem as ComboBoxItem)?.Content.ToString();
        //    ParametersPanel.Children.Clear();

        //    // Common parameters
        //    var startDateLabel = new TextBlock { Text = "Start Date:", Margin = new Thickness(0, 0, 10, 0) };
        //    var startDatePicker = new DatePicker { Name = "StartDatePicker", SelectedDate = DateTime.Today.AddMonths(-1) };
        //    var endDateLabel = new TextBlock { Text = "End Date:", Margin = new Thickness(20, 0, 10, 0) };
        //    var endDatePicker = new DatePicker { Name = "EndDatePicker", SelectedDate = DateTime.Today };

        //    switch (selectedReport)
        //    {
        //        case "Individual Attendance":
        //            var memberLabel = new TextBlock { Text = "Select Member:", Margin = new Thickness(0, 0, 10, 0) };
        //            var memberComboBox = new ComboBox { Name = "MemberComboBox", ItemsSource = _context.Members.ToList(), DisplayMemberPath = "FullName" };
        //            ParametersPanel.Children.Add(memberLabel);
        //            ParametersPanel.Children.Add(memberComboBox);
        //            ParametersPanel.Children.Add(startDateLabel);
        //            ParametersPanel.Children.Add(startDatePicker);
        //            ParametersPanel.Children.Add(endDateLabel);
        //            ParametersPanel.Children.Add(endDatePicker);
        //            break;

        //        case "Church Attendance Summary":
        //        case "Service Type Report":
        //        case "Demographic Report":
        //        case "Offering Report":
        //        case "Visitor and Newcomer Report":
        //            ParametersPanel.Children.Add(startDateLabel);
        //            ParametersPanel.Children.Add(startDatePicker);
        //            ParametersPanel.Children.Add(endDateLabel);
        //            ParametersPanel.Children.Add(endDatePicker);
        //            if (selectedReport == "Service Type Report")
        //            {
        //                var serviceTypeLabel = new TextBlock { Text = "Service Type:", Margin = new Thickness(20, 0, 10, 0) };
        //                var serviceTypeComboBox = new ComboBox { Name = "ServiceTypeComboBox", ItemsSource = Enum.GetValues(typeof(ServiceType)) };
        //                ParametersPanel.Children.Add(serviceTypeLabel);
        //                ParametersPanel.Children.Add(serviceTypeComboBox);
        //            }
        //            break;

        //        case "Absentee Report":
        //            var thresholdLabel = new TextBlock { Text = "Absent Threshold (%):", Margin = new Thickness(0, 0, 10, 0) };
        //            var thresholdTextBox = new TextBox { Name = "ThresholdTextBox", Text = "50", Width = 50 };
        //            ParametersPanel.Children.Add(thresholdLabel);
        //            ParametersPanel.Children.Add(thresholdTextBox);
        //            ParametersPanel.Children.Add(startDateLabel);
        //            ParametersPanel.Children.Add(startDatePicker);
        //            ParametersPanel.Children.Add(endDateLabel);
        //            ParametersPanel.Children.Add(endDatePicker);
        //            break;
        //    }
        //}

        private Member? _selectedMemberForReport;
        private DateTime? _generatedStartDate;
        private DateTime? _generatedEndDate;
        private string? _generatedReportType;

        private void ClearGeneratedReport()
        {
            if (ReportDataGrid != null)
                ReportDataGrid.ItemsSource = null;
            _selectedMemberForReport = null;
            _generatedStartDate = null;
            _generatedEndDate = null;
            _generatedReportType = null;
        }

        private void GenerateReport_Click(object sender, RoutedEventArgs e)
        {
            // Never leave a previous report on screen if this generation attempt fails validation.
            ClearGeneratedReport();

            // Use the stored DatePicker references.
            if (_startDatePicker == null || _endDatePicker == null)
            {
                MessageBox.Show("Date pickers not found.", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            if (!_startDatePicker.SelectedDate.HasValue || !_endDatePicker.SelectedDate.HasValue)
            {
                MessageBox.Show("Please specify a valid date range.", "Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var startDate = _startDatePicker.SelectedDate.Value;
            var endDate = _endDatePicker.SelectedDate.Value;
            if (endDate.Date < startDate.Date)
            {
                MessageBox.Show("End date cannot be earlier than start date.", "Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var selectedReport = (ReportTypeComboBox.SelectedItem as ComboBoxItem)?.Content.ToString();
            if (string.IsNullOrEmpty(selectedReport))
            {
                MessageBox.Show("Please select a report type.", "Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            try
            {
                switch (selectedReport)
                {
                    case "Individual Attendance":
                        // Retrieve the Member ComboBox from the grid.
                        var memberComboBox = ParametersPanel.Children
                            .OfType<Grid>()
                            .SelectMany(g => g.Children.OfType<StackPanel>())
                            .SelectMany(sp => sp.Children.OfType<ComboBox>())
                            .FirstOrDefault(c => c.Name == "MemberComboBox");

                        if (memberComboBox == null || memberComboBox.SelectedItem == null)
                        {
                            MessageBox.Show("Please select a member.", "Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                            return;
                        }

                        var selectedMember = memberComboBox.SelectedItem as Member;
                        if (selectedMember is null)
                        {
                            MessageBox.Show("Please select a member.", "Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                            return;
                        }
                        _selectedMemberForReport = selectedMember;
                        var individualRecords = _context.Attendances
                         .Where(a => a.MemberId == selectedMember.Id &&
                                 a.ServiceDate >= startDate &&
                                 a.ServiceDate <= endDate)
                         .Select(a => new
                             {
                                 a.ServiceDate,
                                 ServiceType = a.ServiceType.GetDisplayName(), // Convert here
                                 a.Status,
                                 a.Notes
                             })
                         .OrderBy(a => a.ServiceDate)
                         .ToList();
                        ReportDataGrid.ItemsSource = individualRecords;
                        break;

                    case "Church Attendance Summary":
                        var summaryRows = _context.ChurchAttendanceSummaries
                            .AsNoTracking()
                            .Where(s => s.SummaryDate >= startDate && s.SummaryDate <= endDate)
                            .OrderBy(s => s.SummaryDate)
                            .Select(s => new
                            {
                                s.SummaryDate,
                                s.ServiceType,
                                s.TotalPresent,
                                s.TotalMalePresent,
                                s.TotalFemalePresent,
                                s.Visitors,
                                s.Children,
                                s.OfferingAmount,
                                s.RecordedByUserId,
                                s.LastModifiedByUserId
                            })
                            .ToList();

                        var auditUserIds = summaryRows
                            .SelectMany(s => new[] { s.RecordedByUserId, s.LastModifiedByUserId })
                            .Where(id => !string.IsNullOrWhiteSpace(id))
                            .Select(id => id!)
                            .Distinct()
                            .ToList();
                        var auditEmails = _context.Users
                            .AsNoTracking()
                            .Where(u => auditUserIds.Contains(u.Id))
                            .Select(u => new { u.Id, u.Email })
                            .ToDictionary(u => u.Id, u => u.Email ?? string.Empty);

                        var summaries = summaryRows
                            .Select(s => new
                            {
                                s.SummaryDate,
                                ServiceType = s.ServiceType.GetDisplayName(), // Convert to display name
                                s.TotalPresent,
                                s.TotalMalePresent,
                                s.TotalFemalePresent,
                                s.Visitors,
                                s.Children,
                                s.OfferingAmount,
                                RecordedByEmail = ResolveAuditEmail(auditEmails, s.RecordedByUserId),
                                LastModifiedByEmail = ResolveAuditEmail(auditEmails, s.LastModifiedByUserId)
                            })
                            .ToList();
                        ReportDataGrid.ItemsSource = summaries;
                        break;

                    case "Service Type Report":
                        var serviceTypeComboBox = ParametersPanel.Children
                            .OfType<Grid>()
                            .SelectMany(g => g.Children.OfType<StackPanel>())
                            .SelectMany(sp => sp.Children.OfType<ComboBox>())
                            .FirstOrDefault(c => c.Name == "ServiceTypeComboBox");

                        // Get the selected value directly from the anonymous object
                        var selectedItem = serviceTypeComboBox?.SelectedItem as dynamic;
                        ServiceType? selectedServiceType = selectedItem?.Value;
                        if (!selectedServiceType.HasValue)
                        {
                            MessageBox.Show("Please select a service type.", "Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                            return;
                        }

                        var serviceRecords = _context.ChurchAttendanceSummaries
                            .Where(s => s.SummaryDate >= startDate && s.SummaryDate <= endDate &&
                                        s.ServiceType == selectedServiceType.Value)
                            .Select(s => new
                            {
                                s.SummaryDate,
                                ServiceType = s.ServiceType.GetDisplayName(), // Convert to display name
                                MalePresent = s.TotalMalePresent,
                                FemalePresent = s.TotalFemalePresent,
                                MembersPresent = s.TotalMalePresent + s.TotalFemalePresent,
                                s.Children,
                                s.Visitors,
                                TotalAttendance = s.TotalMalePresent + s.TotalFemalePresent + s.Children + s.Visitors
                            })
                            .OrderBy(s => s.SummaryDate)
                            .ToList();

                        if (serviceRecords.Count == 0)
                        {
                            MessageBox.Show("No records found for the selected service type and date range.",
                                "Info", MessageBoxButton.OK, MessageBoxImage.Information);
                        }
                        ReportDataGrid.ItemsSource = serviceRecords;
                        break;

                    case "Demographic Report":
                        var demographicRecords = _context.Attendances
                            .Where(a => a.ServiceDate >= startDate && a.ServiceDate <= endDate && a.Status == AttendanceStatus.Present)
                            .Select(a => new { a.MemberId, a.Member.Sex })
                            .Distinct()
                            .GroupBy(a => a.Sex)
                            .Select(g => new
                            {
                                Gender = g.Key,
                                UniqueMembers = g.Count()
                            })
                            .ToList();
                        ReportDataGrid.ItemsSource = demographicRecords;
                        break;

                    case "Offering Report":
                        var offeringRecords = _context.ChurchAttendanceSummaries
                            .Where(s => s.SummaryDate >= startDate && s.SummaryDate <= endDate)
                            .OrderBy(s => s.SummaryDate)
                            .Select(s => new
                            {
                                Date = s.SummaryDate.ToString("dd/MM/yyyy"),
                                Service = s.ServiceType.GetDisplayName(),
                                OfferingAmount = s.OfferingAmount
                            })
                            .ToList();
                        if (offeringRecords.Count > 0)
                        {
                            offeringRecords.Add(new
                            {
                                Date = string.Empty,
                                Service = "Period total",
                                OfferingAmount = offeringRecords.Sum(r => r.OfferingAmount)
                            });
                        }
                        ReportDataGrid.ItemsSource = offeringRecords;
                        break;

                    case "Visitor and Newcomer Report":
                        var visitorRecords = _context.ChurchAttendanceSummaries
                            .Where(s => s.SummaryDate >= startDate && s.SummaryDate <= endDate)
                            .OrderBy(s => s.SummaryDate)
                            .Select(s => new
                            {
                                RecordType = "Visitors",
                                Date = s.SummaryDate.ToString("dd/MM/yyyy"),
                                NameOrService = s.ServiceType.GetDisplayName(),
                                Detail = s.Visitors.ToString()
                            })
                            .ToList();
                        var newcomerRecords = _context.Members
                            .Where(m => m.MembershipStartDate.Date >= startDate.Date && m.MembershipStartDate.Date <= endDate.Date)
                            .OrderBy(m => m.MembershipStartDate)
                            .AsEnumerable()
                            .Select(m => new
                            {
                                RecordType = "Newcomer",
                                Date = m.MembershipStartDate.ToString("dd/MM/yyyy"),
                                NameOrService = m.FullName,
                                Detail = m.PhoneNumber ?? string.Empty
                            })
                            .ToList();
                        ReportDataGrid.ItemsSource = visitorRecords.Concat(newcomerRecords).ToList();
                        break;

                    case "Absentee Report":
                        var thresholdTextBox = ParametersPanel.Children
                            .OfType<Grid>()
                            .SelectMany(g => g.Children.OfType<StackPanel>())
                            .SelectMany(sp => sp.Children.OfType<TextBox>())
                            .FirstOrDefault(t => t.Name == "ThresholdTextBox");
                        if (!double.TryParse(thresholdTextBox?.Text, out double threshold) || !double.IsFinite(threshold) || threshold < 0 || threshold > 100)
                        {
                            MessageBox.Show("Please enter a valid threshold percentage (0-100).", "Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                            return;
                        }

                        var absenteeServiceTypeCombo = ParametersPanel.Children
                            .OfType<Grid>()
                            .SelectMany(g => g.Children.OfType<StackPanel>())
                            .SelectMany(sp => sp.Children.OfType<ComboBox>())
                            .FirstOrDefault(c => c.Name == "AbsenteeServiceTypeComboBox");
                        ServiceType? absenteeServiceTypeFilter =
                            (absenteeServiceTypeCombo?.SelectedItem as ServiceTypeFilterOption)?.Value;

                        var rangeStart = startDate.Date;
                        var rangeEnd = endDate.Date;

                        var servicesQuery = _context.ChurchAttendanceSummaries
                            .AsNoTracking()
                            .Where(s => s.SummaryDate >= rangeStart && s.SummaryDate <= rangeEnd);
                        if (absenteeServiceTypeFilter.HasValue)
                            servicesQuery = servicesQuery.Where(s => s.ServiceType == absenteeServiceTypeFilter.Value);

                        var servicesInScope = servicesQuery
                            .Select(s => new { s.SummaryDate, s.ServiceType })
                            .ToList()
                            .Select(s => new AbsenteeServiceInstance(s.SummaryDate, s.ServiceType))
                            .ToList();

                        if (servicesInScope.Count == 0)
                        {
                            ReportDataGrid.ItemsSource = new List<AbsenteeReportRow>();
                            MessageBox.Show(
                                "No services found in the selected date range" +
                                (absenteeServiceTypeFilter.HasValue ? " for the selected service type." : "."),
                                "Info", MessageBoxButton.OK, MessageBoxImage.Information);
                            break;
                        }

                        var memberInfos = _context.Members
                            .AsNoTracking()
                            .Where(m => m.IsActive)
                            .Select(m => new { m.Id, m.FirstName, m.OtherNames, m.LastName, m.MembershipStartDate, m.IsActive })
                            .ToList()
                            .Select(m => new AbsenteeMemberInfo(
                                m.Id,
                                $"{m.FirstName} {m.OtherNames} {m.LastName}".Trim(),
                                m.MembershipStartDate,
                                m.IsActive))
                            .ToList();

                        var attendanceQuery = _context.Attendances
                            .AsNoTracking()
                            .Where(a => a.ServiceDate >= rangeStart && a.ServiceDate <= rangeEnd && a.MemberId != null);
                        if (absenteeServiceTypeFilter.HasValue)
                            attendanceQuery = attendanceQuery.Where(a => a.ServiceType == absenteeServiceTypeFilter.Value);

                        var attendanceFacts = attendanceQuery
                            .Select(a => new { a.MemberId, a.ServiceDate, a.ServiceType, a.Status })
                            .ToList()
                            .Select(a => new AbsenteeAttendanceFact(a.MemberId!, a.ServiceDate, a.ServiceType, a.Status))
                            .ToList();

                        var absenteeRecords = AbsenteeReportCalculator.Calculate(
                            servicesInScope,
                            memberInfos,
                            attendanceFacts,
                            threshold);

                        ReportDataGrid.ItemsSource = absenteeRecords;
                        break;
                }

                _generatedStartDate = startDate;
                _generatedEndDate = endDate;
                _generatedReportType = selectedReport;
            }
            catch (Exception ex)
            {
                ClearGeneratedReport();
                MessageBox.Show($"Error generating report: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
        private void PrintToPdf_Click(object sender, RoutedEventArgs e)
        {
            // Check if there is data to print
            if (ReportDataGrid.ItemsSource == null ||
                _generatedReportType is not string selectedReport ||
                string.IsNullOrEmpty(selectedReport) ||
                _generatedStartDate is not DateTime startDate ||
                _generatedEndDate is not DateTime endDate)
            {
                MessageBox.Show("No report data to print. Please generate a report first.", "Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            var reportData = ReportDataGrid.ItemsSource.Cast<object>().ToList();

            string? memberName = null;
            if (selectedReport == "Individual Attendance")
            {
                memberName = _selectedMemberForReport?.FullName;
            }


            // Open a save file dialog for the user to choose the PDF location
            var saveFileDialog = new SaveFileDialog
            {
                Filter = "PDF files (*.pdf)|*.pdf",
                FileName = $"{selectedReport.Replace(" ", "_")}_{DateTime.Now:yyyyMMdd}.pdf"
            };
            if (saveFileDialog.ShowDialog() == true)
            {
                var generator = new ReportGenerator();
                generator.GenerateReport(selectedReport, reportData, startDate, endDate, saveFileDialog.FileName, memberName);
                MessageBox.Show($"Report saved to {saveFileDialog.FileName}", "Success", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        private void ExportToExcel_Click(object sender, RoutedEventArgs e)
        {
            if (ReportDataGrid.ItemsSource == null)
            {
                MessageBox.Show("No report data to export. Please generate a report first.", "Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var selectedReport = _generatedReportType ?? (ReportTypeComboBox.SelectedItem as ComboBoxItem)?.Content.ToString() ?? "Report";
            var saveFileDialog = new SaveFileDialog
            {
                Filter = "Excel files (*.xlsx)|*.xlsx",
                FileName = $"{selectedReport.Replace(" ", "_")}_{DateTime.Now:yyyyMMdd}.xlsx"
            };

            if (saveFileDialog.ShowDialog() != true)
                return;

            try
            {
                var rows = ReportDataGrid.ItemsSource.Cast<object>().ToList();
                using var workbook = new ClosedXML.Excel.XLWorkbook();
                var worksheet = workbook.Worksheets.Add("Report");
                if (rows.Count == 0)
                {
                    worksheet.Cell(1, 1).Value = "No records";
                }
                else
                {
                    var properties = rows[0].GetType().GetProperties();
                    for (int column = 0; column < properties.Length; column++)
                        worksheet.Cell(1, column + 1).Value = properties[column].Name;

                    for (int rowIndex = 0; rowIndex < rows.Count; rowIndex++)
                    {
                        for (int column = 0; column < properties.Length; column++)
                        {
                            var value = properties[column].GetValue(rows[rowIndex]);
                            worksheet.Cell(rowIndex + 2, column + 1).Value = ToExcelText(value);
                        }
                    }
                    worksheet.Columns().AdjustToContents();
                }

                workbook.SaveAs(saveFileDialog.FileName);
                MessageBox.Show($"Report saved to {saveFileDialog.FileName}", "Success", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error exporting report: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private static string ToExcelText(object? value)
        {
            var text = value?.ToString() ?? string.Empty;
            if (text.Length > 0 && text[0] is '=' or '+' or '-' or '@' or '\t' or '\r')
                return "'" + text;
            return text;
        }

        private static string? ResolveAuditEmail(Dictionary<string, string> emailsById, string? userId)
        {
            if (string.IsNullOrWhiteSpace(userId))
                return null;
            return emailsById.TryGetValue(userId, out var email) && !string.IsNullOrWhiteSpace(email)
                ? email
                : userId;
        }

        private static List<ServiceTypeFilterOption> BuildServiceTypeFilterOptions()
        {
            var options = new List<ServiceTypeFilterOption>
            {
                new(null, "All services")
            };
            options.AddRange(Enum.GetValues(typeof(ServiceType))
                .Cast<ServiceType>()
                .Select(st => new ServiceTypeFilterOption(st, st.GetDisplayName())));
            return options;
        }

        private sealed record ServiceTypeFilterOption(ServiceType? Value, string DisplayName);

        private void PrintLetterhead_Click(object sender, RoutedEventArgs e)
        {
            // Open a save file dialog for the user to choose the PDF location
            var saveFileDialog = new SaveFileDialog
            {
                Filter = "PDF files (*.pdf)|*.pdf",
                FileName = $"Letterhead_{DateTime.Now:yyyyMMdd}.pdf"
            };

            if (saveFileDialog.ShowDialog() == true)
            {
                try
                {
                    var generator = new ReportGenerator();
                    generator.GenerateLetterheadOnly(saveFileDialog.FileName);
                    MessageBox.Show($"Letterhead saved to {saveFileDialog.FileName}", "Success", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Error generating letterhead: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }
    }

}