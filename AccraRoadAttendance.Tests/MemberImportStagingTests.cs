using AccraRoadAttendance.Models;
using AccraRoadAttendance.Services;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using System.IO;

namespace AccraRoadAttendance.Tests;

public class MemberImportStagingTests
{
    private static MemberImportRecord BaseRecord(string phone = "0200000001") => new()
    {
        FirstName = "Kofi",
        LastName = "Mensah",
        Gender = Member.Gender.Male,
        MaritalStatus = Member.MaritalStatus.Single,
        PhoneNumber = phone,
        Email = "kofi@example.com"
    };

    private static MemberImportRow ValidRow(int rowNumber, MemberImportRecord record)
    {
        var errors = new List<string>();
        MemberImportService.ValidateRecord(
            record,
            new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            errors);
        Assert.Empty(errors);
        return new MemberImportRow
        {
            RowNumber = rowNumber,
            FirstName = record.FirstName,
            LastName = record.LastName,
            PhoneNumber = record.PhoneNumber,
            Record = record,
            Member = MemberImportService.BuildMember(record)
        };
    }

    private static MemberImportRow StagedRow(int rowNumber, string existingPhone)
    {
        var record = BaseRecord(existingPhone);
        var errors = new List<string>();
        var existingPhones = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { existingPhone };
        MemberImportService.ValidateRecord(
            record,
            existingPhones,
            new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            errors);
        Assert.NotEmpty(errors);
        return new MemberImportRow
        {
            RowNumber = rowNumber,
            FirstName = record.FirstName,
            LastName = record.LastName,
            PhoneNumber = record.PhoneNumber,
            Errors = string.Join(" ", errors),
            Record = record
        };
    }

    [Fact]
    public void ValidateRecord_RequiresCoreFields_AndKeepsOptionalFieldsBlank()
    {
        var record = BaseRecord();
        var errors = new List<string>();

        MemberImportService.ValidateRecord(
            record,
            new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            errors);

        Assert.Empty(errors);
        var member = MemberImportService.BuildMember(record);
        Assert.Null(member.DateOfBirth);
        Assert.Null(member.Nationality);
        Assert.Null(member.Address);
        Assert.Null(member.occupationType);
        Assert.Null(member.educationalLevel);
        Assert.Null(member.NextOfKinName);
        Assert.Null(member.NextOfKinContact);
        Assert.Equal(Member.MaritalStatus.Single, member.maritalStatus);
        Assert.True(member.IsActive);
        Assert.Equal(DateTime.Today, member.MembershipStartDate);
        Assert.False(member.SyncStatus);
    }

    [Fact]
    public void ValidateRecord_AllowsBlankPhoneAndRelaxedConditionalFields()
    {
        var record = BaseRecord(phone: string.Empty);
        record.MaritalStatus = Member.MaritalStatus.Married;
        record.IsBaptized = true;
        record.HasFamilyMemberInChurch = true;
        var errors = new List<string>();

        MemberImportService.ValidateRecord(
            record,
            new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            errors);

        Assert.Empty(errors);
        var member = MemberImportService.BuildMember(record);
        Assert.Null(member.PhoneNumber);
        Assert.Null(member.SpouseName);
        Assert.Null(member.SpouseContact);
        Assert.Null(member.BaptismDate);
        Assert.Null(member.PlaceOfBaptism);
        Assert.Null(member.FamilyMemberName);
        Assert.Null(member.FamilyMemberContact);
    }

    [Fact]
    public void ValidateRecord_RequiresFieldsThatAreNotNullInDatabase()
    {
        var record = new MemberImportRecord();
        var errors = new List<string>();

        MemberImportService.ValidateRecord(
            record,
            new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            errors);

        Assert.Contains(errors, e => e == "First Name is required.");
        Assert.Contains(errors, e => e == "Last Name is required.");
        Assert.Contains(errors, e => e == "Gender must be Male or Female.");
        Assert.Contains(errors, e => e == "Marital Status is required.");
        Assert.DoesNotContain(errors, e => e.Contains("Phone Number"));
    }

    [Fact]
    public void ValidateRecord_RejectsNonDigitsPhoneWhenPresent()
    {
        var record = BaseRecord(phone: "not-a-phone");
        var errors = new List<string>();

        MemberImportService.ValidateRecord(
            record,
            new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            errors);

        Assert.Contains(errors, e => e.Contains("Phone Number must be 10 digits"));
    }

    [Fact]
    public async Task SaveImportAsync_SavesValidRowsToMembers_AndInvalidRowsToStaging()
    {
        await using var host = await TestHost.CreateAsync();
        await host.AddMemberAsync("Existing", "Member", Member.Gender.Male, phone: "0240000000");

        var valid = ValidRow(2, BaseRecord());
        var invalid = StagedRow(3, "0240000000");
        var result = new MemberImportResult { Rows = [valid, invalid] };

        var save = await MemberImportStagingService.SaveImportAsync(host.Db, result, @"C:\imports\members.xlsx");

        Assert.True(save.Succeeded);
        Assert.Equal(1, save.ImportedCount);
        Assert.Equal(1, save.StagedCount);
        Assert.True(await host.Db.Members.AnyAsync(m => m.PhoneNumber == "0200000001" && m.FirstName == "Kofi"));

        var staging = await host.Db.MemberImportStaging.AsNoTracking().SingleAsync();
        Assert.Equal(MemberImportStagingStatus.Pending, staging.Status);
        Assert.Equal("members.xlsx", staging.SourceFileName);
        Assert.Equal(3, staging.SourceRowNumber);
        Assert.False(string.IsNullOrWhiteSpace(staging.ImportBatchId));
        Assert.Contains("already exists", staging.ValidationErrors);
        Assert.False(staging.SyncStatus);
        Assert.Equal(1, await MemberImportStagingService.CountPendingAsync(host.Db));
    }

    [Fact]
    public async Task Resolve_SavesEditsAndPromotesMember_ThenRejectsDuplicatePhone()
    {
        await using var host = await TestHost.CreateAsync();
        var badRecord = BaseRecord("0200000001");
        badRecord.LastName = "";
        var errors = new List<string>();
        MemberImportService.ValidateRecord(
            badRecord,
            new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            errors);
        Assert.NotEmpty(errors);
        var badRow = new MemberImportRow
        {
            RowNumber = 4,
            FirstName = badRecord.FirstName,
            LastName = badRecord.LastName,
            PhoneNumber = badRecord.PhoneNumber,
            Errors = string.Join(" ", errors),
            Record = badRecord
        };
        var staging = MemberImportStagingService.CreateStaging(badRow, "batch-1", "members.xlsx");
        host.Db.MemberImportStaging.Add(staging);
        await host.Db.SaveChangesAsync();
        host.Db.ChangeTracker.Clear();

        var pending = await MemberImportStagingService.LoadPendingAsync(host.Db);
        Assert.Single(pending);
        var edited = MemberImportStagingService.ToRecord(pending[0]);
        edited.LastName = "Owusu";
        edited.PhoneNumber = "0200000009";

        var saveErrors = await MemberImportStagingService.SaveResolutionAsync(host.Db, pending[0], edited);

        Assert.Empty(saveErrors);
        Assert.True(await host.Db.Members.AnyAsync(m => m.FirstName == "Kofi" && m.LastName == "Owusu"));
        var saved = await host.Db.MemberImportStaging.AsNoTracking().SingleAsync(s => s.Id == pending[0].Id);
        Assert.Equal(MemberImportStagingStatus.Resolved, saved.Status);
        Assert.Null(saved.ValidationErrors);
        Assert.False(saved.SyncStatus);
        Assert.Equal(0, await MemberImportStagingService.CountPendingAsync(host.Db));

        var duplicateRecord = BaseRecord("0200000009");
        duplicateRecord.FirstName = "Ama";
        var duplicateRow = new MemberImportRow
        {
            RowNumber = 5,
            FirstName = duplicateRecord.FirstName,
            LastName = duplicateRecord.LastName,
            PhoneNumber = duplicateRecord.PhoneNumber,
            Errors = "Duplicate phone",
            Record = duplicateRecord
        };
        var duplicateStaging = MemberImportStagingService.CreateStaging(duplicateRow, "batch-2", "members.xlsx");
        host.Db.MemberImportStaging.Add(duplicateStaging);
        await host.Db.SaveChangesAsync();
        host.Db.ChangeTracker.Clear();

        var duplicatePending = (await MemberImportStagingService.LoadPendingAsync(host.Db)).Single();
        var duplicateErrors = await MemberImportStagingService.SaveResolutionAsync(
            host.Db,
            duplicatePending,
            MemberImportStagingService.ToRecord(duplicatePending));

        Assert.Contains(duplicateErrors, e => e.Contains("already exists"));
        Assert.False(await host.Db.Members.AnyAsync(m => m.FirstName == "Ama"));
        var stillPending = await host.Db.MemberImportStaging.AsNoTracking().SingleAsync(s => s.Id == duplicateStaging.Id);
        Assert.Equal(MemberImportStagingStatus.Pending, stillPending.Status);
        Assert.Contains("already exists", stillPending.ValidationErrors);
        Assert.Equal(1, await MemberImportStagingService.CountPendingAsync(host.Db));
    }

    [Fact]
    public async Task ReadAsync_AcceptsSheetWithOnlyRequiredColumnsAndNoPhone()
    {
        await using var host = await TestHost.CreateAsync();
        var path = Path.Combine(Path.GetTempPath(), $"members-minimal-{Guid.NewGuid():N}.xlsx");
        try
        {
            using (var workbook = new XLWorkbook())
            {
                var sheet = workbook.Worksheets.Add("Members");
                sheet.Cell(1, 1).Value = "First Name";
                sheet.Cell(1, 2).Value = "Last Name";
                sheet.Cell(1, 3).Value = "Gender";
                sheet.Cell(1, 4).Value = "Marital Status";
                sheet.Cell(2, 1).Value = "Yaw";
                sheet.Cell(2, 2).Value = "Owusu";
                sheet.Cell(2, 3).Value = "Male";
                sheet.Cell(2, 4).Value = "Single";
                workbook.SaveAs(path);
            }

            var result = await MemberImportService.ReadAsync(path, host.Db);

            Assert.Null(result.FileError);
            Assert.Equal(1, result.ReadyCount);
            Assert.Equal(0, result.ErrorCount);
            var row = result.Rows.Single();
            Assert.Equal(string.Empty, row.Record.PhoneNumber);
            Assert.Null(row.Member!.PhoneNumber);
            Assert.Null(row.Member.DateOfBirth);
            Assert.Null(row.Member.occupationType);
            Assert.Null(row.Member.educationalLevel);
        }
        finally
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }

    [Fact]
    public async Task ReadAsync_ReportsMissingMaritalStatusColumn()
    {
        await using var host = await TestHost.CreateAsync();
        var path = Path.Combine(Path.GetTempPath(), $"members-missing-marital-{Guid.NewGuid():N}.xlsx");
        try
        {
            using (var workbook = new XLWorkbook())
            {
                var sheet = workbook.Worksheets.Add("Members");
                sheet.Cell(1, 1).Value = "First Name";
                sheet.Cell(1, 2).Value = "Last Name";
                sheet.Cell(1, 3).Value = "Gender";
                sheet.Cell(2, 1).Value = "Yaw";
                sheet.Cell(2, 2).Value = "Owusu";
                sheet.Cell(2, 3).Value = "Male";
                workbook.SaveAs(path);
            }

            var result = await MemberImportService.ReadAsync(path, host.Db);

            Assert.NotNull(result.FileError);
            Assert.Contains("Marital Status", result.FileError);
        }
        finally
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }

    [Fact]
    public async Task ReadAsync_AcceptsShortDateTextAndShortDateFormattedCells()
    {
        await using var host = await TestHost.CreateAsync();
        var path = Path.Combine(Path.GetTempPath(), $"members-dates-{Guid.NewGuid():N}.xlsx");
        try
        {
            MemberImportService.SaveTemplate(path);
            int firstNameColumn = Array.IndexOf(MemberImportService.TemplateColumns, "First Name") + 1;
            int lastNameColumn = Array.IndexOf(MemberImportService.TemplateColumns, "Last Name") + 1;
            int genderColumn = Array.IndexOf(MemberImportService.TemplateColumns, "Gender") + 1;
            int phoneColumn = Array.IndexOf(MemberImportService.TemplateColumns, "Phone Number") + 1;
            int maritalColumn = Array.IndexOf(MemberImportService.TemplateColumns, "Marital Status") + 1;
            int dobColumn = Array.IndexOf(MemberImportService.TemplateColumns, "Date of Birth") + 1;
            int baptizedColumn = Array.IndexOf(MemberImportService.TemplateColumns, "Is Baptized") + 1;
            int baptismDateColumn = Array.IndexOf(MemberImportService.TemplateColumns, "Baptism Date") + 1;
            int baptismPlaceColumn = Array.IndexOf(MemberImportService.TemplateColumns, "Place of Baptism") + 1;

            using (var workbook = new XLWorkbook(path))
            {
                var sheet = workbook.Worksheet("Members");

                // Row 2: typed short dates in month/day/year form.
                sheet.Cell(2, firstNameColumn).Value = "Kofi";
                sheet.Cell(2, lastNameColumn).Value = "Mensah";
                sheet.Cell(2, genderColumn).Value = "Male";
                sheet.Cell(2, phoneColumn).Value = "0200000101";
                sheet.Cell(2, maritalColumn).Value = "Single";
                sheet.Cell(2, dobColumn).Value = "3/15/1990";
                sheet.Cell(2, baptizedColumn).Value = "Yes";
                sheet.Cell(2, baptismDateColumn).Value = "4/20/2010";
                sheet.Cell(2, baptismPlaceColumn).Value = "Accra Road";

                // Row 3: real Excel date cells using short date number formats.
                sheet.Cell(3, firstNameColumn).Value = "Ama";
                sheet.Cell(3, lastNameColumn).Value = "Owusu";
                sheet.Cell(3, genderColumn).Value = "Female";
                sheet.Cell(3, phoneColumn).Value = "0200000102";
                sheet.Cell(3, maritalColumn).Value = "Single";
                sheet.Cell(3, dobColumn).Value = new DateTime(1992, 7, 4);
                sheet.Cell(3, dobColumn).Style.DateFormat.Format = "m/d/yyyy";
                sheet.Cell(3, baptizedColumn).Value = "Yes";
                sheet.Cell(3, baptismDateColumn).Value = new DateTime(2012, 1, 8);
                sheet.Cell(3, baptismDateColumn).Style.DateFormat.Format = "d/M/yyyy";
                sheet.Cell(3, baptismPlaceColumn).Value = "Kasoa";

                workbook.Save();
            }

            var result = await MemberImportService.ReadAsync(path, host.Db);

            Assert.Null(result.FileError);
            Assert.Equal(2, result.ReadyCount);
            Assert.Equal(0, result.ErrorCount);

            var kofi = result.Rows.Single(r => r.RowNumber == 2);
            Assert.Equal(new DateTime(1990, 3, 15), kofi.Record.DateOfBirth);
            Assert.Equal(new DateTime(2010, 4, 20), kofi.Record.BaptismDate);

            var ama = result.Rows.Single(r => r.RowNumber == 3);
            Assert.Equal(new DateTime(1992, 7, 4), ama.Record.DateOfBirth);
            Assert.Equal(new DateTime(2012, 1, 8), ama.Record.BaptismDate);
        }
        finally
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }

    [Theory]
    [InlineData("3/15/1990")]
    [InlineData("03/15/1990")]
    [InlineData("15/03/1990")]
    [InlineData("3/15/90")]
    [InlineData("15/03/90")]
    [InlineData("3-15-90")]
    [InlineData("15-03-90")]
    [InlineData("15.03.1990")]
    [InlineData("3.15.1990")]
    [InlineData("1990-03-15")]
    [InlineData("15-Mar-1990")]
    [InlineData("15-Mar-90")]
    public void TryParseDateText_AcceptsShortDateTextInCommonFormats(string text)
    {
        Assert.True(MemberImportService.TryParseDateText(text, out var value));
        Assert.Equal(new DateTime(1990, 3, 15), value);
    }

    [Theory]
    [InlineData("03/2010")]
    [InlineData("3/2010")]
    [InlineData("03-2010")]
    [InlineData("03.2010")]
    [InlineData("2010-03")]
    [InlineData("2010/03")]
    [InlineData("Mar 2010")]
    [InlineData("March 2010")]
    public void TryParseMonthYearText_AcceptsMonthAndYearOnly(string text)
    {
        Assert.True(MemberImportService.TryParseMonthYearText(text, out var value));
        Assert.Equal(new DateTime(2010, 3, 1), value);
    }

    [Fact]
    public async Task ReadAsync_AcceptsMonthYearOnlyBaptismDate()
    {
        await using var host = await TestHost.CreateAsync();
        var path = Path.Combine(Path.GetTempPath(), $"members-baptism-month-year-{Guid.NewGuid():N}.xlsx");
        try
        {
            MemberImportService.SaveTemplate(path);
            int firstNameColumn = Array.IndexOf(MemberImportService.TemplateColumns, "First Name") + 1;
            int lastNameColumn = Array.IndexOf(MemberImportService.TemplateColumns, "Last Name") + 1;
            int genderColumn = Array.IndexOf(MemberImportService.TemplateColumns, "Gender") + 1;
            int phoneColumn = Array.IndexOf(MemberImportService.TemplateColumns, "Phone Number") + 1;
            int maritalColumn = Array.IndexOf(MemberImportService.TemplateColumns, "Marital Status") + 1;
            int baptizedColumn = Array.IndexOf(MemberImportService.TemplateColumns, "Is Baptized") + 1;
            int baptismDateColumn = Array.IndexOf(MemberImportService.TemplateColumns, "Baptism Date") + 1;
            int baptismPlaceColumn = Array.IndexOf(MemberImportService.TemplateColumns, "Place of Baptism") + 1;

            using (var workbook = new XLWorkbook(path))
            {
                var sheet = workbook.Worksheet("Members");
                sheet.Cell(2, firstNameColumn).Value = "Adwoa";
                sheet.Cell(2, lastNameColumn).Value = "Boateng";
                sheet.Cell(2, genderColumn).Value = "Female";
                sheet.Cell(2, phoneColumn).Value = "0200000104";
                sheet.Cell(2, maritalColumn).Value = "Single";
                sheet.Cell(2, baptizedColumn).Value = "Yes";
                sheet.Cell(2, baptismDateColumn).Value = "March 2010";
                sheet.Cell(2, baptismPlaceColumn).Value = "Accra Road";
                workbook.Save();
            }

            var result = await MemberImportService.ReadAsync(path, host.Db);

            Assert.Null(result.FileError);
            Assert.Equal(1, result.ReadyCount);
            var row = result.Rows.Single();
            Assert.Equal(new DateTime(2010, 3, 1), row.Record.BaptismDate);
            Assert.Equal(new DateTime(2010, 3, 1), row.Member!.BaptismDate);
        }
        finally
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }

    [Fact]
    public async Task ReadAsync_DoesNotAcceptMonthYearOnlyDateOfBirth()
    {
        await using var host = await TestHost.CreateAsync();
        var path = Path.Combine(Path.GetTempPath(), $"members-dob-month-year-{Guid.NewGuid():N}.xlsx");
        try
        {
            MemberImportService.SaveTemplate(path);
            int firstNameColumn = Array.IndexOf(MemberImportService.TemplateColumns, "First Name") + 1;
            int lastNameColumn = Array.IndexOf(MemberImportService.TemplateColumns, "Last Name") + 1;
            int genderColumn = Array.IndexOf(MemberImportService.TemplateColumns, "Gender") + 1;
            int phoneColumn = Array.IndexOf(MemberImportService.TemplateColumns, "Phone Number") + 1;
            int maritalColumn = Array.IndexOf(MemberImportService.TemplateColumns, "Marital Status") + 1;
            int dobColumn = Array.IndexOf(MemberImportService.TemplateColumns, "Date of Birth") + 1;

            using (var workbook = new XLWorkbook(path))
            {
                var sheet = workbook.Worksheet("Members");
                sheet.Cell(2, firstNameColumn).Value = "Yaw";
                sheet.Cell(2, lastNameColumn).Value = "Owusu";
                sheet.Cell(2, genderColumn).Value = "Male";
                sheet.Cell(2, phoneColumn).Value = "0200000105";
                sheet.Cell(2, maritalColumn).Value = "Single";
                sheet.Cell(2, dobColumn).Value = "03/2010";
                workbook.Save();
            }

            var result = await MemberImportService.ReadAsync(path, host.Db);

            Assert.Null(result.FileError);
            Assert.Equal(0, result.ReadyCount);
            Assert.Equal(1, result.ErrorCount);
            Assert.Contains("Date of Birth", result.Rows.Single().Errors);
        }
        finally
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }

    [Fact]
    public async Task ReadAsync_AcceptsShortDateCellsForOlderDateOfBirth()
    {
        await using var host = await TestHost.CreateAsync();
        var path = Path.Combine(Path.GetTempPath(), $"members-dates-older-{Guid.NewGuid():N}.xlsx");
        try
        {
            MemberImportService.SaveTemplate(path);
            int firstNameColumn = Array.IndexOf(MemberImportService.TemplateColumns, "First Name") + 1;
            int lastNameColumn = Array.IndexOf(MemberImportService.TemplateColumns, "Last Name") + 1;
            int genderColumn = Array.IndexOf(MemberImportService.TemplateColumns, "Gender") + 1;
            int phoneColumn = Array.IndexOf(MemberImportService.TemplateColumns, "Phone Number") + 1;
            int maritalColumn = Array.IndexOf(MemberImportService.TemplateColumns, "Marital Status") + 1;
            int dobColumn = Array.IndexOf(MemberImportService.TemplateColumns, "Date of Birth") + 1;

            using (var workbook = new XLWorkbook(path))
            {
                var sheet = workbook.Worksheet("Members");
                sheet.Cell(2, firstNameColumn).Value = "Kwame";
                sheet.Cell(2, lastNameColumn).Value = "Asante";
                sheet.Cell(2, genderColumn).Value = "Male";
                sheet.Cell(2, phoneColumn).Value = "0200000103";
                sheet.Cell(2, maritalColumn).Value = "Single";
                sheet.Cell(2, dobColumn).Value = new DateTime(1940, 3, 15);
                sheet.Cell(2, dobColumn).Style.DateFormat.Format = "m/d/yy";
                workbook.Save();
            }

            var result = await MemberImportService.ReadAsync(path, host.Db);

            Assert.Null(result.FileError);
            Assert.Equal(1, result.ReadyCount);
            Assert.Equal(new DateTime(1940, 3, 15), result.Rows.Single().Record.DateOfBirth);
        }
        finally
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }

    [Fact]
    public async Task Reimport_SkipsExistingMembers_AndUpdatesExistingPendingIssue()
    {
        await using var host = await TestHost.CreateAsync();
        await host.AddMemberAsync("Kofi", "Mensah", Member.Gender.Male, phone: "0240000000");
        var path = Path.Combine(Path.GetTempPath(), $"members-import-{Guid.NewGuid():N}.xlsx");
        try
        {
            MemberImportService.SaveTemplate(path);
            using (var workbook = new XLWorkbook(path))
            {
                var sheet = workbook.Worksheet("Members");

                int maritalColumn = Array.IndexOf(MemberImportService.TemplateColumns, "Marital Status") + 1;

                // Row 2 is an already-saved member.
                sheet.Cell(2, 1).Value = "Kofi";
                sheet.Cell(2, 2).Value = "Mensah";
                sheet.Cell(2, 4).Value = "Male";
                sheet.Cell(2, 5).Value = "0240000000";
                sheet.Cell(2, maritalColumn).Value = "Single";

                // Row 3 is a new row with an issue.
                sheet.Cell(3, 1).Value = "Ama";
                sheet.Cell(3, 4).Value = "Female";
                sheet.Cell(3, 5).Value = "0200000003";
                sheet.Cell(3, maritalColumn).Value = "Single";

                workbook.Save();
            }

            var firstResult = await MemberImportService.ReadAsync(path, host.Db);
            Assert.Equal(0, firstResult.ReadyCount);
            Assert.Equal(1, firstResult.ErrorCount);
            Assert.Equal(1, firstResult.ExistingCount);
            var existingRow = firstResult.Rows.Single(r => r.RowNumber == 2);
            Assert.True(existingRow.IsExistingMember);
            Assert.Equal("Existing", existingRow.Status);
            Assert.True(firstResult.Rows.Single(r => r.RowNumber == 3).IsIssue);

            var firstSave = await MemberImportStagingService.SaveImportAsync(host.Db, firstResult, path);
            Assert.True(firstSave.Succeeded);
            Assert.Equal(0, firstSave.ImportedCount);
            Assert.Equal(1, firstSave.StagedCount);
            Assert.Equal(0, firstSave.UpdatedIssueCount);
            Assert.Equal(1, firstSave.SkippedExistingCount);
            Assert.Equal(1, await MemberImportStagingService.CountPendingAsync(host.Db));
            var original = await host.Db.MemberImportStaging.AsNoTracking().SingleAsync();

            host.Db.ChangeTracker.Clear();
            var secondResult = await MemberImportService.ReadAsync(path, host.Db);
            var secondSave = await MemberImportStagingService.SaveImportAsync(host.Db, secondResult, path);

            Assert.True(secondSave.Succeeded);
            Assert.Equal(0, secondSave.StagedCount);
            Assert.Equal(1, secondSave.UpdatedIssueCount);
            Assert.Equal(1, secondSave.SkippedExistingCount);
            Assert.Equal(1, await MemberImportStagingService.CountPendingAsync(host.Db));
            var rows = await host.Db.MemberImportStaging.AsNoTracking().ToListAsync();
            Assert.Single(rows);
            Assert.Equal(original.Id, rows[0].Id);
            Assert.False(rows[0].SyncStatus);
        }
        finally
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }

    [Fact]
    public async Task Reimport_SameFileRow_UpdatesIssueEvenWhenContactAndNameChanged()
    {
        await using var host = await TestHost.CreateAsync();
        await host.AddMemberAsync("Existing", "One", Member.Gender.Male, phone: "0240000000");
        await host.AddMemberAsync("Existing", "Two", Member.Gender.Female, phone: "0240000001");
        const string path = @"C:\imports\members.xlsx";

        var firstSave = await MemberImportStagingService.SaveImportAsync(
            host.Db,
            new MemberImportResult { Rows = [StagedRow(2, "0240000000")] },
            path);
        Assert.True(firstSave.Succeeded);
        Assert.Equal(1, firstSave.StagedCount);
        var original = await host.Db.MemberImportStaging.AsNoTracking().SingleAsync();

        host.Db.ChangeTracker.Clear();
        var changed = new MemberImportRecord
        {
            FirstName = "Ama",
            LastName = "Owusu",
            Gender = Member.Gender.Female,
            MaritalStatus = Member.MaritalStatus.Single,
            PhoneNumber = "0240000001",
            Email = "ama@example.com",
            DateOfBirth = new DateTime(1992, 5, 10)
        };
        var errors = new List<string>();
        MemberImportService.ValidateRecord(
            changed,
            new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "0240000001" },
            new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            errors);
        Assert.Contains(errors, e => e.Contains("already exists"));
        var changedRow = new MemberImportRow
        {
            RowNumber = 2,
            FirstName = changed.FirstName,
            LastName = changed.LastName,
            PhoneNumber = changed.PhoneNumber,
            Errors = string.Join(" ", errors),
            Record = changed
        };

        var secondSave = await MemberImportStagingService.SaveImportAsync(
            host.Db,
            new MemberImportResult { Rows = [changedRow] },
            path);

        Assert.True(secondSave.Succeeded);
        Assert.Equal(0, secondSave.StagedCount);
        Assert.Equal(1, secondSave.UpdatedIssueCount);
        Assert.Equal(0, secondSave.ResolvedIssueCount);
        Assert.Equal(1, await MemberImportStagingService.CountPendingAsync(host.Db));
        var staging = await host.Db.MemberImportStaging.AsNoTracking().SingleAsync();
        Assert.Equal(original.Id, staging.Id);
        Assert.Equal("Ama", staging.FirstName);
        Assert.Equal("Owusu", staging.LastName);
        Assert.Equal("0240000001", staging.PhoneNumber);
        Assert.Equal("ama@example.com", staging.Email);
        Assert.Equal(changed.DateOfBirth, staging.DateOfBirth);
    }

    [Fact]
    public async Task Reimport_FixedRow_ImportsMemberAndResolvesOldPendingIssue()
    {
        await using var host = await TestHost.CreateAsync();
        await host.AddMemberAsync("Existing", "Member", Member.Gender.Male, phone: "0240000000");
        const string path = @"C:\imports\members.xlsx";

        var firstSave = await MemberImportStagingService.SaveImportAsync(
            host.Db,
            new MemberImportResult { Rows = [StagedRow(2, "0240000000")] },
            path);
        Assert.True(firstSave.Succeeded);
        Assert.Equal(1, firstSave.StagedCount);
        var original = await host.Db.MemberImportStaging.AsNoTracking().SingleAsync();

        host.Db.ChangeTracker.Clear();
        var fixedRecord = BaseRecord("0200000002");
        var fixedRow = ValidRow(2, fixedRecord);
        var secondSave = await MemberImportStagingService.SaveImportAsync(
            host.Db,
            new MemberImportResult { Rows = [fixedRow] },
            path);

        Assert.True(secondSave.Succeeded);
        Assert.Equal(1, secondSave.ImportedCount);
        Assert.Equal(0, secondSave.StagedCount);
        Assert.Equal(0, secondSave.UpdatedIssueCount);
        Assert.Equal(1, secondSave.ResolvedIssueCount);
        Assert.Equal(0, await MemberImportStagingService.CountPendingAsync(host.Db));
        Assert.True(await host.Db.Members.AnyAsync(m =>
            m.FirstName == "Kofi" &&
            m.PhoneNumber == "0200000002"));
        var staging = await host.Db.MemberImportStaging.AsNoTracking().SingleAsync();
        Assert.Equal(original.Id, staging.Id);
        Assert.Equal(MemberImportStagingStatus.Resolved, staging.Status);
        Assert.Null(staging.ValidationErrors);
        Assert.Equal("0200000002", staging.PhoneNumber);
        Assert.False(staging.SyncStatus);
    }

    [Fact]
    public async Task ReadAsync_AcceptsNoForYesNoColumns_AndKeepsBlankDatesNull()
    {
        await using var host = await TestHost.CreateAsync();
        var path = Path.Combine(Path.GetTempPath(), $"members-noyesno-{Guid.NewGuid():N}.xlsx");
        try
        {
            using (var workbook = new XLWorkbook())
            {
                var sheet = workbook.Worksheets.Add("Members");
                sheet.Cell(1, 1).Value = "First Name";
                sheet.Cell(1, 2).Value = "Last Name";
                sheet.Cell(1, 3).Value = "Gender";
                sheet.Cell(1, 4).Value = "Marital Status";
                sheet.Cell(1, 5).Value = "Has Family Member In Church";
                sheet.Cell(1, 6).Value = "Is Baptized";
                sheet.Cell(1, 7).Value = "Is Active";
                sheet.Cell(1, 8).Value = "Baptism Date";
                sheet.Cell(2, 1).Value = "Kofi";
                sheet.Cell(2, 2).Value = "Mensah";
                sheet.Cell(2, 3).Value = "Male";
                sheet.Cell(2, 4).Value = "Single";
                sheet.Cell(2, 5).Value = "No";
                sheet.Cell(2, 6).Value = "No";
                sheet.Cell(2, 7).Value = false;
                sheet.Cell(3, 1).Value = "Ama";
                sheet.Cell(3, 2).Value = "Owusu";
                sheet.Cell(3, 3).Value = "Female";
                sheet.Cell(3, 4).Value = "Single";
                sheet.Cell(3, 5).Value = "yes";
                sheet.Cell(3, 6).Value = "no";
                sheet.Cell(3, 7).Value = true;
                workbook.SaveAs(path);
            }

            var result = await MemberImportService.ReadAsync(path, host.Db);

            Assert.Null(result.FileError);
            Assert.Equal(2, result.ReadyCount);
            Assert.Equal(0, result.ErrorCount);
            var row = result.Rows.Single(r => r.RowNumber == 2);
            Assert.False(row.Record.HasFamilyMemberInChurch);
            Assert.False(row.Record.IsBaptized);
            Assert.False(row.Record.IsActive);
            Assert.Null(row.Member!.BaptismDate);
            var second = result.Rows.Single(r => r.RowNumber == 3);
            Assert.True(second.Record.HasFamilyMemberInChurch);
            Assert.False(second.Record.IsBaptized);
            Assert.True(second.Record.IsActive);
            Assert.Null(second.Member!.BaptismDate);
        }
        finally
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }

    [Fact]
    public async Task ReadAsync_TreatsDashPlaceholdersAsBlankAndPersistsNullableFieldsAsNull()
    {
        await using var host = await TestHost.CreateAsync();
        var path = Path.Combine(Path.GetTempPath(), $"members-placeholders-{Guid.NewGuid():N}.xlsx");
        try
        {
            using (var workbook = new XLWorkbook())
            {
                var sheet = workbook.Worksheets.Add("Members");
                sheet.Cell(1, 1).Value = "First Name";
                sheet.Cell(1, 2).Value = "Last Name";
                sheet.Cell(1, 3).Value = "Gender";
                sheet.Cell(1, 4).Value = "Marital Status";
                sheet.Cell(1, 5).Value = "Baptism Date";
                sheet.Cell(1, 6).Value = "Date of Birth";
                sheet.Cell(1, 7).Value = "Spouse Contact";
                sheet.Cell(1, 8).Value = "Mother Contact";
                sheet.Cell(1, 9).Value = "Father Contact";
                sheet.Cell(1, 10).Value = "Next of Kin Contact";
                sheet.Cell(1, 11).Value = "Occupation";
                sheet.Cell(1, 12).Value = "Education Level";
                sheet.Cell(1, 13).Value = "Zone";
                sheet.Cell(1, 14).Value = "Is Baptized";
                sheet.Cell(1, 15).Value = "Has Family Member In Church";
                sheet.Cell(1, 16).Value = "Is Active";
                sheet.Cell(2, 1).Value = "Kofi";
                sheet.Cell(2, 2).Value = "Mensah";
                sheet.Cell(2, 3).Value = "Male";
                sheet.Cell(2, 4).Value = "Single";
                sheet.Cell(2, 5).Value = "-";
                sheet.Cell(2, 6).Value = "-";
                sheet.Cell(2, 7).Value = "-";
                sheet.Cell(2, 8).Value = "N/A";
                sheet.Cell(2, 9).Value = "-";
                sheet.Cell(2, 10).Value = "-";
                sheet.Cell(2, 11).Value = "-";
                sheet.Cell(2, 12).Value = "-";
                sheet.Cell(2, 13).Value = "-";
                sheet.Cell(2, 14).Value = "-";
                sheet.Cell(2, 15).Value = "-";
                sheet.Cell(2, 16).Value = "-";
                workbook.SaveAs(path);
            }

            var result = await MemberImportService.ReadAsync(path, host.Db);

            Assert.Null(result.FileError);
            Assert.Equal(1, result.ReadyCount);
            Assert.Equal(0, result.ErrorCount);
            var row = result.Rows.Single();
            Assert.Null(row.Member!.BaptismDate);
            Assert.Null(row.Member.DateOfBirth);
            Assert.Null(row.Member.SpouseContact);
            Assert.Null(row.Member.MotherContact);
            Assert.Null(row.Member.FatherContact);
            Assert.Null(row.Member.NextOfKinContact);
            Assert.Null(row.Member.occupationType);
            Assert.Null(row.Member.educationalLevel);
            Assert.Null(row.Member.zone);
            Assert.False(row.Member.IsBaptized);
            Assert.False(row.Member.HasFamilyMemberInChurch);
            Assert.True(row.Member.IsActive);

            var save = await MemberImportStagingService.SaveImportAsync(host.Db, result, path);
            Assert.True(save.Succeeded);
            Assert.Equal(1, save.ImportedCount);
            Assert.Equal(0, save.StagedCount);
            var saved = await host.Db.Members.AsNoTracking().SingleAsync();
            Assert.Null(saved.BaptismDate);
            Assert.Null(saved.DateOfBirth);
            Assert.Null(saved.SpouseContact);
            Assert.Null(saved.MotherContact);
            Assert.Null(saved.FatherContact);
            Assert.Null(saved.NextOfKinContact);
            Assert.Null(saved.occupationType);
            Assert.Null(saved.educationalLevel);
            Assert.Null(saved.zone);
        }
        finally
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }

    [Fact]
    public void SaveIssuesTemplate_LeavesInvalidBooleanCellsBlankInsteadOfWritingNo()
    {
        var record = BaseRecord();
        var row = new MemberImportRow
        {
            RowNumber = 2,
            FirstName = record.FirstName,
            LastName = record.LastName,
            PhoneNumber = record.PhoneNumber,
            Errors = "Has Family Member In Church must be Yes or No.",
            Record = record
        };
        var staging = MemberImportStagingService.CreateStaging(row, "batch-6", "members.xlsx");
        var path = Path.Combine(Path.GetTempPath(), $"members-bool-issue-{Guid.NewGuid():N}.xlsx");
        try
        {
            MemberImportService.SaveIssuesTemplate(path, [staging]);

            using var workbook = new XLWorkbook(path);
            var sheet = workbook.Worksheet("Members");
            int column = Array.IndexOf(MemberImportService.TemplateColumns, "Has Family Member In Church") + 1;
            var cell = sheet.Cell(2, column);
            Assert.True(cell.IsEmpty());
            AssertHighlighted(cell);
        }
        finally
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }

    [Fact]
    public void SaveIssuesTemplate_WritesTemplateValuesAndHighlightsIssueCells()
    {
        var record = BaseRecord("123");
        record.LastName = string.Empty;
        record.OccupationDescription = new string('x', 101);
        var errors = new List<string>();
        MemberImportService.ValidateRecord(
            record,
            new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            errors);
        Assert.NotEmpty(errors);
        var row = new MemberImportRow
        {
            RowNumber = 2,
            FirstName = record.FirstName,
            LastName = record.LastName,
            PhoneNumber = record.PhoneNumber,
            Errors = string.Join(" ", errors),
            Record = record
        };
        var staging = MemberImportStagingService.CreateStaging(row, "batch-5", "members.xlsx");
        var path = Path.Combine(Path.GetTempPath(), $"members-issues-{Guid.NewGuid():N}.xlsx");
        try
        {
            MemberImportService.SaveIssuesTemplate(path, [staging]);

            using var workbook = new XLWorkbook(path);
            var sheet = workbook.Worksheet("Members");
            for (int i = 0; i < MemberImportService.TemplateColumns.Length; i++)
                Assert.Equal(MemberImportService.TemplateColumns[i], sheet.Cell(1, i + 1).GetString());

            int Column(string name) => Array.IndexOf(MemberImportService.TemplateColumns, name) + 1;
            int idColumn = MemberImportService.TemplateColumns.Length + 1;

            Assert.Equal("Kofi", sheet.Cell(2, Column("First Name")).GetString());
            Assert.Equal("123", sheet.Cell(2, Column("Phone Number")).GetString());
            Assert.Equal("Single", sheet.Cell(2, Column("Marital Status")).GetString());
            Assert.Equal(staging.Id, sheet.Cell(2, idColumn).GetString());
            Assert.True(sheet.Column(idColumn).IsHidden);

            AssertHighlighted(sheet.Cell(2, Column("Last Name")));
            AssertHighlighted(sheet.Cell(2, Column("Phone Number")));
            AssertHighlighted(sheet.Cell(2, Column("Occupation Description")));
            AssertNotHighlighted(sheet.Cell(2, Column("First Name")));
            AssertNotHighlighted(sheet.Cell(2, Column("Occupation")));
            Assert.NotNull(workbook.Worksheet("Instructions"));
        }
        finally
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }

    [Fact]
    public void GetIssueColumns_MapsKnownErrorsWithoutConfusingOccupationAndDescription()
    {
        Assert.Equal(["Occupation Description"], MemberImportService.GetIssueColumns(
            "Occupation Description must be 100 characters or fewer."));
        Assert.Equal(["Occupation"], MemberImportService.GetIssueColumns(
            "Occupation must be Self Employed, Employed, Student, Unemployed, Apprentice, or Retired."));

        var columns = MemberImportService.GetIssueColumns(
            "First Name is required. A member with this phone number already exists. This email is repeated in the sheet. Email format is invalid.");
        Assert.Equal(["First Name", "Phone Number", "Email"], columns);
    }

    [Fact]
    public async Task SaveIssuesTemplate_RoundTripsHiddenIssueId_SoFixedRowResolvesOldIssue()
    {
        await using var host = await TestHost.CreateAsync();
        await host.AddMemberAsync("Existing", "Member", Member.Gender.Male, phone: "0240000000");
        var path = Path.Combine(Path.GetTempPath(), $"members-issues-roundtrip-{Guid.NewGuid():N}.xlsx");
        try
        {
            var firstSave = await MemberImportStagingService.SaveImportAsync(
                host.Db,
                new MemberImportResult { Rows = [StagedRow(3, "0240000000")] },
                @"C:\imports\members.xlsx");
            Assert.True(firstSave.Succeeded);
            var pending = (await MemberImportStagingService.LoadPendingAsync(host.Db)).Single();

            MemberImportService.SaveIssuesTemplate(path, [pending]);
            using (var workbook = new XLWorkbook(path))
            {
                var sheet = workbook.Worksheet("Members");
                int Column(string name) => Array.IndexOf(MemberImportService.TemplateColumns, name) + 1;
                sheet.Cell(2, Column("First Name")).Value = "Ama";
                sheet.Cell(2, Column("Last Name")).Value = "Owusu";
                sheet.Cell(2, Column("Phone Number")).Value = "0200000099";
                sheet.Cell(2, Column("Email")).Value = "new@example.com";
                sheet.Cell(2, Column("Date of Birth")).Value = new DateTime(1992, 5, 10);
                workbook.Save();
            }

            host.Db.ChangeTracker.Clear();
            var result = await MemberImportService.ReadAsync(path, host.Db);

            Assert.Null(result.FileError);
            Assert.Equal(1, result.ReadyCount);
            Assert.Equal(0, result.ErrorCount);
            Assert.Equal(pending.Id, result.Rows.Single().PendingIssueId);

            var secondSave = await MemberImportStagingService.SaveImportAsync(host.Db, result, path);

            Assert.True(secondSave.Succeeded);
            Assert.Equal(1, secondSave.ImportedCount);
            Assert.Equal(0, secondSave.StagedCount);
            Assert.Equal(1, secondSave.ResolvedIssueCount);
            Assert.Equal(0, await MemberImportStagingService.CountPendingAsync(host.Db));
            Assert.True(await host.Db.Members.AnyAsync(m =>
                m.FirstName == "Ama" &&
                m.PhoneNumber == "0200000099"));
            var staging = await host.Db.MemberImportStaging.AsNoTracking().SingleAsync(s => s.Id == pending.Id);
            Assert.Equal(MemberImportStagingStatus.Resolved, staging.Status);
            Assert.Null(staging.ValidationErrors);
        }
        finally
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }

    private static void AssertHighlighted(IXLCell cell)
    {
        Assert.Equal(XLFillPatternValues.Solid, cell.Style.Fill.PatternType);
        Assert.Equal(XLColor.FromHtml("#FFC7CE"), cell.Style.Fill.BackgroundColor);
        Assert.Equal(XLColor.FromHtml("#9C0006"), cell.Style.Font.FontColor);
    }

    private static void AssertNotHighlighted(IXLCell cell)
    {
        Assert.NotEqual(XLFillPatternValues.Solid, cell.Style.Fill.PatternType);
    }

    [Fact]
    public async Task Discard_MarksRowDiscarded_AndKeepsHistory()
    {
        await using var host = await TestHost.CreateAsync();
        var staging = MemberImportStagingService.CreateStaging(
            StagedRow(6, "0240000000"),
            "batch-3",
            "members.xlsx");
        host.Db.MemberImportStaging.Add(staging);
        await host.Db.SaveChangesAsync();
        host.Db.ChangeTracker.Clear();

        var pending = (await MemberImportStagingService.LoadPendingAsync(host.Db)).Single();
        await MemberImportStagingService.DiscardAsync(host.Db, pending);

        Assert.Equal(0, await MemberImportStagingService.CountPendingAsync(host.Db));
        var saved = await host.Db.MemberImportStaging.AsNoTracking().SingleAsync(s => s.Id == staging.Id);
        Assert.Equal(MemberImportStagingStatus.Discarded, saved.Status);
        Assert.False(saved.SyncStatus);
        Assert.False(await host.Db.Members.AnyAsync());
    }

    [Fact]
    public async Task DiscardAll_MarksEveryPendingRowDiscarded_AndKeepsResolvedHistory()
    {
        await using var host = await TestHost.CreateAsync();
        var pendingOne = MemberImportStagingService.CreateStaging(
            StagedRow(2, "0240000001"), "batch-4", "members.xlsx");
        var pendingTwo = MemberImportStagingService.CreateStaging(
            StagedRow(3, "0240000002"), "batch-4", "members.xlsx");
        var resolved = MemberImportStagingService.CreateStaging(
            StagedRow(4, "0240000003"), "batch-4", "members.xlsx");
        resolved.Status = MemberImportStagingStatus.Resolved;
        host.Db.MemberImportStaging.AddRange(pendingOne, pendingTwo, resolved);
        await host.Db.SaveChangesAsync();
        host.Db.ChangeTracker.Clear();

        var discardedCount = await MemberImportStagingService.DiscardAllAsync(host.Db);

        Assert.Equal(2, discardedCount);
        Assert.Equal(0, await MemberImportStagingService.CountPendingAsync(host.Db));
        var rows = await host.Db.MemberImportStaging.AsNoTracking().ToListAsync();
        Assert.All(rows.Where(r => r.Id == pendingOne.Id || r.Id == pendingTwo.Id), row =>
        {
            Assert.Equal(MemberImportStagingStatus.Discarded, row.Status);
            Assert.False(row.SyncStatus);
        });
        var history = rows.Single(r => r.Id == resolved.Id);
        Assert.Equal(MemberImportStagingStatus.Resolved, history.Status);
        Assert.False(history.SyncStatus);
    }
}
