using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AccraRoadAttendance.Data;
using AccraRoadAttendance.Models;
using AccraRoadAttendance.Services;
using AccraRoadAttendance.Views;
using AccraRoadAttendance.Views.Pages.Attendance;
using AccraRoadAttendance.Views.Pages.Dashboard;
using AccraRoadAttendance.Views.Pages.Members;
using AccraRoadAttendance.Views.Pages.Reports;
using AccraRoadAttendance.Views.Pages.Users;
using AccraRoadAttendance.Views.Dialogs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace AccraRoadAttendance.Tests;

public class WpfViewTests
{
    [Fact]
    public async Task PrimaryPages_ShowTheirPageHeadingExactlyOnce()
    {
        await using var host = await TestHost.CreateAsync();
        var dialog = new RecordingDialogService();
        var navigation = new StubNavigationService();

        WpfTestHost.Run(() =>
        {
            var pageTitleStyle = (Style)Application.Current.FindResource("PageTitle");
            var pages = new (FrameworkElement Page, string Heading)[]
            {
                (new Dashboard(host.Db, navigation, dialog), "Dashboard"),
                (new MarkAttendance(host.Attendance, dialog), "Attendance"),
                (new ReportsPage(host.Db, dialog), "Reports"),
                (new Members(host.Db, navigation, dialog, host.CurrentUser), "Members"),
                (new UsersManagement(
                    host.Db,
                    host.UserManager,
                    host.RoleManager,
                    host.UserRoles,
                    NullLogger<UsersManagement>.Instance,
                    dialog,
                    host.CurrentUser), "Users")
            };

            foreach (var (page, heading) in pages)
            {
                page.Measure(new Size(1200, 800));
                page.Arrange(new Rect(0, 0, 1200, 800));
                page.UpdateLayout();

                var titles = WpfTestHost.FindVisualChildren<TextBlock>(page)
                    .Where(textBlock => ReferenceEquals(textBlock.Style, pageTitleStyle))
                    .Select(textBlock => textBlock.Text)
                    .ToList();

                Assert.Equal([heading], titles);
            }
        });
    }

    [Fact]
    public async Task MainWindow_UsesApplicationTitle_InsteadOfRepeatingActivePageHeading()
    {
        await using var host = await TestHost.CreateAsync();

        WpfTestHost.Run(() =>
        {
            var navigation = new NavigationService(null!);
            var onlineOptions = new DbContextOptionsBuilder<OnlineAttendanceDbContext>()
                .UseSqlite("DataSource=:memory:")
                .Options;
            using var online = new OnlineAttendanceDbContext(onlineOptions);
            var sync = new SyncService(host.Db, online, NullLogger<SyncService>.Instance, navigation);
            var settingsPath = Path.Combine(Path.GetTempPath(), $"attendance-theme-{Guid.NewGuid():N}.json");
            var theme = new ThemeService(new AppSettingsStore(settingsPath));
            var window = new MainWindow(
                navigation,
                host.CurrentUser,
                null!,
                sync,
                theme,
                new RecordingDialogService());

            try
            {
                var titleText = (TextBlock)window.FindName("AppTitleText");
                Assert.Equal("Accra Road Attendance", titleText.Text);
                Assert.Null(window.FindName("PageTitleText"));

                var brandPanel = (Border)window.FindName("SidebarBrandPanel");
                var logoImage = (Image)window.FindName("logoImage");
                Assert.NotNull(brandPanel);
                Assert.NotNull(logoImage);
                var brandBrush = Assert.IsType<SolidColorBrush>(brandPanel.Background);
                Assert.Equal(Colors.White, brandBrush.Color);
                Assert.Equal(new Thickness(0, 0, 0, 1), brandPanel.BorderThickness);
                Assert.Equal(86, logoImage.Height);

                var pageTitleStyle = (Style)Application.Current.FindResource("PageTitle");
                var shellPageTitles = WpfTestHost.FindVisualChildren<TextBlock>(window)
                    .Where(textBlock => ReferenceEquals(textBlock.Style, pageTitleStyle))
                    .Select(textBlock => textBlock.Text)
                    .ToList();
                Assert.Empty(shellPageTitles);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task VisitorWindows_InitializeWithApplicationStyles_AndRecordedCountLocksNumericField()
    {
        await using var host = await TestHost.CreateAsync();

        WpfTestHost.Run(() =>
        {
            var serviceDate = new DateTime(2026, 11, 15);
            var form = new VisitorFormWindow(serviceDate, ServiceType.SundayService);
            Assert.NotNull(form.FindName("FullNameTextBox"));
            Assert.Equal(Visibility.Collapsed, ((FrameworkElement)form.FindName("CongregationPanel")).Visibility);
            Assert.Equal(Visibility.Visible, ((FrameworkElement)form.FindName("OtherChurchSection")).Visibility);

            var existing = new Visitor
            {
                FullName = "Ama Visitor",
                IsChurchMember = true,
                CongregationName = "Kasoa Congregation",
                Purpose = VisitorPurpose.ToWorship
            };
            var editForm = new VisitorFormWindow(serviceDate, ServiceType.SundayService, existing);
            Assert.Equal("Edit visitor", ((TextBlock)editForm.FindName("FormTitleText")).Text);
            Assert.Equal(Visibility.Visible, ((FrameworkElement)editForm.FindName("CongregationPanel")).Visibility);
            Assert.Equal(Visibility.Collapsed, ((FrameworkElement)editForm.FindName("OtherChurchSection")).Visibility);

            var records = new VisitorRecordsWindow(
                host.Attendance,
                new RecordingDialogService(),
                serviceDate,
                ServiceType.SundayService,
                hasVisitorRecords: false);
            Assert.NotNull(records.FindName("VisitorsDataGrid"));

            var input = new VisitorsInputWindow();
            input.UseRecordedVisitors(4);
            var visitorsBox = (TextBox)input.FindName("VisitorsTextBox");
            Assert.Equal("4", visitorsBox.Text);
            Assert.False(visitorsBox.IsEnabled);
            Assert.Equal("Visitors (from details)", ((TextBlock)input.FindName("VisitorsLabel")).Text);
        });
    }

    [Fact]
    public async Task Members_DeleteAction_IsHiddenAndRejectedForNonAdmins()
    {
        await using var host = await TestHost.CreateAsync();
        var member = await host.AddMemberAsync("Ama", "Mensah", Member.Gender.Female);
        await SignInWithRoleAsync(host, "user@example.com", "User");
        var dialog = new RecordingDialogService();
        var members = WpfTestHost.Run(() => new Members(host.Db, new StubNavigationService(), dialog, host.CurrentUser));

        WpfTestHost.Run(() =>
        {
            var headers = members.CreateMemberActionsMenu(member).Items
                .OfType<MenuItem>()
                .Select(item => item.Header?.ToString())
                .ToList();
            Assert.DoesNotContain("Delete", headers);
            Assert.Contains("Deactivate", headers);

            members.DeleteMemberAsync(member).GetAwaiter().GetResult();
        });

        await using var check = host.NewContext();
        Assert.NotNull(await check.Members.FindAsync(member.Id));
        Assert.Contains(dialog.Errors, error => error.Title == "Access denied");
    }

    [Fact]
    public async Task Members_DeleteAction_IsAvailableAndDeletesForAdmins()
    {
        await using var host = await TestHost.CreateAsync();
        var member = await host.AddMemberAsync("Kofi", "Owusu", Member.Gender.Male);
        await SignInWithRoleAsync(host, "admin@example.com", "Admin");
        var dialog = new RecordingDialogService { ConfirmResult = true };
        var members = WpfTestHost.Run(() => new Members(host.Db, new StubNavigationService(), dialog, host.CurrentUser));

        WpfTestHost.Run(() =>
        {
            var headers = members.CreateMemberActionsMenu(member).Items
                .OfType<MenuItem>()
                .Select(item => item.Header?.ToString())
                .ToList();
            Assert.Contains("Delete", headers);
        });

        var deletion = WpfTestHost.Run(() => members.DeleteMemberAsync(member));
        await deletion.WaitAsync(TimeSpan.FromSeconds(10));

        await using var check = host.NewContext();
        Assert.Null(await check.Members.FindAsync(member.Id));
    }

    private static async Task SignInWithRoleAsync(TestHost host, string email, string roleName)
    {
        await host.SignInAsync(email);
        if (!await host.RoleManager.RoleExistsAsync(roleName))
            Assert.True((await host.RoleManager.CreateAsync(new Microsoft.AspNetCore.Identity.IdentityRole(roleName))).Succeeded);

        var user = await host.UserManager.FindByEmailAsync(email);
        Assert.NotNull(user);
        Assert.True((await host.UserManager.AddToRoleAsync(user!, roleName)).Succeeded);
        Assert.True(await host.CurrentUser.LoginAsync(email, TestHost.Password));
        Assert.True(host.CurrentUser.IsInRole(roleName));
    }

    [Fact]
    public void VisitorsInputWindow_PrefilledOfferingRoundTripsUnderCommaDecimalCulture()
    {
        WpfTestHost.Run(() =>
        {
            var previousCulture = System.Globalization.CultureInfo.CurrentCulture;
            var previousUiCulture = System.Globalization.CultureInfo.CurrentUICulture;
            try
            {
                var german = System.Globalization.CultureInfo.GetCultureInfo("de-DE");
                System.Globalization.CultureInfo.CurrentCulture = german;
                System.Globalization.CultureInfo.CurrentUICulture = german;

                var input = new VisitorsInputWindow { OfferingAmount = 120.50m };

                Assert.Equal("120,5", input.OfferingText);
                Assert.Equal(string.Empty, input[nameof(VisitorsInputWindow.OfferingText)]);
                Assert.Equal(
                    120.50m,
                    decimal.Parse(
                        input.OfferingText,
                        System.Globalization.NumberStyles.Currency,
                        System.Globalization.CultureInfo.CurrentCulture));
            }
            finally
            {
                System.Globalization.CultureInfo.CurrentCulture = previousCulture;
                System.Globalization.CultureInfo.CurrentUICulture = previousUiCulture;
            }
        });
    }

    [Fact]
    public async Task Dashboard_AbsentCardHasPdfButton_AndAbsenteeListReportWritesPdf()
    {
        await using var host = await TestHost.CreateAsync();
        var reportPath = Path.Combine(Path.GetTempPath(), $"absent-14-days-{Guid.NewGuid():N}.pdf");

        try
        {
            WpfTestHost.Run(() =>
            {
                var dashboard = new Dashboard(
                    host.Db,
                    new StubNavigationService(),
                    new RecordingDialogService());
                var button = dashboard.FindName("DownloadAbsentPdfButton") as Button;
                Assert.NotNull(button);
                Assert.False(button.IsEnabled);

                var generator = new ReportGenerator();
                generator.GenerateAbsentFourteenDaysReport(
                    [
                        new AbsenteeListReportRow
                        {
                            FullName = "Ama Member",
                            PhoneNumber = "0244000001",
                            Zone = "Galilea Zone",
                            Address = "12 Test Road, Kasoa",
                            LastAttendance = "05 Dec 2026"
                        },
                        new AbsenteeListReportRow
                        {
                            FullName = "Kofi Member",
                            PhoneNumber = "—",
                            Zone = "—",
                            Address = "—",
                            LastAttendance = "Never"
                        }
                    ],
                    new DateTime(2027, 1, 2, 9, 30, 0),
                    reportPath);
            });

            var pdf = File.ReadAllBytes(reportPath);
            Assert.True(pdf.Length > 1000, "The generated PDF is unexpectedly small.");
            Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));
        }
        finally
        {
            if (File.Exists(reportPath))
                File.Delete(reportPath);
        }
    }

    [Fact]
    public void AttendancePreview_DoesNotWriteLayoutDiagnosticFile_WhenDebugEnvironmentVariableIsSet()
    {
        var layoutPath = Path.Combine(Path.GetTempPath(), "att-layout.txt");
        var previousDebugValue = Environment.GetEnvironmentVariable("ATT_DEBUG_LAYOUT");
        var existingLayout = File.Exists(layoutPath) ? File.ReadAllBytes(layoutPath) : null;

        try
        {
            Environment.SetEnvironmentVariable("ATT_DEBUG_LAYOUT", "1");
            if (File.Exists(layoutPath))
                File.Delete(layoutPath);

            WpfTestHost.Run(() =>
            {
                var control = new MarkAttendance();
                var window = new Window
                {
                    Content = control,
                    Width = 1100,
                    Height = 760,
                    Left = -10000,
                    Top = -10000,
                    ShowInTaskbar = false,
                    ShowActivated = false,
                    WindowStyle = WindowStyle.None,
                    WindowStartupLocation = WindowStartupLocation.Manual
                };

                try
                {
                    window.Show();
                    control.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);

                    var grid = (DataGrid)control.FindName("AttendanceDataGrid");
                    Assert.InRange(grid.Items.Count, 1, 7);
                    Assert.False(File.Exists(layoutPath), "The attendance preview must not write layout diagnostics.");
                }
                finally
                {
                    window.Close();
                }
            });
        }
        finally
        {
            Environment.SetEnvironmentVariable("ATT_DEBUG_LAYOUT", previousDebugValue);
            if (existingLayout != null)
                File.WriteAllBytes(layoutPath, existingLayout);
            else if (File.Exists(layoutPath))
                File.Delete(layoutPath);
        }
    }
}
