using AccraRoadAttendance.Models;
using AccraRoadAttendance.Services;

namespace AccraRoadAttendance.Tests;

public class AbsenteeReportCalculatorTests
{
    private static readonly DateTime Sunday1 = new(2026, 1, 4);
    private static readonly DateTime Sunday2 = new(2026, 1, 11);
    private static readonly DateTime Sunday3 = new(2026, 1, 18);
    private static readonly DateTime Sunday4 = new(2026, 1, 25);
    private static readonly DateTime Wednesday1 = new(2026, 1, 7);

    private static AbsenteeServiceInstance Sunday(DateTime date) => new(date, ServiceType.SundayService);
    private static AbsenteeServiceInstance Wednesday(DateTime date) => new(date, ServiceType.WednesdayPrayer);

    [Fact]
    public void InactiveMembers_AreExcludedByDefault_AndIncludedWhenRequested()
    {
        var services = new[] { Sunday(Sunday1), Sunday(Sunday2) };
        var members = new[]
        {
            new AbsenteeMemberInfo("active", "Active Member", new DateTime(2020, 1, 1), true),
            new AbsenteeMemberInfo("inactive", "Inactive Member", new DateTime(2020, 1, 1), false)
        };
        var facts = new[]
        {
            new AbsenteeAttendanceFact("active", Sunday1, ServiceType.SundayService, AttendanceStatus.Absent),
            new AbsenteeAttendanceFact("inactive", Sunday1, ServiceType.SundayService, AttendanceStatus.Absent)
        };

        var activeOnly = AbsenteeReportCalculator.Calculate(services, members, facts, 50);
        Assert.Equal(["Active Member"], activeOnly.Select(r => r.FullName).ToArray());

        var includingInactive = AbsenteeReportCalculator.Calculate(services, members, facts, 50, includeInactive: true);
        Assert.Equal(["Active Member", "Inactive Member"], includingInactive.Select(r => r.FullName).ToArray());
    }

    [Fact]
    public void NewMember_DenominatorOnlyCountsServicesOnOrAfterJoinDate()
    {
        var services = new[] { Sunday(Sunday1), Sunday(Sunday2), Sunday(Sunday3), Sunday(Sunday4) };
        var members = new[]
        {
            // Joined on the third Sunday: only Sunday3 and Sunday4 are eligible.
            new AbsenteeMemberInfo("new", "New Member", Sunday3, true)
        };
        var facts = new[]
        {
            new AbsenteeAttendanceFact("new", Sunday3, ServiceType.SundayService, AttendanceStatus.Present),
            new AbsenteeAttendanceFact("new", Sunday4, ServiceType.SundayService, AttendanceStatus.Absent)
        };

        var rows = AbsenteeReportCalculator.Calculate(services, members, facts, 60);

        var row = Assert.Single(rows);
        Assert.Equal("New Member", row.FullName);
        Assert.Equal(1, row.Present);
        Assert.Equal(0, row.Excused);
        Assert.Equal(2, row.EligibleServices);
        Assert.Equal(50.0, row.AttendancePercentage);
    }

    [Fact]
    public void ExcusedServices_AreRemovedFromDenominator_AndFullyExcusedMembersAreOmitted()
    {
        var services = new[] { Sunday(Sunday1), Sunday(Sunday2), Sunday(Sunday3), Sunday(Sunday4) };
        var members = new[]
        {
            new AbsenteeMemberInfo("partly", "Partly Excused", new DateTime(2020, 1, 1), true),
            new AbsenteeMemberInfo("fully", "Fully Excused", new DateTime(2020, 1, 1), true)
        };
        var facts = new[]
        {
            // 1 Present, 1 Excused, 2 Absent => eligible = 3 => 33.3%
            new AbsenteeAttendanceFact("partly", Sunday1, ServiceType.SundayService, AttendanceStatus.Present),
            new AbsenteeAttendanceFact("partly", Sunday2, ServiceType.SundayService, AttendanceStatus.Excused),
            new AbsenteeAttendanceFact("partly", Sunday3, ServiceType.SundayService, AttendanceStatus.Absent),
            new AbsenteeAttendanceFact("partly", Sunday4, ServiceType.SundayService, AttendanceStatus.Absent),
            // all excused => eligible = 0 => omitted
            new AbsenteeAttendanceFact("fully", Sunday1, ServiceType.SundayService, AttendanceStatus.Excused),
            new AbsenteeAttendanceFact("fully", Sunday2, ServiceType.SundayService, AttendanceStatus.Excused),
            new AbsenteeAttendanceFact("fully", Sunday3, ServiceType.SundayService, AttendanceStatus.Excused),
            new AbsenteeAttendanceFact("fully", Sunday4, ServiceType.SundayService, AttendanceStatus.Excused)
        };

        var rows = AbsenteeReportCalculator.Calculate(services, members, facts, 50);

        var row = Assert.Single(rows);
        Assert.Equal("Partly Excused", row.FullName);
        Assert.Equal(1, row.Present);
        Assert.Equal(1, row.Excused);
        Assert.Equal(3, row.EligibleServices);
        Assert.Equal(33.3, row.AttendancePercentage);
    }

    [Fact]
    public void Threshold_IsExclusive_AndResultsAreSortedByPercentageThenName()
    {
        var services = new[] { Sunday(Sunday1), Sunday(Sunday2), Sunday(Sunday3), Sunday(Sunday4) };
        var members = new[]
        {
            new AbsenteeMemberInfo("zed", "Zed Zero", new DateTime(2020, 1, 1), true),
            new AbsenteeMemberInfo("b", "Bea Half", new DateTime(2020, 1, 1), true),
            new AbsenteeMemberInfo("a", "Abe Half", new DateTime(2020, 1, 1), true),
            new AbsenteeMemberInfo("at", "At Threshold", new DateTime(2020, 1, 1), true),
            new AbsenteeMemberInfo("above", "Above Threshold", new DateTime(2020, 1, 1), true)
        };
        var facts = new List<AbsenteeAttendanceFact>
        {
            Present("b", Sunday1), Present("b", Sunday2), Absent("b", Sunday3), Absent("b", Sunday4),
            Present("a", Sunday1), Present("a", Sunday2), Absent("a", Sunday3), Absent("a", Sunday4),
            Present("at", Sunday1), Present("at", Sunday2), Absent("at", Sunday3), Absent("at", Sunday4),
            Present("above", Sunday1), Present("above", Sunday2), Present("above", Sunday3), Absent("above", Sunday4)
        };

        // A member exactly at the threshold is not below it, so is excluded.
        var atThreshold = AbsenteeReportCalculator.Calculate(services, members, facts, 50);
        Assert.Equal(["Zed Zero"], atThreshold.Select(r => r.FullName).ToArray());

        // Just above 50, the 50% members are included and tied rows are sorted by name.
        var rows = AbsenteeReportCalculator.Calculate(services, members, facts, 51);

        Assert.Equal(["Zed Zero", "Abe Half", "At Threshold", "Bea Half"], rows.Select(r => r.FullName).ToArray());
        Assert.Equal(0.0, rows[0].AttendancePercentage);
        Assert.Equal(50.0, rows[1].AttendancePercentage);
        Assert.Equal(50.0, rows[2].AttendancePercentage);
        Assert.Equal(50.0, rows[3].AttendancePercentage);

        static AbsenteeAttendanceFact Present(string id, DateTime date) =>
            new(id, date, ServiceType.SundayService, AttendanceStatus.Present);
        static AbsenteeAttendanceFact Absent(string id, DateTime date) =>
            new(id, date, ServiceType.SundayService, AttendanceStatus.Absent);
    }

    [Fact]
    public void ServiceTypeFilter_OnlyCountsServicesAndFactsForTheFilteredType()
    {
        // Caller filters both services and facts to the selected service type.
        var allServices = new[] { Sunday(Sunday1), Sunday(Sunday2), Wednesday(Wednesday1) };
        var allFacts = new[]
        {
            new AbsenteeAttendanceFact("m", Sunday1, ServiceType.SundayService, AttendanceStatus.Absent),
            new AbsenteeAttendanceFact("m", Sunday2, ServiceType.SundayService, AttendanceStatus.Absent),
            new AbsenteeAttendanceFact("m", Wednesday1, ServiceType.WednesdayPrayer, AttendanceStatus.Present)
        };
        var members = new[] { new AbsenteeMemberInfo("m", "Member One", new DateTime(2020, 1, 1), true) };

        var allServicesRows = AbsenteeReportCalculator.Calculate(allServices, members, allFacts, 50);
        Assert.Equal(33.3, Assert.Single(allServicesRows).AttendancePercentage); // 1 of 3

        var wednesdayServices = allServices.Where(s => s.ServiceType == ServiceType.WednesdayPrayer).ToArray();
        var wednesdayFacts = allFacts.Where(f => f.ServiceType == ServiceType.WednesdayPrayer).ToArray();
        var wednesdayRows = AbsenteeReportCalculator.Calculate(wednesdayServices, members, wednesdayFacts, 50);
        Assert.Empty(wednesdayRows); // 1 of 1 = 100% is not absent
    }

    [Fact]
    public void NoServicesInScope_ReturnsNoRows()
    {
        var members = new[] { new AbsenteeMemberInfo("m", "Member One", new DateTime(2020, 1, 1), true) };
        Assert.Empty(AbsenteeReportCalculator.Calculate([], members, [], 50));
    }
}
