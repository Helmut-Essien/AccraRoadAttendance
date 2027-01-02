using AccraRoadAttendance.Data;
using AccraRoadAttendance.Models;
using AccraRoadAttendance.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace AccraRoadAttendance.Tests;

public class SyncServiceTests
{
    private static readonly DateTime ServiceDate = new(2026, 11, 15);

    [Fact]
    public async Task SyncOnce_PushesLocalRowsOnline_AndKeepsAttendanceDraftsLocalOnly()
    {
        await using var host = await TwoDatabaseSyncHost.CreateAsync();
        var modified = DateTime.UtcNow.AddMinutes(-2);

        var member = new Member
        {
            Id = "member-push",
            FirstName = "Kofi",
            LastName = "Mensah",
            OtherNames = "Kwame",
            Sex = Member.Gender.Male,
            PhoneNumber = "0244000011",
            Email = "kofi.push@example.com",
            MembershipStartDate = new DateTime(2020, 1, 1),
            IsActive = true,
            LastModified = modified,
            SyncStatus = false
        };
        host.Local.Members.Add(member);
        host.Local.Attendances.Add(new Attendance
        {
            Id = "attendance-push",
            MemberId = member.Id,
            Member = null!,
            ServiceDate = ServiceDate,
            ServiceType = ServiceType.SundayService,
            Status = AttendanceStatus.Present,
            Notes = "Local push",
            RecordedAt = modified,
            AttendanceLastModified = modified,
            AttendanceSyncStatus = false,
            RecordedByUserId = "user-1",
            LastModifiedByUserId = "user-1"
        });
        host.Local.ChurchAttendanceSummaries.Add(new ChurchAttendanceSummary
        {
            SummaryDate = ServiceDate,
            ServiceType = ServiceType.SundayService,
            TotalPresent = 1,
            TotalMalePresent = 1,
            TotalFemalePresent = 0,
            TotalMembers = 1,
            Visitors = 2,
            Children = 3,
            OfferingAmount = 45.50m,
            ServiceTheme = "Push theme",
            SummaryLastModified = modified,
            SummarySyncStatus = false,
            RecordedByUserId = "user-1",
            LastModifiedByUserId = "user-1"
        });
        host.Local.AttendanceDrafts.Add(new AttendanceDraft
        {
            Id = "draft-local",
            ServiceDate = ServiceDate.AddDays(1),
            ServiceType = ServiceType.WednesdayPrayer,
            ServiceTheme = "Draft only"
        });
        await host.Local.SaveChangesAsync();
        host.Local.ChangeTracker.Clear();

        host.Sync.SyncOnce();

        Assert.Equal(0, host.Sync.FailedRowCount);
        Assert.Equal(0, host.Sync.ConflictCount);

        await using (var online = host.NewOnlineContext())
        {
            var onlineMember = await online.Members.SingleAsync(m => m.Id == member.Id);
            Assert.Equal("Kofi", onlineMember.FirstName);
            Assert.Equal("Mensah", onlineMember.LastName);
            Assert.Equal("Kwame", onlineMember.OtherNames);

            var onlineAttendance = await online.Attendances.SingleAsync(a => a.Id == "attendance-push");
            Assert.Equal(AttendanceStatus.Present, onlineAttendance.Status);
            Assert.Equal("Local push", onlineAttendance.Notes);
            Assert.True(onlineAttendance.AttendanceSyncStatus);

            var onlineSummary = await online.ChurchAttendanceSummaries.SingleAsync();
            Assert.Equal(1, onlineSummary.TotalPresent);
            Assert.Equal(45.50m, onlineSummary.OfferingAmount);
            Assert.True(onlineSummary.SummarySyncStatus);
        }

        await using (var local = host.NewLocalContext())
        {
            Assert.True((await local.Members.SingleAsync(m => m.Id == member.Id)).SyncStatus);
            Assert.True((await local.Attendances.SingleAsync(a => a.Id == "attendance-push")).AttendanceSyncStatus);
            Assert.True((await local.ChurchAttendanceSummaries.SingleAsync()).SummarySyncStatus);
            Assert.True(await local.AttendanceDrafts.AnyAsync(d => d.Id == "draft-local"));
            Assert.NotNull(await local.SyncMetadata.SingleOrDefaultAsync(m => m.Key == "LastSyncTime"));
        }
    }

    [Fact]
    public async Task SyncOnce_PullsOnlyOnlineMembersChangedSinceWatermark_PlusRecentAttendanceAndSummary()
    {
        var watermark = new DateTime(2026, 1, 10, 12, 0, 0, DateTimeKind.Utc);
        await using var host = await TwoDatabaseSyncHost.CreateAsync(lastSyncTime: watermark);

        host.Online.Members.AddRange(
            new Member
            {
                Id = "member-old",
                FirstName = "Old",
                LastName = "Unchanged",
                Sex = Member.Gender.Male,
                PhoneNumber = "0244000021",
                Email = "old.unchanged@example.com",
                MembershipStartDate = new DateTime(2019, 1, 1),
                LastModified = watermark.AddDays(-1),
                SyncStatus = true
            },
            new Member
            {
                Id = "member-new",
                FirstName = "New",
                LastName = "Changed",
                Sex = Member.Gender.Female,
                PhoneNumber = "0244000022",
                Email = "new.changed@example.com",
                MembershipStartDate = new DateTime(2020, 1, 1),
                LastModified = watermark.AddMinutes(5),
                SyncStatus = true
            });
        host.Online.Attendances.Add(new Attendance
        {
            Id = "attendance-pull",
            MemberId = "member-new",
            Member = null!,
            ServiceDate = ServiceDate,
            ServiceType = ServiceType.SundayService,
            Status = AttendanceStatus.Present,
            Notes = "Pulled row",
            RecordedAt = watermark.AddMinutes(6),
            AttendanceLastModified = watermark.AddMinutes(6),
            AttendanceSyncStatus = false,
            RecordedByUserId = "online-user",
            LastModifiedByUserId = "online-user"
        });
        host.Online.ChurchAttendanceSummaries.Add(new ChurchAttendanceSummary
        {
            SummaryDate = ServiceDate,
            ServiceType = ServiceType.SundayService,
            TotalPresent = 1,
            TotalMalePresent = 0,
            TotalFemalePresent = 1,
            TotalMembers = 1,
            Visitors = 0,
            Children = 0,
            OfferingAmount = 20m,
            ServiceTheme = "Pulled theme",
            SummaryLastModified = watermark.AddMinutes(7),
            SummarySyncStatus = false,
            RecordedByUserId = "online-user",
            LastModifiedByUserId = "online-user"
        });
        await host.Online.SaveChangesAsync();
        host.Online.ChangeTracker.Clear();

        host.Sync.SyncOnce();

        Assert.Equal(0, host.Sync.FailedRowCount);
        Assert.Equal(0, host.Sync.ConflictCount);

        await using var local = host.NewLocalContext();
        Assert.NotNull(await local.Members.SingleOrDefaultAsync(m => m.Id == "member-new"));
        Assert.Null(await local.Members.SingleOrDefaultAsync(m => m.Id == "member-old"));
        Assert.True((await local.Members.SingleAsync(m => m.Id == "member-new")).SyncStatus);

        var attendance = await local.Attendances.SingleAsync(a => a.Id == "attendance-pull");
        Assert.True(attendance.AttendanceSyncStatus);
        Assert.Equal("Pulled row", attendance.Notes);

        var summary = await local.ChurchAttendanceSummaries.SingleAsync();
        Assert.True(summary.SummarySyncStatus);
        Assert.Equal("Pulled theme", summary.ServiceTheme);
    }

    [Fact]
    public async Task SyncOnce_PushesUpdatesToExistingOnlineRows_AndIsIdempotent()
    {
        await using var host = await TwoDatabaseSyncHost.CreateAsync();
        var oldTime = DateTime.UtcNow.AddMinutes(-10);
        var newTime = DateTime.UtcNow.AddMinutes(-5);

        host.Online.Members.Add(new Member
        {
            Id = "member-update",
            FirstName = "Online",
            LastName = "Old",
            Sex = Member.Gender.Male,
            PhoneNumber = "0244000031",
            Email = "update@example.com",
            MembershipStartDate = new DateTime(2020, 1, 1),
            LastModified = oldTime,
            SyncStatus = true
        });
        host.Online.Attendances.Add(new Attendance
        {
            Id = "attendance-update",
            MemberId = "member-update",
            Member = null!,
            ServiceDate = ServiceDate,
            ServiceType = ServiceType.SundayService,
            Status = AttendanceStatus.Absent,
            Notes = "Online old",
            RecordedAt = oldTime,
            AttendanceLastModified = oldTime,
            AttendanceSyncStatus = true,
            RecordedByUserId = "user-1",
            LastModifiedByUserId = "user-1"
        });
        host.Online.ChurchAttendanceSummaries.Add(new ChurchAttendanceSummary
        {
            SummaryDate = ServiceDate,
            ServiceType = ServiceType.SundayService,
            TotalPresent = 0,
            TotalMembers = 1,
            ServiceTheme = "Online old theme",
            SummaryLastModified = oldTime,
            SummarySyncStatus = true,
            RecordedByUserId = "user-1",
            LastModifiedByUserId = "user-1"
        });
        await host.Online.SaveChangesAsync();
        host.Online.ChangeTracker.Clear();

        host.Local.Members.Add(new Member
        {
            Id = "member-update",
            FirstName = "Local",
            LastName = "New",
            Sex = Member.Gender.Male,
            PhoneNumber = "0244000031",
            Email = "update@example.com",
            MembershipStartDate = new DateTime(2020, 1, 1),
            LastModified = newTime,
            SyncStatus = false
        });
        host.Local.Attendances.Add(new Attendance
        {
            Id = "attendance-update",
            MemberId = "member-update",
            Member = null!,
            ServiceDate = ServiceDate,
            ServiceType = ServiceType.SundayService,
            Status = AttendanceStatus.Present,
            Notes = "Local new",
            RecordedAt = oldTime,
            AttendanceLastModified = newTime,
            AttendanceSyncStatus = false,
            RecordedByUserId = "user-1",
            LastModifiedByUserId = "user-1"
        });
        host.Local.ChurchAttendanceSummaries.Add(new ChurchAttendanceSummary
        {
            SummaryDate = ServiceDate,
            ServiceType = ServiceType.SundayService,
            TotalPresent = 1,
            TotalMembers = 1,
            ServiceTheme = "Local new theme",
            SummaryLastModified = newTime,
            SummarySyncStatus = false,
            RecordedByUserId = "user-1",
            LastModifiedByUserId = "user-1"
        });
        await host.Local.SaveChangesAsync();
        host.Local.ChangeTracker.Clear();

        host.Sync.SyncOnce();

        Assert.Equal(0, host.Sync.FailedRowCount);
        Assert.Equal(0, host.Sync.ConflictCount);

        await using (var online = host.NewOnlineContext())
        {
            var member = await online.Members.SingleAsync(m => m.Id == "member-update");
            Assert.Equal("Local", member.FirstName);
            Assert.Equal("New", member.LastName);

            var attendance = await online.Attendances.SingleAsync(a => a.Id == "attendance-update");
            Assert.Equal(AttendanceStatus.Present, attendance.Status);
            Assert.Equal("Local new", attendance.Notes);

            var summary = await online.ChurchAttendanceSummaries.SingleAsync();
            Assert.Equal(1, summary.TotalPresent);
            Assert.Equal("Local new theme", summary.ServiceTheme);
        }

        await using (var local = host.NewLocalContext())
        {
            Assert.True((await local.Members.SingleAsync()).SyncStatus);
            Assert.True((await local.Attendances.SingleAsync()).AttendanceSyncStatus);
            Assert.True((await local.ChurchAttendanceSummaries.SingleAsync()).SummarySyncStatus);
        }

        host.Sync.SyncOnce();
        Assert.Equal(0, host.Sync.FailedRowCount);
        Assert.Equal(0, host.Sync.ConflictCount);
    }

    [Fact]
    public async Task SyncOnce_PullsUpdatesToSyncedLocalRows_KeepingLocalAttendanceId()
    {
        var watermark = new DateTime(2026, 1, 10, 12, 0, 0, DateTimeKind.Utc);
        var localTime = watermark.AddMinutes(-30);
        var onlineTime = watermark.AddMinutes(10);
        await using var host = await TwoDatabaseSyncHost.CreateAsync(lastSyncTime: watermark);

        host.Local.Members.Add(new Member
        {
            Id = "member-pull-update",
            FirstName = "Local",
            LastName = "Old",
            Sex = Member.Gender.Male,
            PhoneNumber = "0244000041",
            Email = "pull-update@example.com",
            MembershipStartDate = new DateTime(2020, 1, 1),
            LastModified = localTime,
            SyncStatus = true
        });
        host.Local.Attendances.Add(new Attendance
        {
            Id = "local-attendance-id",
            MemberId = "member-pull-update",
            Member = null!,
            ServiceDate = ServiceDate,
            ServiceType = ServiceType.SundayService,
            Status = AttendanceStatus.Absent,
            Notes = "Local old",
            RecordedAt = localTime,
            AttendanceLastModified = localTime,
            AttendanceSyncStatus = true,
            RecordedByUserId = "local-user",
            LastModifiedByUserId = "local-user"
        });
        host.Local.ChurchAttendanceSummaries.Add(new ChurchAttendanceSummary
        {
            SummaryDate = ServiceDate,
            ServiceType = ServiceType.SundayService,
            TotalPresent = 0,
            TotalMembers = 1,
            ServiceTheme = "Local old theme",
            SummaryLastModified = localTime,
            SummarySyncStatus = true,
            RecordedByUserId = "local-user",
            LastModifiedByUserId = "local-user"
        });
        await host.Local.SaveChangesAsync();
        host.Local.ChangeTracker.Clear();

        host.Online.Members.Add(new Member
        {
            Id = "member-pull-update",
            FirstName = "Online",
            LastName = "New",
            Sex = Member.Gender.Male,
            PhoneNumber = "0244000041",
            Email = "pull-update@example.com",
            MembershipStartDate = new DateTime(2020, 1, 1),
            LastModified = onlineTime,
            SyncStatus = true
        });
        host.Online.Attendances.Add(new Attendance
        {
            Id = "online-attendance-id",
            MemberId = "member-pull-update",
            Member = null!,
            ServiceDate = ServiceDate,
            ServiceType = ServiceType.SundayService,
            Status = AttendanceStatus.Present,
            Notes = "Online update",
            RecordedAt = localTime,
            AttendanceLastModified = onlineTime,
            AttendanceSyncStatus = false,
            RecordedByUserId = "online-user",
            LastModifiedByUserId = "online-user"
        });
        host.Online.ChurchAttendanceSummaries.Add(new ChurchAttendanceSummary
        {
            SummaryDate = ServiceDate,
            ServiceType = ServiceType.SundayService,
            TotalPresent = 1,
            TotalMembers = 1,
            ServiceTheme = "Online new theme",
            SummaryLastModified = onlineTime,
            SummarySyncStatus = false,
            RecordedByUserId = "online-user",
            LastModifiedByUserId = "online-user"
        });
        await host.Online.SaveChangesAsync();
        host.Online.ChangeTracker.Clear();

        host.Sync.SyncOnce();

        Assert.Equal(0, host.Sync.FailedRowCount);
        Assert.Equal(0, host.Sync.ConflictCount);

        await using var local = host.NewLocalContext();
        var member = await local.Members.SingleAsync(m => m.Id == "member-pull-update");
        Assert.Equal("Online", member.FirstName);
        Assert.Equal("New", member.LastName);
        Assert.True(member.SyncStatus);

        var attendance = await local.Attendances.SingleAsync();
        Assert.Equal("local-attendance-id", attendance.Id);
        Assert.Equal("Online update", attendance.Notes);
        Assert.Equal(AttendanceStatus.Present, attendance.Status);
        Assert.True(attendance.AttendanceSyncStatus);

        var summary = await local.ChurchAttendanceSummaries.SingleAsync();
        Assert.Equal(1, summary.TotalPresent);
        Assert.Equal("Online new theme", summary.ServiceTheme);
        Assert.True(summary.SummarySyncStatus);
    }

    [Fact]
    public async Task SyncOnce_PreservesLocalUnsyncedEdits_AndCountsConflictsOnce()
    {
        var watermark = new DateTime(2026, 1, 10, 12, 0, 0, DateTimeKind.Utc);
        var localTime = watermark.AddMinutes(5);
        var onlineTime = watermark.AddMinutes(20);
        await using var host = await TwoDatabaseSyncHost.CreateAsync(lastSyncTime: watermark);

        host.Local.Members.Add(new Member
        {
            Id = "member-conflict",
            FirstName = "Local",
            LastName = "Member",
            Sex = Member.Gender.Male,
            PhoneNumber = "0244000051",
            Email = "conflict@example.com",
            MembershipStartDate = new DateTime(2020, 1, 1),
            LastModified = watermark.AddDays(-1),
            SyncStatus = true
        });
        host.Local.Attendances.Add(new Attendance
        {
            Id = "attendance-conflict",
            MemberId = "member-conflict",
            Member = null!,
            ServiceDate = ServiceDate,
            ServiceType = ServiceType.SundayService,
            Status = AttendanceStatus.Present,
            Notes = "Local edit kept",
            RecordedAt = localTime,
            AttendanceLastModified = localTime,
            AttendanceSyncStatus = false,
            RecordedByUserId = "local-user",
            LastModifiedByUserId = "local-user"
        });
        host.Local.ChurchAttendanceSummaries.Add(new ChurchAttendanceSummary
        {
            SummaryDate = ServiceDate,
            ServiceType = ServiceType.SundayService,
            TotalPresent = 1,
            TotalMembers = 1,
            ServiceTheme = "Local theme kept",
            SummaryLastModified = localTime,
            SummarySyncStatus = false,
            RecordedByUserId = "local-user",
            LastModifiedByUserId = "local-user"
        });
        await host.Local.SaveChangesAsync();
        host.Local.ChangeTracker.Clear();

        host.Online.Members.Add(new Member
        {
            Id = "member-conflict",
            FirstName = "Local",
            LastName = "Member",
            Sex = Member.Gender.Male,
            PhoneNumber = "0244000051",
            Email = "conflict@example.com",
            MembershipStartDate = new DateTime(2020, 1, 1),
            LastModified = watermark.AddDays(-1),
            SyncStatus = true
        });
        host.Online.Attendances.Add(new Attendance
        {
            Id = "attendance-conflict",
            MemberId = "member-conflict",
            Member = null!,
            ServiceDate = ServiceDate,
            ServiceType = ServiceType.SundayService,
            Status = AttendanceStatus.Absent,
            Notes = "Online edit",
            RecordedAt = onlineTime,
            AttendanceLastModified = onlineTime,
            AttendanceSyncStatus = false,
            RecordedByUserId = "online-user",
            LastModifiedByUserId = "online-user"
        });
        host.Online.ChurchAttendanceSummaries.Add(new ChurchAttendanceSummary
        {
            SummaryDate = ServiceDate,
            ServiceType = ServiceType.SundayService,
            TotalPresent = 0,
            TotalMembers = 1,
            ServiceTheme = "Online theme",
            SummaryLastModified = onlineTime,
            SummarySyncStatus = false,
            RecordedByUserId = "online-user",
            LastModifiedByUserId = "online-user"
        });
        await host.Online.SaveChangesAsync();
        host.Online.ChangeTracker.Clear();

        host.Sync.SyncOnce();

        Assert.Equal(0, host.Sync.FailedRowCount);
        Assert.Equal(2, host.Sync.ConflictCount);

        await using (var local = host.NewLocalContext())
        {
            var attendance = await local.Attendances.SingleAsync();
            Assert.Equal("Local edit kept", attendance.Notes);
            Assert.Equal(AttendanceStatus.Present, attendance.Status);
            Assert.False(attendance.AttendanceSyncStatus);

            var summary = await local.ChurchAttendanceSummaries.SingleAsync();
            Assert.Equal("Local theme kept", summary.ServiceTheme);
            Assert.False(summary.SummarySyncStatus);
        }

        await using (var online = host.NewOnlineContext())
        {
            var attendance = await online.Attendances.SingleAsync();
            Assert.Equal("Online edit", attendance.Notes);
            Assert.Equal(AttendanceStatus.Absent, attendance.Status);

            var summary = await online.ChurchAttendanceSummaries.SingleAsync();
            Assert.Equal("Online theme", summary.ServiceTheme);
        }
    }

    [Fact]
    public async Task SyncOnce_PushesAndPullsImportStagingRows()
    {
        await using var host = await TwoDatabaseSyncHost.CreateAsync();

        host.Local.MemberImportStaging.Add(new MemberImportStaging
        {
            Id = "local-issue",
            ImportBatchId = "batch-local",
            SourceFileName = "local.xlsx",
            SourceRowNumber = 2,
            FirstName = "Local",
            LastName = "Issue",
            LastModified = DateTime.UtcNow.AddMinutes(-5),
            SyncStatus = false
        });
        host.Online.MemberImportStaging.Add(new MemberImportStaging
        {
            Id = "online-issue",
            ImportBatchId = "batch-online",
            SourceFileName = "online.xlsx",
            SourceRowNumber = 3,
            FirstName = "Online",
            LastName = "Issue",
            LastModified = DateTime.UtcNow.AddMinutes(-4),
            SyncStatus = false
        });
        await host.Local.SaveChangesAsync();
        await host.Online.SaveChangesAsync();
        host.Local.ChangeTracker.Clear();
        host.Online.ChangeTracker.Clear();

        host.Sync.SyncOnce();

        Assert.Equal(0, host.Sync.FailedRowCount);
        Assert.Equal(0, host.Sync.ConflictCount);

        await using (var online = host.NewOnlineContext())
        {
            var pushed = await online.MemberImportStaging.SingleAsync(i => i.Id == "local-issue");
            Assert.Equal("batch-local", pushed.ImportBatchId);
        }

        await using (var local = host.NewLocalContext())
        {
            var pushed = await local.MemberImportStaging.SingleAsync(i => i.Id == "local-issue");
            Assert.True(pushed.SyncStatus);

            var pulled = await local.MemberImportStaging.SingleAsync(i => i.Id == "online-issue");
            Assert.Equal("batch-online", pulled.ImportBatchId);
            Assert.True(pulled.SyncStatus);
        }
    }

    [Fact]
    public async Task SyncOnce_PullsOnlyOnlineImportIssuesChangedSinceWatermark()
    {
        var watermark = new DateTime(2026, 1, 10, 12, 0, 0, DateTimeKind.Utc);
        await using var host = await TwoDatabaseSyncHost.CreateAsync(lastSyncTime: watermark);

        host.Online.MemberImportStaging.AddRange(
            new MemberImportStaging
            {
                Id = "issue-old",
                ImportBatchId = "batch-old",
                SourceFileName = "old.xlsx",
                SourceRowNumber = 2,
                LastModified = watermark.AddMinutes(-5),
                SyncStatus = true
            },
            new MemberImportStaging
            {
                Id = "issue-new",
                ImportBatchId = "batch-new",
                SourceFileName = "new.xlsx",
                SourceRowNumber = 3,
                LastModified = watermark.AddMinutes(5),
                SyncStatus = false
            });
        await host.Online.SaveChangesAsync();
        host.Online.ChangeTracker.Clear();

        host.Sync.SyncOnce();

        Assert.Equal(0, host.Sync.FailedRowCount);
        Assert.Equal(0, host.Sync.ConflictCount);

        await using var local = host.NewLocalContext();
        Assert.NotNull(await local.MemberImportStaging.SingleOrDefaultAsync(i => i.Id == "issue-new"));
        Assert.Null(await local.MemberImportStaging.SingleOrDefaultAsync(i => i.Id == "issue-old"));
        Assert.True((await local.MemberImportStaging.SingleAsync(i => i.Id == "issue-new")).SyncStatus);
    }

    [Fact]
    public async Task SyncOnce_PushesLocalVisitorsIncludingTombstones_AndMarksThemSynced()
    {
        await using var host = await TwoDatabaseSyncHost.CreateAsync();
        var modified = DateTime.UtcNow.AddMinutes(-3);

        host.Local.Visitors.AddRange(
            new Visitor
            {
                Id = "visitor-push",
                ServiceDate = ServiceDate,
                ServiceType = ServiceType.SundayService,
                FullName = "Ama Visitor",
                ResidentialAddress = "12 Test Road",
                IsChurchMember = true,
                CongregationName = "Kasoa Congregation",
                Purpose = VisitorPurpose.ToWorship,
                Contact = "0244000071",
                RecordedAt = modified,
                LastModified = modified,
                SyncStatus = false,
                RecordedByUserId = "local-user",
                LastModifiedByUserId = "local-user"
            },
            new Visitor
            {
                Id = "visitor-deleted-push",
                ServiceDate = ServiceDate,
                ServiceType = ServiceType.SundayService,
                FullName = "Removed Visitor",
                IsChurchMember = false,
                AttendsOtherChurch = false,
                Purpose = VisitorPurpose.ToVisit,
                RecordedAt = modified,
                LastModified = modified,
                SyncStatus = false,
                IsDeleted = true,
                RecordedByUserId = "local-user",
                LastModifiedByUserId = "local-user"
            });
        await host.Local.SaveChangesAsync();
        host.Local.ChangeTracker.Clear();

        host.Sync.SyncOnce();

        Assert.Equal(0, host.Sync.FailedRowCount);
        Assert.Equal(0, host.Sync.ConflictCount);

        await using (var online = host.NewOnlineContext())
        {
            var pushed = await online.Visitors.SingleAsync(v => v.Id == "visitor-push");
            Assert.Equal("Ama Visitor", pushed.FullName);
            Assert.Equal("12 Test Road", pushed.ResidentialAddress);
            Assert.True(pushed.IsChurchMember);
            Assert.Equal("Kasoa Congregation", pushed.CongregationName);
            Assert.Equal(VisitorPurpose.ToWorship, pushed.Purpose);
            Assert.Equal("0244000071", pushed.Contact);
            Assert.True(pushed.SyncStatus);
            Assert.False(pushed.IsDeleted);

            var tombstone = await online.Visitors.SingleAsync(v => v.Id == "visitor-deleted-push");
            Assert.True(tombstone.IsDeleted);
            Assert.True(tombstone.SyncStatus);
        }

        await using (var local = host.NewLocalContext())
        {
            Assert.All(await local.Visitors.ToListAsync(), v => Assert.True(v.SyncStatus));
        }

        host.Sync.SyncOnce();
        Assert.Equal(0, host.Sync.FailedRowCount);
        Assert.Equal(0, host.Sync.ConflictCount);
    }

    [Fact]
    public async Task SyncOnce_PullsOnlyOnlineVisitorsChangedSinceWatermark_WithUpdatesAndTombstones()
    {
        var watermark = new DateTime(2026, 1, 10, 12, 0, 0, DateTimeKind.Utc);
        var localTime = watermark.AddMinutes(-30);
        await using var host = await TwoDatabaseSyncHost.CreateAsync(lastSyncTime: watermark);

        host.Local.Visitors.AddRange(
            new Visitor
            {
                Id = "visitor-pull-update",
                ServiceDate = ServiceDate,
                ServiceType = ServiceType.SundayService,
                FullName = "Local Old Name",
                IsChurchMember = false,
                AttendsOtherChurch = false,
                Purpose = VisitorPurpose.ToVisit,
                RecordedAt = localTime,
                LastModified = localTime,
                SyncStatus = true
            },
            new Visitor
            {
                Id = "visitor-pull-delete",
                ServiceDate = ServiceDate,
                ServiceType = ServiceType.SundayService,
                FullName = "Will Be Removed",
                IsChurchMember = false,
                AttendsOtherChurch = false,
                Purpose = VisitorPurpose.ToVisit,
                RecordedAt = localTime,
                LastModified = localTime,
                SyncStatus = true
            });
        await host.Local.SaveChangesAsync();
        host.Local.ChangeTracker.Clear();

        host.Online.Visitors.AddRange(
            new Visitor
            {
                Id = "visitor-old",
                ServiceDate = ServiceDate,
                ServiceType = ServiceType.SundayService,
                FullName = "Old Unchanged",
                Purpose = VisitorPurpose.ToWorship,
                LastModified = watermark.AddMinutes(-5),
                SyncStatus = true
            },
            new Visitor
            {
                Id = "visitor-new",
                ServiceDate = ServiceDate,
                ServiceType = ServiceType.SundayService,
                FullName = "Online New",
                ResidentialAddress = "Online Address",
                IsChurchMember = false,
                AttendsOtherChurch = true,
                OtherChurchName = "Grace Chapel",
                Purpose = VisitorPurpose.ToVisit,
                Contact = "0200000001",
                LastModified = watermark.AddMinutes(5),
                SyncStatus = false
            },
            new Visitor
            {
                Id = "visitor-pull-update",
                ServiceDate = ServiceDate,
                ServiceType = ServiceType.SundayService,
                FullName = "Online Updated Name",
                IsChurchMember = true,
                CongregationName = "Updated Congregation",
                Purpose = VisitorPurpose.ToWorship,
                Contact = "0200000002",
                LastModified = watermark.AddMinutes(10),
                SyncStatus = false
            },
            new Visitor
            {
                Id = "visitor-pull-delete",
                ServiceDate = ServiceDate,
                ServiceType = ServiceType.SundayService,
                FullName = "Will Be Removed",
                Purpose = VisitorPurpose.ToVisit,
                LastModified = watermark.AddMinutes(15),
                SyncStatus = false,
                IsDeleted = true
            });
        await host.Online.SaveChangesAsync();
        host.Online.ChangeTracker.Clear();

        host.Sync.SyncOnce();

        Assert.Equal(0, host.Sync.FailedRowCount);
        Assert.Equal(0, host.Sync.ConflictCount);

        await using var local = host.NewLocalContext();
        Assert.Null(await local.Visitors.SingleOrDefaultAsync(v => v.Id == "visitor-old"));

        var added = await local.Visitors.SingleAsync(v => v.Id == "visitor-new");
        Assert.Equal("Online New", added.FullName);
        Assert.Equal("Online Address", added.ResidentialAddress);
        Assert.False(added.IsChurchMember);
        Assert.True(added.AttendsOtherChurch);
        Assert.Equal("Grace Chapel", added.OtherChurchName);
        Assert.Equal(VisitorPurpose.ToVisit, added.Purpose);
        Assert.Equal("0200000001", added.Contact);
        Assert.True(added.SyncStatus);
        Assert.False(added.IsDeleted);

        var updated = await local.Visitors.SingleAsync(v => v.Id == "visitor-pull-update");
        Assert.Equal("Online Updated Name", updated.FullName);
        Assert.True(updated.IsChurchMember);
        Assert.Equal("Updated Congregation", updated.CongregationName);
        Assert.Null(updated.AttendsOtherChurch);
        Assert.Equal("0200000002", updated.Contact);
        Assert.True(updated.SyncStatus);

        var deleted = await local.Visitors.SingleAsync(v => v.Id == "visitor-pull-delete");
        Assert.True(deleted.IsDeleted);
        Assert.True(deleted.SyncStatus);
    }

    [Fact]
    public async Task SyncOnce_VisitorConflict_KeepsLocalUnsyncedEdit_AndCountsItOnce()
    {
        var watermark = new DateTime(2026, 1, 10, 12, 0, 0, DateTimeKind.Utc);
        var localTime = watermark.AddMinutes(5);
        var onlineTime = watermark.AddMinutes(20);
        await using var host = await TwoDatabaseSyncHost.CreateAsync(lastSyncTime: watermark);

        host.Local.Visitors.Add(new Visitor
        {
            Id = "visitor-conflict",
            ServiceDate = ServiceDate,
            ServiceType = ServiceType.SundayService,
            FullName = "Local Edit Kept",
            Purpose = VisitorPurpose.ToVisit,
            Contact = "local-contact",
            RecordedAt = localTime,
            LastModified = localTime,
            SyncStatus = false
        });
        await host.Local.SaveChangesAsync();
        host.Local.ChangeTracker.Clear();

        host.Online.Visitors.Add(new Visitor
        {
            Id = "visitor-conflict",
            ServiceDate = ServiceDate,
            ServiceType = ServiceType.SundayService,
            FullName = "Online Edit",
            Purpose = VisitorPurpose.ToWorship,
            Contact = "online-contact",
            RecordedAt = onlineTime,
            LastModified = onlineTime,
            SyncStatus = false
        });
        await host.Online.SaveChangesAsync();
        host.Online.ChangeTracker.Clear();

        host.Sync.SyncOnce();

        Assert.Equal(0, host.Sync.FailedRowCount);
        Assert.Equal(1, host.Sync.ConflictCount);

        await using (var local = host.NewLocalContext())
        {
            var visitor = await local.Visitors.SingleAsync(v => v.Id == "visitor-conflict");
            Assert.Equal("Local Edit Kept", visitor.FullName);
            Assert.Equal(VisitorPurpose.ToVisit, visitor.Purpose);
            Assert.Equal("local-contact", visitor.Contact);
            Assert.False(visitor.SyncStatus);
        }

        await using (var online = host.NewOnlineContext())
        {
            var visitor = await online.Visitors.SingleAsync(v => v.Id == "visitor-conflict");
            Assert.Equal("Online Edit", visitor.FullName);
            Assert.Equal(VisitorPurpose.ToWorship, visitor.Purpose);
            Assert.Equal("online-contact", visitor.Contact);
        }
    }

    [Fact]
    public async Task SyncOnce_WhenBatchSaveFails_IsolatesFailedRowAndKeepsWatermark()
    {
        await using var host = await TwoDatabaseSyncHost.CreateAsync();
        var modified = DateTime.UtcNow.AddMinutes(-5);

        await host.Online.Database.ExecuteSqlRawAsync(
            """
            CREATE TRIGGER fail_member_insert
            BEFORE INSERT ON Members
            WHEN NEW.Id = 'member-bad'
            BEGIN
                SELECT RAISE(ABORT, 'Member insert failed');
            END;
            """);

        host.Local.Members.AddRange(
            new Member
            {
                Id = "member-good",
                FirstName = "Good",
                LastName = "Member",
                Sex = Member.Gender.Male,
                PhoneNumber = "0244000061",
                Email = "good.member@example.com",
                MembershipStartDate = new DateTime(2020, 1, 1),
                LastModified = modified,
                SyncStatus = false
            },
            new Member
            {
                Id = "member-bad",
                FirstName = "Bad",
                LastName = "Member",
                Sex = Member.Gender.Female,
                PhoneNumber = "0244000062",
                Email = "bad.member@example.com",
                MembershipStartDate = new DateTime(2020, 1, 1),
                LastModified = modified,
                SyncStatus = false
            });
        await host.Local.SaveChangesAsync();
        host.Local.ChangeTracker.Clear();

        host.Sync.SyncOnce();

        Assert.Equal(1, host.Sync.FailedRowCount);
        Assert.Equal(0, host.Sync.ConflictCount);

        await using (var online = host.NewOnlineContext())
        {
            Assert.NotNull(await online.Members.SingleOrDefaultAsync(m => m.Id == "member-good"));
            Assert.Null(await online.Members.SingleOrDefaultAsync(m => m.Id == "member-bad"));
        }

        await using (var local = host.NewLocalContext())
        {
            Assert.True((await local.Members.SingleAsync(m => m.Id == "member-good")).SyncStatus);
            Assert.False((await local.Members.SingleAsync(m => m.Id == "member-bad")).SyncStatus);
            Assert.Null(await local.SyncMetadata.SingleOrDefaultAsync(m => m.Key == "LastSyncTime"));
        }
    }
}

internal sealed class TwoDatabaseSyncHost : IAsyncDisposable
{
    private readonly SqliteConnection _localConnection;
    private readonly SqliteConnection _onlineConnection;

    public AttendanceDbContext Local { get; }
    public OnlineAttendanceDbContext Online { get; }
    public SyncService Sync { get; }

    private TwoDatabaseSyncHost(
        SqliteConnection localConnection,
        SqliteConnection onlineConnection,
        AttendanceDbContext local,
        OnlineAttendanceDbContext online,
        SyncService sync)
    {
        _localConnection = localConnection;
        _onlineConnection = onlineConnection;
        Local = local;
        Online = online;
        Sync = sync;
    }

    public static async Task<TwoDatabaseSyncHost> CreateAsync(DateTime? lastSyncTime = null)
    {
        var localConnection = new SqliteConnection("DataSource=:memory:");
        var onlineConnection = new SqliteConnection("DataSource=:memory:");
        await localConnection.OpenAsync();
        await onlineConnection.OpenAsync();

        var local = new AttendanceDbContext(
            new DbContextOptionsBuilder<AttendanceDbContext>()
                .UseSqlite(localConnection)
                .Options);
        var online = new OnlineAttendanceDbContext(
            new DbContextOptionsBuilder<OnlineAttendanceDbContext>()
                .UseSqlite(onlineConnection)
                .Options);

        await local.Database.EnsureCreatedAsync();
        await online.Database.EnsureCreatedAsync();

        if (lastSyncTime.HasValue)
        {
            local.SyncMetadata.Add(new SyncMetadata
            {
                Key = "LastSyncTime",
                Value = lastSyncTime.Value.ToString("o")
            });
            await local.SaveChangesAsync();
            local.ChangeTracker.Clear();
        }

        var sync = new SyncService(
            local,
            online,
            NullLogger<SyncService>.Instance,
            new StubNavigationService());

        return new TwoDatabaseSyncHost(localConnection, onlineConnection, local, online, sync);
    }

    public AttendanceDbContext NewLocalContext() => new(
        new DbContextOptionsBuilder<AttendanceDbContext>()
            .UseSqlite(_localConnection)
            .Options);

    public OnlineAttendanceDbContext NewOnlineContext() => new(
        new DbContextOptionsBuilder<OnlineAttendanceDbContext>()
            .UseSqlite(_onlineConnection)
            .Options);

    public async ValueTask DisposeAsync()
    {
        await Local.DisposeAsync();
        await Online.DisposeAsync();
        await _localConnection.DisposeAsync();
        await _onlineConnection.DisposeAsync();
    }
}

internal sealed class StubNavigationService : INavigationService
{
    public bool NavigateTo<T>() where T : System.Windows.Controls.UserControl => false;

    public bool NavigateTo<T>(object parameter) where T : System.Windows.Controls.UserControl => false;
}
