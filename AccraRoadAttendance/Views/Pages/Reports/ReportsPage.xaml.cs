using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using AccraRoadAttendance.Data;
using AccraRoadAttendance.Models;
using AccraRoadAttendance.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Win32;

namespace AccraRoadAttendance.Views.Pages.Reports
{
    public partial class ReportsPage : UserControl
    {
        private const string IndividualReport = "Individual attendance";
        private const string ChurchSummaryReport = "Church attendance summary";
        private const string ServiceTypeReport = "Service type report";
        private const string DemographicReport = "Demographic report";
        private const string OfferingReport = "Offering report";
        private const string VisitorReport = "Visitor and newcomer report";
        private const string AbsenteeReport = "Absentee report";

        private static readonly CultureInfo DisplayCulture = CultureInfo.GetCultureInfo("en-GH");

        private readonly AttendanceDbContext _context;
        private readonly IDialogService _dialogService;
        private ICollectionView? _memberView;
        private bool _parametersReady;
        private bool _suppressParameterReset;
        private bool _filteringMembers;

        private Member? _selectedMemberForReport;
        private DateTime? _generatedStartDate;
        private DateTime? _generatedEndDate;
        private string? _generatedReportType;

        public ReportsPage(AttendanceDbContext context, IDialogService dialogService)
        {
            InitializeComponent();
            _context = context;
            _dialogService = dialogService;

            ServiceTypeComboBox.ItemsSource = Enum.GetValues(typeof(ServiceType))
                .Cast<ServiceType>()
                .Select(st => new { Value = st, DisplayName = st.GetDisplayName() })
                .ToList();

            AbsenteeServiceTypeComboBox.ItemsSource = BuildServiceTypeFilterOptions();
            AbsenteeServiceTypeComboBox.SelectedIndex = 0;
            StartDatePicker.SelectedDate = DateTime.Today.AddMonths(-1);
            EndDatePicker.SelectedDate = DateTime.Today;

            MemberComboBox.AddHandler(TextBoxBase.TextChangedEvent, new TextChangedEventHandler(MemberComboBox_TextChanged));
            _parametersReady = true;
            UpdateResultChrome();
        }

        private async void ReportTypeComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_parametersReady || ReportTypeComboBox.SelectedItem == null)
                return;

            var selectedReport = (ReportTypeComboBox.SelectedItem as ComboBoxItem)?.Content?.ToString();
            _suppressParameterReset = true;
            try
            {
                // The grid data belongs to the previously selected report type/parameters;
                // clear it so Print/Export cannot run a different report over stale rows.
                ClearGeneratedReport();

                StartDatePicker.SelectedDate = DateTime.Today.AddMonths(-1);
                EndDatePicker.SelectedDate = DateTime.Today;

                MemberPanel.Visibility = selectedReport == IndividualReport ? Visibility.Visible : Visibility.Collapsed;
                ServiceTypePanel.Visibility = selectedReport == ServiceTypeReport ? Visibility.Visible : Visibility.Collapsed;
                AbsenteePanel.Visibility = selectedReport == AbsenteeReport ? Visibility.Visible : Visibility.Collapsed;

                if (selectedReport == IndividualReport)
                    LoadMembersForReport();
                else if (selectedReport == ServiceTypeReport)
                    ServiceTypeComboBox.SelectedIndex = -1;
                else if (selectedReport == AbsenteeReport)
                {
                    ThresholdTextBox.Text = "50";
                    if (AbsenteeServiceTypeComboBox.Items.Count > 0)
                        AbsenteeServiceTypeComboBox.SelectedIndex = 0;
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
                await _dialogService.ShowErrorAsync(Window.GetWindow(this), "Reports", "The report could not be generated.");
            }
            finally
            {
                _suppressParameterReset = false;
            }
        }

        private void LoadMembersForReport()
        {
            var members = _context.Members.AsNoTracking().ToList();
            _memberView = CollectionViewSource.GetDefaultView(members);
            _memberView.Filter = null;
            MemberComboBox.ItemsSource = _memberView;
            MemberComboBox.SelectedItem = null;
            MemberComboBox.Text = string.Empty;
        }

        private void MemberComboBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (!_parametersReady || _suppressParameterReset || _filteringMembers || _memberView == null)
                return;

            _filteringMembers = true;
            try
            {
                var filter = MemberComboBox.Text;
                if (string.IsNullOrWhiteSpace(filter))
                {
                    _memberView.Filter = null;
                }
                else
                {
                    _memberView.Filter = o =>
                    {
                        var member = o as Member;
                        return member != null && member.FullName.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0;
                    };
                }

                _memberView.Refresh();
            }
            finally
            {
                _filteringMembers = false;
            }

            ClearGeneratedReport();
        }

        private void Parameter_Changed(object sender, SelectionChangedEventArgs e) => OnParameterChanged();

        private void ThresholdTextBox_TextChanged(object sender, TextChangedEventArgs e) => OnParameterChanged();

        private void OnParameterChanged()
        {
            if (!_parametersReady || _suppressParameterReset)
                return;

            ClearGeneratedReport();
        }

        private void ClearGeneratedReport()
        {
            if (ReportDataGrid != null)
                ReportDataGrid.ItemsSource = null;
            _selectedMemberForReport = null;
            _generatedStartDate = null;
            _generatedEndDate = null;
            _generatedReportType = null;
            if (ResultCaption != null)
            {
                ResultCaption.Text = string.Empty;
                ResultCaption.Visibility = Visibility.Collapsed;
            }

            ClearStatus();
            UpdateResultChrome();
        }

        private async void GenerateReport_Click(object sender, RoutedEventArgs e)
        {
            // Never leave a previous report on screen if this generation attempt fails validation.
            ClearGeneratedReport();

            var selectedReport = (ReportTypeComboBox.SelectedItem as ComboBoxItem)?.Content?.ToString();
            if (string.IsNullOrEmpty(selectedReport))
            {
                ShowDanger("Please select a report type.");
                return;
            }

            if (!StartDatePicker.SelectedDate.HasValue || !EndDatePicker.SelectedDate.HasValue)
            {
                ShowDanger("Please specify a valid date range.");
                return;
            }

            var startDate = StartDatePicker.SelectedDate.Value;
            var endDate = EndDatePicker.SelectedDate.Value;
            if (endDate.Date < startDate.Date)
            {
                ShowDanger("End date cannot be earlier than start date.");
                return;
            }

            try
            {
                string? emptyMessage = null;
                switch (selectedReport)
                {
                    case IndividualReport:
                        if (MemberComboBox.SelectedItem is not Member selectedMember)
                        {
                            ShowDanger("Please select a member.");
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

                    case ChurchSummaryReport:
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

                    case ServiceTypeReport:
                        if (ServiceTypeComboBox.SelectedValue is not ServiceType selectedServiceType)
                        {
                            ShowDanger("Please select a service type.");
                            return;
                        }

                        var serviceRecords = _context.ChurchAttendanceSummaries
                            .Where(s => s.SummaryDate >= startDate && s.SummaryDate <= endDate &&
                                        s.ServiceType == selectedServiceType)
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
                            emptyMessage = "No records found for the selected service type and date range.";
                        ReportDataGrid.ItemsSource = serviceRecords;
                        break;

                    case DemographicReport:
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

                    case OfferingReport:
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

                    case VisitorReport:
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

                    case AbsenteeReport:
                        if (!double.TryParse(ThresholdTextBox.Text, out double threshold) || !double.IsFinite(threshold) || threshold < 0 || threshold > 100)
                        {
                            ShowDanger("Please enter a valid threshold percentage (0-100).");
                            return;
                        }

                        ServiceType? absenteeServiceTypeFilter =
                            (AbsenteeServiceTypeComboBox.SelectedItem as ServiceTypeFilterOption)?.Value;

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
                            emptyMessage =
                                "No services found in the selected date range" +
                                (absenteeServiceTypeFilter.HasValue ? " for the selected service type." : ".");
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

                var rowCount = CountRows(ReportDataGrid.ItemsSource);
                ShowResultCaption(selectedReport, startDate, endDate, rowCount);
                if (rowCount == 0)
                    ShowDanger(emptyMessage ?? "No records found for the selected date range.");
                UpdateResultChrome();
            }
            catch (Exception ex)
            {
                ClearGeneratedReport();
                Debug.WriteLine(ex);
                await _dialogService.ShowErrorAsync(Window.GetWindow(this), "Reports", "The report could not be generated.");
            }
        }

        private async void PrintToPdf_Click(object sender, RoutedEventArgs e)
        {
            if (ReportDataGrid.ItemsSource == null ||
                CountRows(ReportDataGrid.ItemsSource) == 0 ||
                _generatedReportType is not string selectedReport ||
                string.IsNullOrEmpty(selectedReport) ||
                _generatedStartDate is not DateTime startDate ||
                _generatedEndDate is not DateTime endDate)
            {
                ShowDanger("No report data to print. Please generate a report first.");
                return;
            }

            var reportData = ReportDataGrid.ItemsSource.Cast<object>().ToList();

            string? memberName = null;
            if (selectedReport == IndividualReport)
                memberName = _selectedMemberForReport?.FullName;

            var generatorReportType = ToGeneratorReportType(selectedReport);
            var saveFileDialog = new SaveFileDialog
            {
                Filter = "PDF files (*.pdf)|*.pdf",
                FileName = $"{generatorReportType.Replace(" ", "_")}_{DateTime.Now:yyyyMMdd}.pdf"
            };
            if (saveFileDialog.ShowDialog() == true)
            {
                try
                {
                    var generator = new ReportGenerator();
                    generator.GenerateReport(generatorReportType, reportData, startDate, endDate, saveFileDialog.FileName, memberName);
                    ShowSuccess($"Saved to {saveFileDialog.FileName}");
                }
                catch (Exception ex)
                {
                    Debug.WriteLine(ex);
                    await _dialogService.ShowErrorAsync(Window.GetWindow(this), "Reports", "The file could not be saved.");
                }
            }
        }

        private async void ExportToExcel_Click(object sender, RoutedEventArgs e)
        {
            if (ReportDataGrid.ItemsSource == null || CountRows(ReportDataGrid.ItemsSource) == 0)
            {
                ShowDanger("No report data to export. Please generate a report first.");
                return;
            }

            var selectedReport = _generatedReportType ?? (ReportTypeComboBox.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Report";
            var generatorReportType = ToGeneratorReportType(selectedReport);
            var saveFileDialog = new SaveFileDialog
            {
                Filter = "Excel files (*.xlsx)|*.xlsx",
                FileName = $"{generatorReportType.Replace(" ", "_")}_{DateTime.Now:yyyyMMdd}.xlsx"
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
                ShowSuccess($"Saved to {saveFileDialog.FileName}");
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
                await _dialogService.ShowErrorAsync(Window.GetWindow(this), "Reports", "The file could not be saved.");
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

        // ReportGenerator still switches on the previous title-case names.
        private static string ToGeneratorReportType(string reportType) => reportType switch
        {
            IndividualReport => "Individual Attendance",
            ChurchSummaryReport => "Church Attendance Summary",
            ServiceTypeReport => "Service Type Report",
            DemographicReport => "Demographic Report",
            OfferingReport => "Offering Report",
            VisitorReport => "Visitor and Newcomer Report",
            AbsenteeReport => "Absentee Report",
            _ => reportType
        };

        private sealed record ServiceTypeFilterOption(ServiceType? Value, string DisplayName);

        private async void PrintLetterhead_Click(object sender, RoutedEventArgs e)
        {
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
                    ShowSuccess($"Saved to {saveFileDialog.FileName}");
                }
                catch (Exception ex)
                {
                    Debug.WriteLine(ex);
                    await _dialogService.ShowErrorAsync(Window.GetWindow(this), "Reports", "The file could not be saved.");
                }
            }
        }

        private void ReportDataGrid_AutoGeneratingColumn(object sender, DataGridAutoGeneratingColumnEventArgs e)
        {
            if (e.Column is not DataGridTextColumn column || string.IsNullOrEmpty(e.PropertyName))
                return;

            e.Column.Header = ToSentenceHeader(e.PropertyName);

            if (e.PropertyType == typeof(DateTime) || e.PropertyType == typeof(DateTime?))
            {
                column.Binding = new Binding(e.PropertyName)
                {
                    Mode = BindingMode.OneWay,
                    StringFormat = "{0:d MMM yyyy}",
                    ConverterCulture = DisplayCulture
                };
            }
            else if (e.PropertyName == "Date" && e.PropertyType == typeof(string))
            {
                column.Binding = new Binding(e.PropertyName)
                {
                    Mode = BindingMode.OneWay,
                    Converter = ReportDateDisplayConverter.Instance,
                    ConverterCulture = DisplayCulture
                };
            }
            else if (e.PropertyName == "OfferingAmount" &&
                     (e.PropertyType == typeof(decimal) || e.PropertyType == typeof(decimal?)))
            {
                column.Binding = new Binding(e.PropertyName)
                {
                    Mode = BindingMode.OneWay,
                    StringFormat = "₵{0:N2}",
                    ConverterCulture = DisplayCulture
                };
            }
            else if (e.PropertyType == typeof(int) || e.PropertyType == typeof(int?) ||
                     e.PropertyType == typeof(long) || e.PropertyType == typeof(long?))
            {
                column.Binding = new Binding(e.PropertyName)
                {
                    Mode = BindingMode.OneWay,
                    StringFormat = "{0:N0}",
                    ConverterCulture = DisplayCulture
                };
            }
        }

        private static string ToSentenceHeader(string propertyName)
        {
            var builder = new System.Text.StringBuilder(propertyName.Length + 8);
            builder.Append(char.ToUpper(propertyName[0], DisplayCulture));
            for (var i = 1; i < propertyName.Length; i++)
            {
                var current = propertyName[i];
                if (char.IsUpper(current) && !char.IsUpper(propertyName[i - 1]))
                    builder.Append(' ');
                builder.Append(char.ToLower(current, DisplayCulture));
            }

            return builder.ToString();
        }

        private void ShowResultCaption(string reportName, DateTime startDate, DateTime endDate, int count)
        {
            var noun = count == 1 ? "row" : "rows";
            ResultCaption.Text =
                $"{count.ToString("N0", DisplayCulture)} {noun} · {reportName} · {startDate.ToString("d MMM yyyy", DisplayCulture)} – {endDate.ToString("d MMM yyyy", DisplayCulture)}";
            ResultCaption.Visibility = Visibility.Visible;
        }

        private void ShowDanger(string message) => ShowStatus("DangerBanner", message);

        private void ShowSuccess(string message) => ShowStatus("SuccessBanner", message);

        private void ShowStatus(string styleKey, string message)
        {
            StatusBanner.Style = (Style)FindResource(styleKey);
            StatusText.Text = message;
            StatusBanner.Visibility = Visibility.Visible;
        }

        private void ClearStatus()
        {
            if (StatusText != null)
                StatusText.Text = string.Empty;
            if (StatusBanner != null)
                StatusBanner.Visibility = Visibility.Collapsed;
        }

        private void UpdateResultChrome()
        {
            if (ReportDataGrid == null || ReportEmptyState == null || ExportToExcelButton == null || PrintToPdfButton == null)
                return;

            var hasRows = CountRows(ReportDataGrid.ItemsSource) > 0;
            ExportToExcelButton.IsEnabled = hasRows;
            PrintToPdfButton.IsEnabled = hasRows;
            ReportDataGrid.Visibility = hasRows ? Visibility.Visible : Visibility.Collapsed;
            ReportEmptyState.Visibility = hasRows ? Visibility.Collapsed : Visibility.Visible;
        }

        private static int CountRows(object? source)
        {
            if (source is null or string)
                return 0;
            if (source is ICollection collection)
                return collection.Count;
            if (source is IEnumerable enumerable)
                return enumerable.Cast<object>().Count();
            return 0;
        }

        private sealed class ReportDateDisplayConverter : IValueConverter
        {
            public static readonly ReportDateDisplayConverter Instance = new();

            public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            {
                if (value is DateTime date)
                    return date.ToString("d MMM yyyy", culture);
                if (value is string text && TryParseReportDate(text, out var parsed))
                    return parsed.ToString("d MMM yyyy", culture);
                return value ?? string.Empty;
            }

            public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
                Binding.DoNothing;

            private static bool TryParseReportDate(string text, out DateTime parsed) =>
                DateTime.TryParseExact(text, "dd/MM/yyyy", CultureInfo.CurrentCulture, DateTimeStyles.None, out parsed)
                || DateTime.TryParseExact(text, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out parsed);
        }
    }
}
