using AccraRoadAttendance.Models;
using AccraRoadAttendance.Services;
using Microsoft.EntityFrameworkCore;

namespace AccraRoadAttendance.Tests;

public class AttendanceServiceTests
{
    private static readonly DateTime ServiceDate = new(2026, 11, 15);

    private static AttendanceSaveRequest BuildRequest(
        DateTime date,
        ServiceType serviceType,
        IEnumerable<AttendanceEntry> entries,
        int visitors = 0,
        int children = 0,
        decimal offering = 0,
        string? theme = null) => new()
        {
            ServiceDate = date,
            ServiceType = serviceType,
            Entries = entries.ToList(),
            Visitors = visitors,
            Children = children,
            OfferingAmount = offering,
            ServiceTheme = theme
        };

    [Fact]
    public async Task LoadRoll_DefaultsEveryActiveMemberToAbsent_AndSortsAlphabetically()
    {
        await using var host = await TestHost.CreateAsync();
        await host.AddMemberAsync("Zoe", "Zulu", Member.Gender.Female, phone: "0244000001");
        await host.AddMemberAsync("Bob", "Adams", Member.Gender.Male, phone: "0244000002");
        await host.AddMemberAsync("Inactive", "Member", Member.Gender.Male, isActive: false, phone: "0244000003");

        var roll = await host.Attendance.LoadRollAsync(ServiceDate, ServiceType.SundayService);

        Assert.Equal(2, roll.Records.Count);
        Assert.Equal(["Adams", "Zulu"], roll.Records.Select(r => r.Member.LastName).ToArray());
        Assert.All(roll.Records, r => Assert.Equal(AttendanceStatus.Absent, r.Status));
        Assert.All(roll.Records, r => Assert.Equal(ServiceDate, r.ServiceDate));
        Assert.All(roll.Records, r => Assert.Equal(ServiceType.SundayService, r.ServiceType));
        Assert.False(roll.HasExistingRecords);
        Assert.Null(roll.LastSavedUtc);
    }

    [Fact]
    public async Task FirstSave_WritesRowsAndSummary_WithTimestampsSyncFlagsAndAuditFields()
    {
        await using var host = await TestHost.CreateAsync();
        var userId = await host.SignInAsync();
        var zoe = await host.AddMemberAsync("Zoe", "Zulu", Member.Gender.Female, phone: "0244000001");
        var bob = await host.AddMemberAsync("Bob", "Adams", Member.Gender.Male, phone: "0244000002");
        await host.AddMemberAsync("Inactive", "Member", Member.Gender.Female, isActive: false, phone: "0244000003");

        var before = DateTime.UtcNow.AddSeconds(-2);
        var request = BuildRequest(
            ServiceDate,
            ServiceType.SundayService,
            [
                new AttendanceEntry(bob.Id, AttendanceStatus.Present, "  First visit  "),
                new AttendanceEntry(zoe.Id, AttendanceStatus.Absent, "")
            ],
            visitors: 3,
            children: 5,
            offering: 120.50m,
            theme: "  Faith  ");

        var result = await host.Attendance.SaveAsync(request);
        var after = DateTime.UtcNow.AddSeconds(2);

        Assert.Equal(2, result.InsertedCount);
        Assert.Equal(0, result.UpdatedCount);
        Assert.Equal(0, result.UnchangedCount);
        Assert.Equal(1, result.TotalPresent);
        Assert.Equal(1, result.TotalMalePresent);
        Assert.Equal(0, result.TotalFemalePresent);
        Assert.Equal(2, result.TotalActiveMembers);

        await using var db = host.NewContext();
        var rows = await db.Attendances.OrderBy(a => a.MemberId).ToListAsync();
        Assert.Equal(2, rows.Count);
        Assert.All(rows, r =>
        {
            Assert.False(r.AttendanceSyncStatus);
            Assert.Equal(userId, r.RecordedByUserId);
            Assert.Equal(userId, r.LastModifiedByUserId);
            Assert.InRange(r.RecordedAt, before, after);
            Assert.InRange(r.AttendanceLastModified, before, after);
        });

        var bobRow = rows.Single(r => r.MemberId == bob.Id);
        Assert.Equal(AttendanceStatus.Present, bobRow.Status);
        Assert.Equal("First visit", bobRow.Notes);
        var zoeRow = rows.Single(r => r.MemberId == zoe.Id);
        Assert.Equal(AttendanceStatus.Absent, zoeRow.Status);
        Assert.Null(zoeRow.Notes);

        var summary = await db.ChurchAttendanceSummaries.SingleAsync();
        Assert.Equal(ServiceDate, summary.SummaryDate);
        Assert.Equal(ServiceType.SundayService, summary.ServiceType);
        Assert.Equal(1, summary.TotalPresent);
        Assert.Equal(1, summary.TotalMalePresent);
        Assert.Equal(0, summary.TotalFemalePresent);
        Assert.Equal(2, summary.TotalMembers);
        Assert.Equal(3, summary.Visitors);
        Assert.Equal(5, summary.Children);
        Assert.Equal(120.50m, summary.OfferingAmount);
        Assert.Equal("Faith", summary.ServiceTheme);
        Assert.False(summary.SummarySyncStatus);
        Assert.Equal(userId, summary.RecordedByUserId);
        Assert.Equal(userId, summary.LastModifiedByUserId);
        Assert.InRange(summary.SummaryLastModified, before, after);

        var reloaded = await host.Attendance.LoadRollAsync(ServiceDate, ServiceType.SundayService);
        Assert.True(reloaded.HasExistingRecords);
        Assert.Equal("tester@example.com", reloaded.RecordedByEmail);
        Assert.Equal("tester@example.com", reloaded.LastModifiedByEmail);
        Assert.Equal(3, reloaded.SavedVisitors);
        Assert.Equal(5, reloaded.SavedChildren);
        Assert.Equal(120.50m, reloaded.SavedOffering);
        Assert.Equal("Faith", reloaded.SavedTheme);
        Assert.Equal(AttendanceStatus.Present, reloaded.Records.Single(r => r.MemberId == bob.Id).Status);
    }

    [Fact]
    public async Task Edit_OnlyChangedRowsAreBumped_PreservingRecordedAtAndRecordedBy_AndSummaryIsFlaggedForSync()
    {
        await using var host = await TestHost.CreateAsync();
        var currentUserId = await host.SignInAsync();
        var bob = await host.AddMemberAsync("Bob", "Adams", Member.Gender.Male, phone: "0244000002");
        var zoe = await host.AddMemberAsync("Zoe", "Zulu", Member.Gender.Female, phone: "0244000001");

        await host.Attendance.SaveAsync(BuildRequest(
            ServiceDate,
            ServiceType.SundayService,
            [
                new AttendanceEntry(bob.Id, AttendanceStatus.Present, null),
                new AttendanceEntry(zoe.Id, AttendanceStatus.Absent, null)
            ]));

        var oldTimestamp = new DateTime(2024, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        await using (var setup = host.NewContext())
        {
            foreach (var row in await setup.Attendances.ToListAsync())
            {
                row.AttendanceLastModified = oldTimestamp;
                row.AttendanceSyncStatus = true;
                row.RecordedAt = oldTimestamp;
                row.RecordedByUserId = "original-recorder";
                row.LastModifiedByUserId = "original-editor";
            }

            var setupSummary = await setup.ChurchAttendanceSummaries.SingleAsync();
            setupSummary.SummaryLastModified = oldTimestamp;
            setupSummary.SummarySyncStatus = true;
            setupSummary.RecordedByUserId = "original-recorder";
            setupSummary.LastModifiedByUserId = "original-editor";
            await setup.SaveChangesAsync();
        }

        // Bob unchanged; Zoe Absent -> Excused.
        var result = await host.Attendance.SaveAsync(BuildRequest(
            ServiceDate,
            ServiceType.SundayService,
            [
                new AttendanceEntry(bob.Id, AttendanceStatus.Present, null),
                new AttendanceEntry(zoe.Id, AttendanceStatus.Excused, "Travelling")
            ]));

        Assert.Equal(0, result.InsertedCount);
        Assert.Equal(1, result.UpdatedCount);
        Assert.Equal(1, result.UnchangedCount);
        Assert.Equal(1, result.TotalPresent); // Bob is still Present; Zoe is now Excused

        await using var db = host.NewContext();
        var bobRow = await db.Attendances.SingleAsync(a => a.MemberId == bob.Id);
        Assert.Equal(oldTimestamp, bobRow.AttendanceLastModified);
        Assert.True(bobRow.AttendanceSyncStatus);
        Assert.Equal("original-recorder", bobRow.RecordedByUserId);
        Assert.Equal("original-editor", bobRow.LastModifiedByUserId);
        Assert.Equal(oldTimestamp, bobRow.RecordedAt);

        var zoeRow = await db.Attendances.SingleAsync(a => a.MemberId == zoe.Id);
        Assert.Equal(AttendanceStatus.Excused, zoeRow.Status);
        Assert.Equal("Travelling", zoeRow.Notes);
        Assert.True(zoeRow.AttendanceLastModified > oldTimestamp);
        Assert.False(zoeRow.AttendanceSyncStatus);
        Assert.Equal("original-recorder", zoeRow.RecordedByUserId);
        Assert.Equal(currentUserId, zoeRow.LastModifiedByUserId);
        Assert.Equal(oldTimestamp, zoeRow.RecordedAt);

        var summary = await db.ChurchAttendanceSummaries.SingleAsync();
        Assert.True(summary.SummaryLastModified > oldTimestamp);
        Assert.False(summary.SummarySyncStatus);
        Assert.Equal("original-recorder", summary.RecordedByUserId);
        Assert.Equal(currentUserId, summary.LastModifiedByUserId);
        Assert.Equal(1, summary.TotalPresent);
        Assert.Equal(2, summary.TotalMembers);

        // A subsequent reload round-trips the changed status. The original user IDs were
        // deliberately seeded as non-existent AspNetUsers rows, so the email is unresolved.
        var roll = await host.Attendance.LoadRollAsync(ServiceDate, ServiceType.SundayService);
        Assert.Equal(AttendanceStatus.Excused, roll.Records.Single(r => r.MemberId == zoe.Id).Status);
        Assert.Null(roll.RecordedByEmail);
    }

    [Fact]
    public async Task Resave_DoesNotDeleteOrModifyHistoricalRowsForInactiveMembers()
    {
        await using var host = await TestHost.CreateAsync();
        await host.SignInAsync();
        var bob = await host.AddMemberAsync("Bob", "Adams", Member.Gender.Male, phone: "0244000002");
        var inactive = await host.AddMemberAsync("Former", "Member", Member.Gender.Female, isActive: false, phone: "0244000003");

        var oldTimestamp = new DateTime(2024, 5, 6, 7, 8, 9, DateTimeKind.Utc);
        await using (var setup = host.NewContext())
        {
            setup.Attendances.Add(new Attendance
            {
                MemberId = inactive.Id,
                Member = null!,
                ServiceDate = ServiceDate,
                ServiceType = ServiceType.SundayService,
                Status = AttendanceStatus.Present,
                Notes = "Historical record",
                RecordedAt = oldTimestamp,
                AttendanceLastModified = oldTimestamp,
                AttendanceSyncStatus = true,
                RecordedByUserId = "historic-user",
                LastModifiedByUserId = "historic-user"
            });
            await setup.SaveChangesAsync();
        }

        var result = await host.Attendance.SaveAsync(BuildRequest(
            ServiceDate,
            ServiceType.SundayService,
            [new AttendanceEntry(bob.Id, AttendanceStatus.Present, null)]));

        Assert.Equal(1, result.InsertedCount);
        Assert.Equal(1, result.TotalPresent); // inactive historical Present is not counted
        Assert.Equal(1, result.TotalActiveMembers);

        await using var db = host.NewContext();
        var history = await db.Attendances.SingleAsync(a => a.MemberId == inactive.Id);
        Assert.Equal(AttendanceStatus.Present, history.Status);
        Assert.Equal("Historical record", history.Notes);
        Assert.Equal(oldTimestamp, history.AttendanceLastModified);
        Assert.True(history.AttendanceSyncStatus);
        Assert.Equal("historic-user", history.RecordedByUserId);

        var summary = await db.ChurchAttendanceSummaries.SingleAsync();
        Assert.Equal(1, summary.TotalPresent);
        Assert.Equal(1, summary.TotalMembers);
    }

    [Fact]
    public async Task Save_RejectsInvalidRequests_WithoutWritingAnything()
    {
        await using var host = await TestHost.CreateAsync();
        await host.SignInAsync();
        var bob = await host.AddMemberAsync("Bob", "Adams", Member.Gender.Male, phone: "0244000002");
        var entry = new AttendanceEntry(bob.Id, AttendanceStatus.Present, null);
        var validDate = DateTime.Today.AddDays(-1);

        await Assert.ThrowsAsync<ArgumentException>(() => host.Attendance.SaveAsync(
            BuildRequest(DateTime.Today.AddDays(1), ServiceType.SundayService, [entry])));
        await Assert.ThrowsAsync<ArgumentException>(() => host.Attendance.SaveAsync(
            BuildRequest(validDate, (ServiceType)999, [entry])));
        await Assert.ThrowsAsync<ArgumentException>(() => host.Attendance.SaveAsync(
            BuildRequest(validDate, ServiceType.SundayService, [entry], visitors: -1)));
        await Assert.ThrowsAsync<ArgumentException>(() => host.Attendance.SaveAsync(
            BuildRequest(validDate, ServiceType.SundayService, [entry], children: -1)));
        await Assert.ThrowsAsync<ArgumentException>(() => host.Attendance.SaveAsync(
            BuildRequest(validDate, ServiceType.SundayService, [entry], offering: -0.01m)));
        await Assert.ThrowsAsync<ArgumentException>(() => host.Attendance.SaveAsync(
            BuildRequest(validDate, ServiceType.SundayService, [entry], theme: new string('t', AttendanceService.MaxThemeLength + 1))));
        await Assert.ThrowsAsync<ArgumentException>(() => host.Attendance.SaveAsync(
            BuildRequest(validDate, ServiceType.SundayService, [new AttendanceEntry(bob.Id, AttendanceStatus.Present, new string('n', AttendanceService.MaxNotesLength + 1))])));
        await Assert.ThrowsAsync<ArgumentException>(() => host.Attendance.SaveAsync(
            BuildRequest(validDate, ServiceType.SundayService, [new AttendanceEntry(bob.Id, (AttendanceStatus)99, null)])));

        await using var db = host.NewContext();
        Assert.Equal(0, await db.Attendances.CountAsync());
        Assert.Equal(0, await db.ChurchAttendanceSummaries.CountAsync());
    }

    [Fact]
    public async Task Save_IgnoresEntriesForMembersDeactivatedAfterRollWasLoaded_AndStillSavesSummary()
    {
        await using var host = await TestHost.CreateAsync();
        await host.SignInAsync();
        var bob = await host.AddMemberAsync("Bob", "Adams", Member.Gender.Male, phone: "0244000002");
        var carol = await host.AddMemberAsync("Carol", "Cole", Member.Gender.Female, phone: "0244000004");

        // Carol is deactivated after the page loaded her as active.
        await using (var setup = host.NewContext())
        {
            var member = await setup.Members.SingleAsync(m => m.Id == carol.Id);
            member.IsActive = false;
            await setup.SaveChangesAsync();
        }

        var result = await host.Attendance.SaveAsync(BuildRequest(
            ServiceDate,
            ServiceType.SundayService,
            [
                new AttendanceEntry(bob.Id, AttendanceStatus.Present, null),
                new AttendanceEntry(carol.Id, AttendanceStatus.Present, null)
            ]));

        Assert.Equal(1, result.InsertedCount);
        Assert.Equal(1, result.TotalPresent);
        Assert.Equal(1, result.TotalActiveMembers);

        await using var db = host.NewContext();
        Assert.Equal(1, await db.Attendances.CountAsync());
        Assert.Null(await db.Attendances.SingleOrDefaultAsync(a => a.MemberId == carol.Id));
        Assert.Equal(1, (await db.ChurchAttendanceSummaries.SingleAsync()).TotalPresent);
    }

    [Fact]
    public async Task Save_InsertsAbsentRowsForActiveMembersMissingFromEntries()
    {
        await using var host = await TestHost.CreateAsync();
        var userId = await host.SignInAsync();
        var bob = await host.AddMemberAsync("Bob", "Adams", Member.Gender.Male, phone: "0244000002");
        var carol = await host.AddMemberAsync("Carol", "Cole", Member.Gender.Female, phone: "0244000004");

        // Only Bob is supplied; Carol was added to the active roll after the page loaded.
        var result = await host.Attendance.SaveAsync(BuildRequest(
            ServiceDate,
            ServiceType.SundayService,
            [new AttendanceEntry(bob.Id, AttendanceStatus.Present, null)]));

        Assert.Equal(2, result.InsertedCount);
        Assert.Equal(1, result.TotalPresent);
        Assert.Equal(2, result.TotalActiveMembers);

        await using var db = host.NewContext();
        var rows = await db.Attendances.ToListAsync();
        Assert.Equal(2, rows.Count);

        var carolRow = rows.Single(a => a.MemberId == carol.Id);
        Assert.Equal(AttendanceStatus.Absent, carolRow.Status);
        Assert.Null(carolRow.Notes);
        Assert.False(carolRow.AttendanceSyncStatus);
        Assert.Equal(userId, carolRow.RecordedByUserId);
        Assert.Equal(userId, carolRow.LastModifiedByUserId);

        var summary = await db.ChurchAttendanceSummaries.SingleAsync();
        Assert.Equal(1, summary.TotalPresent);
        Assert.Equal(2, summary.TotalMembers);
    }
}
