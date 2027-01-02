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

    private static AttendanceDraftSaveRequest BuildDraftRequest(
        DateTime date,
        ServiceType serviceType,
        IEnumerable<AttendanceEntry> entries,
        string? theme = null,
        int? visitors = null,
        int? children = null,
        decimal? offering = null) => new()
        {
            ServiceDate = date,
            ServiceType = serviceType,
            Entries = entries.ToList(),
            ServiceTheme = theme,
            Visitors = visitors,
            Children = children,
            OfferingAmount = offering
        };

    [Fact]
    public async Task SaveDraft_WritesOnlyDraftTables_AndLoadRollRestoresDraftOverlay()
    {
        await using var host = await TestHost.CreateAsync();
        await host.SignInAsync();
        var bob = await host.AddMemberAsync("Bob", "Adams", Member.Gender.Male, phone: "0244000002");
        var zoe = await host.AddMemberAsync("Zoe", "Zulu", Member.Gender.Female, phone: "0244000001");

        var result = await host.Attendance.SaveDraftAsync(BuildDraftRequest(
            ServiceDate,
            ServiceType.SundayService,
            [
                new AttendanceEntry(bob.Id, AttendanceStatus.Present, "  First visit  "),
                new AttendanceEntry(zoe.Id, AttendanceStatus.Excused, "Travelling")
            ],
            theme: "  Faith  "));

        Assert.Equal("tester@example.com", result.LastModifiedByEmail);

        await using (var db = host.NewContext())
        {
            Assert.Equal(0, await db.Attendances.CountAsync());
            Assert.Equal(0, await db.ChurchAttendanceSummaries.CountAsync());

            var draft = await db.AttendanceDrafts.Include(d => d.Members).SingleAsync();
            Assert.Equal(ServiceDate, draft.ServiceDate);
            Assert.Equal(ServiceType.SundayService, draft.ServiceType);
            Assert.Equal("Faith", draft.ServiceTheme);
            Assert.Null(draft.Visitors);
            Assert.Null(draft.Children);
            Assert.Null(draft.OfferingAmount);
            Assert.Equal(2, draft.Members.Count);
        }

        var roll = await host.Attendance.LoadRollAsync(ServiceDate, ServiceType.SundayService);

        Assert.True(roll.HasDraft);
        Assert.False(roll.HasExistingRecords);
        Assert.False(roll.HasSummaryValues);
        Assert.Equal("tester@example.com", roll.DraftLastModifiedByEmail);
        Assert.NotNull(roll.DraftLastModifiedUtc);
        Assert.Equal("Faith", roll.SavedTheme);
        Assert.Equal(AttendanceStatus.Present, roll.Records.Single(r => r.MemberId == bob.Id).Status);
        Assert.Equal("First visit", roll.Records.Single(r => r.MemberId == bob.Id).Notes);
        Assert.Equal(AttendanceStatus.Excused, roll.Records.Single(r => r.MemberId == zoe.Id).Status);
        Assert.Equal("Travelling", roll.Records.Single(r => r.MemberId == zoe.Id).Notes);
    }

    [Fact]
    public async Task SaveDraft_UpdatesExistingDraft_AndReplacesMemberRowsWithoutDuplicates()
    {
        await using var host = await TestHost.CreateAsync();
        await host.SignInAsync();
        var bob = await host.AddMemberAsync("Bob", "Adams", Member.Gender.Male, phone: "0244000002");
        var zoe = await host.AddMemberAsync("Zoe", "Zulu", Member.Gender.Female, phone: "0244000001");

        await host.Attendance.SaveDraftAsync(BuildDraftRequest(
            ServiceDate,
            ServiceType.SundayService,
            [
                new AttendanceEntry(bob.Id, AttendanceStatus.Present, "First"),
                new AttendanceEntry(zoe.Id, AttendanceStatus.Present, "Second")
            ],
            theme: "First theme"));
        await host.Attendance.SaveDraftAsync(BuildDraftRequest(
            ServiceDate,
            ServiceType.SundayService,
            [
                new AttendanceEntry(bob.Id, AttendanceStatus.Absent, "Changed")
            ],
            theme: "Second theme",
            visitors: 2,
            children: 3,
            offering: 10m));

        await using (var db = host.NewContext())
        {
            var draft = await db.AttendanceDrafts.Include(d => d.Members).SingleAsync();
            Assert.Equal("Second theme", draft.ServiceTheme);
            Assert.Equal(2, draft.Visitors);
            Assert.Equal(3, draft.Children);
            Assert.Equal(10m, draft.OfferingAmount);
            var member = Assert.Single(draft.Members);
            Assert.Equal(bob.Id, member.MemberId);
            Assert.Equal(AttendanceStatus.Absent, member.Status);
            Assert.Equal("Changed", member.Notes);
        }

        var roll = await host.Attendance.LoadRollAsync(ServiceDate, ServiceType.SundayService);
        Assert.True(roll.HasSummaryValues);
        Assert.Equal(2, roll.SavedVisitors);
        Assert.Equal("Second theme", roll.SavedTheme);
    }

    [Fact]
    public async Task FinaliseSave_ConsumesDraft_AndWritesOfficialAttendanceAndSummary()
    {
        await using var host = await TestHost.CreateAsync();
        await host.SignInAsync();
        var bob = await host.AddMemberAsync("Bob", "Adams", Member.Gender.Male, phone: "0244000002");
        var zoe = await host.AddMemberAsync("Zoe", "Zulu", Member.Gender.Female, phone: "0244000001");

        await host.Attendance.SaveDraftAsync(BuildDraftRequest(
            ServiceDate,
            ServiceType.SundayService,
            [
                new AttendanceEntry(bob.Id, AttendanceStatus.Present, "Draft note"),
                new AttendanceEntry(zoe.Id, AttendanceStatus.Absent, null)
            ],
            theme: "Draft theme"));

        await host.Attendance.SaveAsync(BuildRequest(
            ServiceDate,
            ServiceType.SundayService,
            [
                new AttendanceEntry(bob.Id, AttendanceStatus.Present, "Final note"),
                new AttendanceEntry(zoe.Id, AttendanceStatus.Present, null)
            ],
            visitors: 1,
            children: 2,
            offering: 30m,
            theme: "Final theme"));

        await using (var db = host.NewContext())
        {
            Assert.Equal(0, await db.AttendanceDrafts.CountAsync());
            Assert.Equal(0, await db.AttendanceDraftMembers.CountAsync());

            var rows = await db.Attendances.ToListAsync();
            Assert.Equal(2, rows.Count);
            Assert.Equal("Final note", rows.Single(r => r.MemberId == bob.Id).Notes);
            Assert.Equal(AttendanceStatus.Present, rows.Single(r => r.MemberId == zoe.Id).Status);

            var summary = await db.ChurchAttendanceSummaries.SingleAsync();
            Assert.Equal(2, summary.TotalPresent);
            Assert.Equal(1, summary.Visitors);
            Assert.Equal(2, summary.Children);
            Assert.Equal(30m, summary.OfferingAmount);
            Assert.Equal("Final theme", summary.ServiceTheme);
        }

        var roll = await host.Attendance.LoadRollAsync(ServiceDate, ServiceType.SundayService);
        Assert.False(roll.HasDraft);
        Assert.True(roll.HasExistingRecords);
        Assert.Equal("Final theme", roll.SavedTheme);
    }

    [Fact]
    public async Task SaveDraft_RejectsInvalidRequests_WithoutWritingDraft()
    {
        await using var host = await TestHost.CreateAsync();
        await host.SignInAsync();
        var bob = await host.AddMemberAsync("Bob", "Adams", Member.Gender.Male, phone: "0244000002");
        var entry = new AttendanceEntry(bob.Id, AttendanceStatus.Present, null);
        var validDate = DateTime.Today.AddDays(-1);

        await Assert.ThrowsAsync<ArgumentException>(() => host.Attendance.SaveDraftAsync(
            BuildDraftRequest(DateTime.Today.AddDays(1), ServiceType.SundayService, [entry])));
        await Assert.ThrowsAsync<ArgumentException>(() => host.Attendance.SaveDraftAsync(
            BuildDraftRequest(validDate, (ServiceType)999, [entry])));
        await Assert.ThrowsAsync<ArgumentException>(() => host.Attendance.SaveDraftAsync(
            BuildDraftRequest(validDate, ServiceType.SundayService, [entry], visitors: -1)));
        await Assert.ThrowsAsync<ArgumentException>(() => host.Attendance.SaveDraftAsync(
            BuildDraftRequest(validDate, ServiceType.SundayService, [entry], children: -1)));
        await Assert.ThrowsAsync<ArgumentException>(() => host.Attendance.SaveDraftAsync(
            BuildDraftRequest(validDate, ServiceType.SundayService, [entry], offering: -0.01m)));
        await Assert.ThrowsAsync<ArgumentException>(() => host.Attendance.SaveDraftAsync(
            BuildDraftRequest(validDate, ServiceType.SundayService, [entry], theme: new string('t', AttendanceService.MaxThemeLength + 1))));
        await Assert.ThrowsAsync<ArgumentException>(() => host.Attendance.SaveDraftAsync(
            BuildDraftRequest(validDate, ServiceType.SundayService, [new AttendanceEntry(bob.Id, AttendanceStatus.Present, new string('n', AttendanceService.MaxNotesLength + 1))])));

        await using var db = host.NewContext();
        Assert.Equal(0, await db.AttendanceDrafts.CountAsync());
        Assert.Equal(0, await db.AttendanceDraftMembers.CountAsync());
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

    private static VisitorSaveRequest BuildVisitorRequest(
        DateTime date,
        ServiceType serviceType,
        string fullName,
        string? id = null,
        bool isChurchMember = false,
        string? congregationName = null,
        bool? attendsOtherChurch = false,
        string? otherChurchName = null,
        VisitorPurpose purpose = VisitorPurpose.ToWorship,
        string? address = null,
        string? contact = null) => new()
        {
            Id = id,
            ServiceDate = date,
            ServiceType = serviceType,
            FullName = fullName,
            ResidentialAddress = address,
            IsChurchMember = isChurchMember,
            CongregationName = congregationName,
            AttendsOtherChurch = isChurchMember ? null : attendsOtherChurch,
            OtherChurchName = otherChurchName,
            Purpose = purpose,
            Contact = contact
        };

    [Fact]
    public async Task SaveVisitor_NormalizesFields_WritesAuditAndMakesRollUseVisitorDetails()
    {
        await using var host = await TestHost.CreateAsync();
        var userId = await host.SignInAsync();
        var before = DateTime.UtcNow.AddSeconds(-2);

        var saved = await host.Attendance.SaveVisitorAsync(BuildVisitorRequest(
            ServiceDate,
            ServiceType.SundayService,
            "  Ama Visitor  ",
            isChurchMember: true,
            congregationName: "  Kasoa Congregation  ",
            attendsOtherChurch: true,
            otherChurchName: " should be ignored ",
            purpose: VisitorPurpose.ToWorship,
            address: "  12 Test Road  ",
            contact: "  0244000099  "));
        var after = DateTime.UtcNow.AddSeconds(2);

        Assert.Equal("Ama Visitor", saved.FullName);
        Assert.Equal("12 Test Road", saved.ResidentialAddress);
        Assert.Equal("0244000099", saved.Contact);
        Assert.True(saved.IsChurchMember);
        Assert.Equal("Kasoa Congregation", saved.CongregationName);
        Assert.Null(saved.AttendsOtherChurch);
        Assert.Null(saved.OtherChurchName);
        Assert.Equal(VisitorPurpose.ToWorship, saved.Purpose);
        Assert.False(saved.SyncStatus);
        Assert.False(saved.IsDeleted);
        Assert.Equal(userId, saved.RecordedByUserId);
        Assert.Equal(userId, saved.LastModifiedByUserId);
        Assert.InRange(saved.RecordedAt, before, after);
        Assert.InRange(saved.LastModified, before, after);

        await host.Attendance.SaveVisitorAsync(BuildVisitorRequest(
            ServiceDate,
            ServiceType.SundayService,
            "  Kofi Guest  ",
            isChurchMember: false,
            attendsOtherChurch: true,
            otherChurchName: "  Grace Chapel  ",
            purpose: VisitorPurpose.ToVisit));

        var visitors = await host.Attendance.GetVisitorsAsync(ServiceDate, ServiceType.SundayService);
        Assert.Equal(2, visitors.Count);
        Assert.Equal(["Ama Visitor", "Kofi Guest"], visitors.Select(v => v.FullName).ToArray());

        var other = visitors[1];
        Assert.False(other.IsChurchMember);
        Assert.Null(other.CongregationName);
        Assert.True(other.AttendsOtherChurch);
        Assert.Equal("Grace Chapel", other.OtherChurchName);
        Assert.Equal(VisitorPurpose.ToVisit, other.Purpose);

        var roll = await host.Attendance.LoadRollAsync(ServiceDate, ServiceType.SundayService);
        Assert.True(roll.HasVisitorRecords);
        Assert.True(roll.HasSummaryValues);
        Assert.Equal(2, roll.SavedVisitors);
        Assert.Equal(2, roll.Visitors.Count);
        Assert.Equal("Ama Visitor", roll.Visitors[0].FullName);

        // Details are scoped to the exact service date and type.
        var otherService = await host.Attendance.LoadRollAsync(ServiceDate, ServiceType.WednesdayPrayer);
        Assert.False(otherService.HasVisitorRecords);
        Assert.Empty(otherService.Visitors);
        Assert.Equal(0, otherService.SavedVisitors);
    }

    [Fact]
    public async Task SaveVisitor_RejectsInvalidRequests_WithoutWritingRows()
    {
        await using var host = await TestHost.CreateAsync();
        await host.SignInAsync();
        var validDate = DateTime.Today.AddDays(-1);

        await Assert.ThrowsAsync<ArgumentException>(() => host.Attendance.SaveVisitorAsync(
            BuildVisitorRequest(DateTime.Today.AddDays(1), ServiceType.SundayService, "Future Visitor")));
        await Assert.ThrowsAsync<ArgumentException>(() => host.Attendance.SaveVisitorAsync(
            BuildVisitorRequest(validDate, (ServiceType)999, "Bad Service")));
        await Assert.ThrowsAsync<ArgumentException>(() => host.Attendance.SaveVisitorAsync(
            BuildVisitorRequest(validDate, ServiceType.SundayService, "   ")));
        await Assert.ThrowsAsync<ArgumentException>(() => host.Attendance.SaveVisitorAsync(
            BuildVisitorRequest(validDate, ServiceType.SundayService, "Member Without Congregation",
                isChurchMember: true, congregationName: "  ")));
        await Assert.ThrowsAsync<ArgumentException>(() => host.Attendance.SaveVisitorAsync(
            BuildVisitorRequest(validDate, ServiceType.SundayService, "Unknown Other Church",
                isChurchMember: false, attendsOtherChurch: null)));
        await Assert.ThrowsAsync<ArgumentException>(() => host.Attendance.SaveVisitorAsync(
            BuildVisitorRequest(validDate, ServiceType.SundayService, "Other Church Missing Name",
                isChurchMember: false, attendsOtherChurch: true, otherChurchName: " ")));
        await Assert.ThrowsAsync<ArgumentException>(() => host.Attendance.SaveVisitorAsync(
            BuildVisitorRequest(validDate, ServiceType.SundayService, "Bad Purpose",
                purpose: (VisitorPurpose)99)));
        await Assert.ThrowsAsync<ArgumentException>(() => host.Attendance.SaveVisitorAsync(
            BuildVisitorRequest(validDate, ServiceType.SundayService,
                new string('n', AttendanceService.MaxVisitorNameLength + 1))));
        await Assert.ThrowsAsync<ArgumentException>(() => host.Attendance.SaveVisitorAsync(
            BuildVisitorRequest(validDate, ServiceType.SundayService, "Long Address",
                address: new string('a', AttendanceService.MaxVisitorAddressLength + 1))));
        await Assert.ThrowsAsync<ArgumentException>(() => host.Attendance.SaveVisitorAsync(
            BuildVisitorRequest(validDate, ServiceType.SundayService, "Long Contact",
                contact: new string('c', AttendanceService.MaxVisitorContactLength + 1))));

        await using var db = host.NewContext();
        Assert.Equal(0, await db.Visitors.CountAsync());
    }

    [Fact]
    public async Task UpdateAndDeleteVisitor_PreserveHistory_AndKeepSummaryVisitorCountInStep()
    {
        await using var host = await TestHost.CreateAsync();
        var currentUserId = await host.SignInAsync();
        var first = await host.Attendance.SaveVisitorAsync(BuildVisitorRequest(
            ServiceDate,
            ServiceType.SundayService,
            "Ama Visitor",
            isChurchMember: true,
            congregationName: "Kasoa Congregation"));
        var second = await host.Attendance.SaveVisitorAsync(BuildVisitorRequest(
            ServiceDate,
            ServiceType.SundayService,
            "Kofi Guest",
            isChurchMember: false,
            attendsOtherChurch: false,
            purpose: VisitorPurpose.ToVisit));

        // Finalising uses the recorded visitor details instead of a stale/manual count.
        await host.Attendance.SaveAsync(BuildRequest(
            ServiceDate,
            ServiceType.SundayService,
            [],
            visitors: 99));

        var oldTime = new DateTime(2024, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        await using (var setup = host.NewContext())
        {
            var summary = await setup.ChurchAttendanceSummaries.SingleAsync();
            Assert.Equal(2, summary.Visitors);

            var visitor = await setup.Visitors.SingleAsync(v => v.Id == first.Id);
            visitor.RecordedAt = oldTime;
            visitor.LastModified = oldTime;
            visitor.RecordedByUserId = "original-recorder";
            visitor.LastModifiedByUserId = "original-user";
            visitor.SyncStatus = true;
            summary.SummaryLastModified = oldTime;
            summary.SummarySyncStatus = true;
            summary.LastModifiedByUserId = "original-user";
            await setup.SaveChangesAsync();
        }

        var updated = await host.Attendance.SaveVisitorAsync(BuildVisitorRequest(
            ServiceDate,
            ServiceType.SundayService,
            "Ama Updated",
            id: first.Id,
            isChurchMember: false,
            attendsOtherChurch: true,
            otherChurchName: "Grace Chapel",
            purpose: VisitorPurpose.ToVisit,
            contact: "0200000000"));

        Assert.Equal(first.Id, updated.Id);
        Assert.Equal("original-recorder", updated.RecordedByUserId);
        Assert.Equal(currentUserId, updated.LastModifiedByUserId);
        Assert.True(updated.LastModified > oldTime);
        Assert.False(updated.SyncStatus);
        Assert.Equal("Ama Updated", updated.FullName);
        Assert.False(updated.IsChurchMember);
        Assert.Null(updated.CongregationName);
        Assert.True(updated.AttendsOtherChurch);
        Assert.Equal("Grace Chapel", updated.OtherChurchName);

        await using (var db = host.NewContext())
        {
            var summary = await db.ChurchAttendanceSummaries.SingleAsync();
            Assert.Equal(2, summary.Visitors);
            // An edit does not change the count, so the summary is left untouched.
            Assert.True(summary.SummarySyncStatus);
            var stored = await db.Visitors.SingleAsync(v => v.Id == first.Id);
            Assert.Equal("original-recorder", stored.RecordedByUserId);
            Assert.Equal(currentUserId, stored.LastModifiedByUserId);
        }

        // Adding another visitor updates an existing summary's count too.
        await host.Attendance.SaveVisitorAsync(BuildVisitorRequest(
            ServiceDate,
            ServiceType.SundayService,
            "Third Visitor"));
        await using (var db = host.NewContext())
        {
            var summary = await db.ChurchAttendanceSummaries.SingleAsync();
            Assert.Equal(3, summary.Visitors);
            Assert.False(summary.SummarySyncStatus);
            Assert.Equal(currentUserId, summary.LastModifiedByUserId);
        }

        await host.Attendance.DeleteVisitorAsync(second.Id);
        await using (var db = host.NewContext())
        {
            var deleted = await db.Visitors.SingleAsync(v => v.Id == second.Id);
            Assert.True(deleted.IsDeleted);
            Assert.False(deleted.SyncStatus);
            Assert.Equal(currentUserId, deleted.LastModifiedByUserId);

            var summary = await db.ChurchAttendanceSummaries.SingleAsync();
            Assert.Equal(2, summary.Visitors);
            Assert.False(summary.SummarySyncStatus);
        }

        var active = await host.Attendance.GetVisitorsAsync(ServiceDate, ServiceType.SundayService);
        Assert.Equal(2, active.Count);
        Assert.DoesNotContain(active, v => v.Id == second.Id);

        // Remove the remaining visitors; the summary count goes to 0 and tombstones keep
        // the service marked as details-managed rather than falling back to a legacy count.
        await host.Attendance.DeleteVisitorAsync(first.Id);
        await host.Attendance.DeleteVisitorAsync(active.Single(v => v.FullName == "Third Visitor").Id);

        var roll = await host.Attendance.LoadRollAsync(ServiceDate, ServiceType.SundayService);
        Assert.True(roll.HasVisitorRecords);
        Assert.Empty(roll.Visitors);
        Assert.Equal(0, roll.SavedVisitors);

        await using (var db = host.NewContext())
        {
            Assert.Equal(3, await db.Visitors.CountAsync());
            Assert.All(await db.Visitors.ToListAsync(), v => Assert.True(v.IsDeleted));
            Assert.Equal(0, (await db.ChurchAttendanceSummaries.SingleAsync()).Visitors);
        }
    }

    [Fact]
    public async Task DraftSave_CanOverlapRollAndVisitorReads_WithoutContextRace()
    {
        await using var host = await TestHost.CreateAsync();
        await host.SignInAsync();
        var member = await host.AddMemberAsync("Ama", "Owusu", Member.Gender.Female, phone: "0244000099");

        var save = host.Attendance.SaveDraftAsync(BuildDraftRequest(
            ServiceDate,
            ServiceType.SundayService,
            [new AttendanceEntry(member.Id, AttendanceStatus.Present, "note")]));
        var roll = host.Attendance.LoadRollAsync(ServiceDate, ServiceType.SundayService);
        var visitors = host.Attendance.GetVisitorsAsync(ServiceDate, ServiceType.SundayService);

        await Task.WhenAll(save, roll, visitors);

        var saved = await save;
        var loaded = await roll;
        Assert.NotNull(saved.LastModifiedByEmail);
        Assert.Contains(loaded.Records, record => record.MemberId == member.Id);
        Assert.Empty(await visitors);

        await using var db = host.NewContext();
        Assert.Equal(1, await db.AttendanceDrafts.CountAsync());
    }
}
