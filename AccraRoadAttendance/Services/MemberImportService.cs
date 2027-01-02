using AccraRoadAttendance.Models;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;

namespace AccraRoadAttendance.Services
{
    public sealed class MemberImportRow
    {
        public int RowNumber { get; init; }
        public string FirstName { get; init; } = string.Empty;
        public string LastName { get; init; } = string.Empty;
        public string PhoneNumber { get; init; } = string.Empty;
        public string? PendingIssueId { get; init; }
        public string Status => IsValid ? "Ready" : IsExistingMember ? "Existing" : "Error";
        public string Errors { get; init; } = string.Empty;
        public bool IsValid => string.IsNullOrEmpty(Errors) && Member != null;
        /// <summary>
        /// True when the only problems are that the phone/email already belongs to a saved member.
        /// Re-importing the same file should skip these rows instead of creating Import issues.
        /// </summary>
        public bool IsExistingMember { get; init; }
        public bool IsIssue => !IsValid && !IsExistingMember;
        public Member? Member { get; init; }
        public MemberImportRecord Record { get; init; } = new();
    }

    public sealed class MemberImportResult
    {
        public List<MemberImportRow> Rows { get; init; } = [];
        public string? FileError { get; init; }
        public int ReadyCount => Rows.Count(r => r.IsValid);
        public int ErrorCount => Rows.Count(r => r.IsIssue);
        public int ExistingCount => Rows.Count(r => r.IsExistingMember);
    }

    public static class MemberImportService
    {
        public const string ExistingPhoneError = "A member with this phone number already exists.";
        public const string ExistingEmailError = "A member with this email already exists.";

        public const string PendingIssueIdColumn = "Import Issue ID";

        public static readonly string[] TemplateColumns =
        [
            "First Name",
            "Last Name",
            "Other Names",
            "Gender",
            "Phone Number",
            "Email",
            "Date of Birth",
            "Membership Start Date",
            "Is Active",
            "Nationality",
            "Address",
            "Location",
            "Hometown",
            "Zone",
            "Marital Status",
            "Spouse Name",
            "Spouse Contact",
            "Occupation",
            "Occupation Description",
            "Education Level",
            "Is Baptized",
            "Baptism Date",
            "Place of Baptism",
            "Next of Kin Name",
            "Next of Kin Contact",
            "Mother Name",
            "Mother Contact",
            "Father Name",
            "Father Contact",
            "Has Family Member In Church",
            "Family Member Name",
            "Family Member Contact",
            "Role In Church",
            "Skills",
            "Previous Congregation"
        ];

        // Temporarily matches the NOT NULL user fields in the Members table:
        // First Name, Last Name, Gender, Marital Status. Everything else is optional.
        private static readonly string[] RequiredColumns =
        [
            "First Name",
            "Last Name",
            "Gender",
            "Marital Status"
        ];

        // Short dates typed as text or produced by Excel's short date formats. Both day-first
        // and month-first orders are accepted, with 2- or 4-digit years and common separators.
        private static readonly string[] DateTextFormats =
        [
            "d/M/yyyy", "dd/MM/yyyy", "d-M-yyyy", "dd-MM-yyyy",
            "M/d/yyyy", "MM/dd/yyyy", "M-d-yyyy", "MM-dd-yyyy",
            "yyyy-MM-dd", "yyyy/M/d", "yyyy/MM/dd", "yyyy.M.d", "yyyy.MM.dd",
            "d/M/yy", "dd/MM/yy", "M/d/yy", "MM/dd/yy",
            "d-M-yy", "dd-MM-yy", "M-d-yy", "MM-dd-yy",
            "d.M.yyyy", "dd.MM.yyyy", "d.M.yy", "dd.MM.yy",
            "M.d.yyyy", "MM.dd.yyyy", "M.d.yy", "MM.dd.yy",
            "d-MMM-yyyy", "dd-MMM-yyyy", "d-MMM-yy", "dd-MMM-yy",
            "d MMM yyyy", "dd MMM yyyy", "d MMM yy", "dd MMM yy",
            "MMM d, yyyy", "MMMM d, yyyy", "MMM d, yy", "MMMM d, yy"
        ];

        // Month/year only entries (used for Baptism Date when the exact day is unknown).
        private static readonly string[] MonthYearTextFormats =
        [
            "M/yyyy", "MM/yyyy", "M-yyyy", "MM-yyyy", "M.yyyy", "MM.yyyy",
            "yyyy/M", "yyyy/MM", "yyyy-M", "yyyy-MM", "yyyy.M", "yyyy.MM",
            "M/yy", "MM/yy", "M-yy", "MM-yy", "M.yy", "MM.yy",
            "MMM yyyy", "MMMM yyyy", "MMM, yyyy", "MMMM, yyyy",
            "MMM-yyyy", "MMMM-yyyy", "MMM yy", "MMMM yy", "MMM, yy", "MMMM, yy"
        ];

        public static void SaveTemplate(string filePath)
        {
            using var workbook = new XLWorkbook();
            var sheet = workbook.Worksheets.Add("Members");
            for (int i = 0; i < TemplateColumns.Length; i++)
            {
                var cell = sheet.Cell(1, i + 1);
                cell.Value = TemplateColumns[i];
                cell.Style.Font.Bold = true;
            }

            foreach (var phoneHeader in new[] { "Phone Number", "Spouse Contact", "Next of Kin Contact", "Mother Contact", "Father Contact", "Family Member Contact" })
            {
                int column = Array.IndexOf(TemplateColumns, phoneHeader) + 1;
                sheet.Column(column).Style.NumberFormat.Format = "@";
            }

            sheet.SheetView.FreezeRows(1);
            sheet.Columns().AdjustToContents();

            var instructions = workbook.Worksheets.Add("Instructions");
            instructions.Cell(1, 1).Value = "How to import members";
            instructions.Cell(1, 1).Style.Font.Bold = true;
            instructions.Cell(2, 1).Value = "Fill one member per row on the Members sheet. Keep the header row. Photos are added later on the member form.";
            instructions.Cell(3, 1).Value = "Required columns: First Name, Last Name, Gender, Marital Status. Other columns are optional.";
            instructions.Cell(4, 1).Value = "Phone numbers and contact numbers, when entered, must be 10 digits. Dates can be short dates, for example 15/03/1990 or 3/15/1990, or Excel date cells.";
            instructions.Cell(5, 1).Value = "Yes/No fields accept Yes, No, True, False, 1, or 0. Leave Is Active blank to import the member as Active.";
            instructions.Cell(6, 1).Value = "All other fields are optional, including spouse, baptism, and family member details. Baptism Date accepts a full date or month/year, for example 03/2010. Blank cells, or placeholders such as - or N/A, are treated as empty and stored as null where the field is nullable.";
            instructions.Cell(7, 1).Value = "Rows with issues are saved to Import issues so you can fix and add them later.";
            instructions.Cell(9, 1).Value = "Allowed values";
            instructions.Cell(9, 1).Style.Font.Bold = true;
            instructions.Cell(10, 1).Value = "Gender: Male, Female";
            instructions.Cell(11, 1).Value = "Marital Status: Married, Single, Widowed, Divorced";
            instructions.Cell(12, 1).Value = "Occupation: Self Employed, Employed, Student, Unemployed, Apprentice, Retired";
            instructions.Cell(13, 1).Value = "Education Level: No Formal Education, Primary School, Secondary School, Tertiary, Post Graduate";
            instructions.Cell(14, 1).Value = "Zone: Galilea Zone, Iron City Zone, Amanfrom Zone, Brigade Zone, Top Town Zone";
            instructions.Column(1).Width = 140;

            workbook.SaveAs(filePath);
        }

        public static void SaveIssuesTemplate(string filePath, IReadOnlyList<MemberImportStaging> issues)
        {
            using var workbook = new XLWorkbook();
            var sheet = workbook.Worksheets.Add("Members");
            for (int i = 0; i < TemplateColumns.Length; i++)
            {
                var cell = sheet.Cell(1, i + 1);
                cell.Value = TemplateColumns[i];
                cell.Style.Font.Bold = true;
            }

            int issueIdColumn = TemplateColumns.Length + 1;
            var issueIdHeader = sheet.Cell(1, issueIdColumn);
            issueIdHeader.Value = PendingIssueIdColumn;
            issueIdHeader.Style.Font.Bold = true;
            sheet.Column(issueIdColumn).Style.NumberFormat.Format = "@";

            foreach (var phoneHeader in new[] { "Phone Number", "Spouse Contact", "Next of Kin Contact", "Mother Contact", "Father Contact", "Family Member Contact" })
            {
                int column = Array.IndexOf(TemplateColumns, phoneHeader) + 1;
                sheet.Column(column).Style.NumberFormat.Format = "@";
            }

            for (int i = 0; i < issues.Count; i++)
            {
                var issue = issues[i];
                int rowNumber = i + 2;
                var issueColumns = GetIssueColumns(issue.ValidationErrors);
                WriteIssueRow(sheet, rowNumber, issue, issueColumns);
                sheet.Cell(rowNumber, issueIdColumn).Value = issue.Id;

                if (issueColumns.Count == 0)
                {
                    for (int column = 1; column <= TemplateColumns.Length; column++)
                        HighlightIssueCell(sheet.Cell(rowNumber, column));
                }
                else
                {
                    foreach (var columnName in issueColumns)
                    {
                        int column = Array.IndexOf(TemplateColumns, columnName) + 1;
                        if (column > 0)
                            HighlightIssueCell(sheet.Cell(rowNumber, column));
                    }
                }
            }

            sheet.SheetView.FreezeRows(1);
            sheet.Columns(1, TemplateColumns.Length).AdjustToContents();
            sheet.Column(issueIdColumn).Hide();

            var instructions = workbook.Worksheets.Add("Instructions");
            instructions.Cell(1, 1).Value = "Fix import issues";
            instructions.Cell(1, 1).Style.Font.Bold = true;
            instructions.Cell(2, 1).Value = "Rows on the Members sheet are the pending import issues. Cells highlighted in red have validation issues.";
            instructions.Cell(3, 1).Value = "Fix the highlighted cells, then upload this file from Members > Import. Do not remove the hidden Import Issue ID column.";
            instructions.Cell(4, 1).Value = "Required columns: First Name, Last Name, Gender, Marital Status. Other columns are optional.";
            instructions.Cell(5, 1).Value = "Phone numbers and contact numbers, when entered, must be 10 digits. Dates can be short dates, for example 15/03/1990 or 3/15/1990, or Excel date cells.";
            instructions.Cell(6, 1).Value = "Yes/No fields accept Yes, No, True, False, 1, or 0. Leave Is Active blank to import the member as Active. Blank cells or placeholders such as - or N/A are treated as empty.";
            instructions.Cell(7, 1).Value = "Allowed values — Gender: Male, Female; Marital Status: Married, Single, Widowed, Divorced; Occupation: Self Employed, Employed, Student, Unemployed, Apprentice, Retired; Education Level: No Formal Education, Primary School, Secondary School, Tertiary, Post Graduate; Zone: Galilea Zone, Iron City Zone, Amanfrom Zone, Brigade Zone, Top Town Zone.";
            instructions.Column(1).Width = 140;

            workbook.SaveAs(filePath);
        }

        public static IReadOnlyList<string> GetIssueColumns(string? validationErrors)
        {
            var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrWhiteSpace(validationErrors))
                return [];

            foreach (var column in TemplateColumns)
            {
                if (validationErrors.Contains($"{column} is required.", StringComparison.OrdinalIgnoreCase) ||
                    validationErrors.Contains($"{column} must ", StringComparison.OrdinalIgnoreCase))
                {
                    found.Add(column);
                }
            }

            if (validationErrors.Contains(ExistingPhoneError, StringComparison.OrdinalIgnoreCase) ||
                validationErrors.Contains("This phone number is repeated in the sheet.", StringComparison.OrdinalIgnoreCase))
            {
                found.Add("Phone Number");
            }

            if (validationErrors.Contains("Email format is invalid.", StringComparison.OrdinalIgnoreCase) ||
                validationErrors.Contains(ExistingEmailError, StringComparison.OrdinalIgnoreCase) ||
                validationErrors.Contains("This email is repeated in the sheet.", StringComparison.OrdinalIgnoreCase))
            {
                found.Add("Email");
            }

            return TemplateColumns.Where(found.Contains).ToList();
        }

        private static void WriteIssueRow(
            IXLWorksheet sheet,
            int row,
            MemberImportStaging issue,
            IReadOnlyList<string> issueColumns)
        {
            bool HasIssue(string column) =>
                issueColumns.Contains(column, StringComparer.OrdinalIgnoreCase);

            SetText(Cell("First Name"), issue.FirstName);
            SetText(Cell("Last Name"), issue.LastName);
            SetText(Cell("Other Names"), issue.OtherNames);
            SetText(Cell("Gender"), DisplayEnum(issue.Gender));
            SetText(Cell("Phone Number"), issue.PhoneNumber);
            SetText(Cell("Email"), issue.Email);
            SetDate(Cell("Date of Birth"), issue.DateOfBirth);
            SetDate(Cell("Membership Start Date"), issue.MembershipStartDate);
            SetText(Cell("Is Active"), HasIssue("Is Active") ? null : issue.IsActive ? "Yes" : "No");
            SetText(Cell("Nationality"), issue.Nationality);
            SetText(Cell("Address"), issue.Address);
            SetText(Cell("Location"), issue.Location);
            SetText(Cell("Hometown"), issue.Hometown);
            SetText(Cell("Zone"), DisplayEnum(issue.Zone));
            SetText(Cell("Marital Status"), DisplayEnum(issue.MaritalStatus));
            SetText(Cell("Spouse Name"), issue.SpouseName);
            SetText(Cell("Spouse Contact"), issue.SpouseContact);
            SetText(Cell("Occupation"), DisplayEnum(issue.Occupation));
            SetText(Cell("Occupation Description"), issue.OccupationDescription);
            SetText(Cell("Education Level"), DisplayEnum(issue.EducationLevel));
            SetText(Cell("Is Baptized"), HasIssue("Is Baptized") ? null : issue.IsBaptized ? "Yes" : "No");
            SetDate(Cell("Baptism Date"), issue.BaptismDate);
            SetText(Cell("Place of Baptism"), issue.PlaceOfBaptism);
            SetText(Cell("Next of Kin Name"), issue.NextOfKinName);
            SetText(Cell("Next of Kin Contact"), issue.NextOfKinContact);
            SetText(Cell("Mother Name"), issue.MotherName);
            SetText(Cell("Mother Contact"), issue.MotherContact);
            SetText(Cell("Father Name"), issue.FatherName);
            SetText(Cell("Father Contact"), issue.FatherContact);
            SetText(
                Cell("Has Family Member In Church"),
                HasIssue("Has Family Member In Church") ? null : issue.HasFamilyMemberInChurch ? "Yes" : "No");
            SetText(Cell("Family Member Name"), issue.FamilyMemberName);
            SetText(Cell("Family Member Contact"), issue.FamilyMemberContact);
            SetText(Cell("Role In Church"), issue.MemberRole);
            SetText(Cell("Skills"), issue.Skills);
            SetText(Cell("Previous Congregation"), issue.PreviousCongregation);

            IXLCell Cell(string column) => sheet.Cell(row, Array.IndexOf(TemplateColumns, column) + 1);
        }

        private static void SetText(IXLCell cell, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value))
                cell.Value = value;
        }

        private static void SetDate(IXLCell cell, DateTime? value)
        {
            if (!value.HasValue)
                return;
            cell.Value = value.Value;
            cell.Style.DateFormat.Format = "dd/MM/yyyy";
        }

        private static string? DisplayEnum<T>(T? value) where T : struct, Enum
        {
            if (!value.HasValue)
                return null;

            var name = value.Value.ToString();
            var field = typeof(T).GetField(name);
            return field?.GetCustomAttribute<DisplayAttribute>()?.Name ?? name;
        }

        private static void HighlightIssueCell(IXLCell cell)
        {
            cell.Style.Fill.PatternType = XLFillPatternValues.Solid;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#FFC7CE");
            cell.Style.Font.FontColor = XLColor.FromHtml("#9C0006");
            cell.Style.Font.Bold = true;
        }

        public static async Task<MemberImportResult> ReadAsync(string filePath, DbContext context)
        {
            using var workbook = new XLWorkbook(filePath);
            var sheet = workbook.Worksheets.FirstOrDefault(w => w.Name.Equals("Members", StringComparison.OrdinalIgnoreCase))
                ?? workbook.Worksheets.First();

            var headerRow = sheet.Row(1);
            var headers = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            int lastColumn = sheet.LastColumnUsed()?.ColumnNumber() ?? 0;
            for (int column = 1; column <= lastColumn; column++)
            {
                var header = NormalizeHeader(headerRow.Cell(column).GetString());
                if (!string.IsNullOrWhiteSpace(header) && !headers.ContainsKey(header))
                    headers[header] = column;
            }

            var missing = RequiredColumns.Where(column => !headers.ContainsKey(NormalizeHeader(column))).ToList();
            if (missing.Count > 0)
            {
                return new MemberImportResult
                {
                    FileError = "The sheet is missing required columns: " + string.Join(", ", missing) + ". Download the template and use those headers."
                };
            }

            var existingPhones = await context.Set<Member>()
                .Where(m => m.PhoneNumber != null)
                .Select(m => m.PhoneNumber!)
                .ToListAsync();
            var existingEmails = await context.Set<Member>()
                .Where(m => m.Email != null)
                .Select(m => m.Email!)
                .ToListAsync();

            var phoneSet = new HashSet<string>(existingPhones, StringComparer.OrdinalIgnoreCase);
            var emailSet = new HashSet<string>(existingEmails, StringComparer.OrdinalIgnoreCase);
            var sheetPhones = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var sheetEmails = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            var rows = new List<MemberImportRow>();
            int lastRow = sheet.LastRowUsed()?.RowNumber() ?? 1;
            for (int rowNumber = 2; rowNumber <= lastRow; rowNumber++)
            {
                var row = sheet.Row(rowNumber);
                if (IsEmptyRow(row, headers.Values))
                    continue;

                rows.Add(ParseRow(row, rowNumber, headers, phoneSet, emailSet, sheetPhones, sheetEmails));
            }

            if (rows.Count == 0)
            {
                return new MemberImportResult
                {
                    FileError = "The sheet has no member rows. Add members under the header row and try again."
                };
            }

            return new MemberImportResult { Rows = rows };
        }

        private static MemberImportRow ParseRow(
            IXLRow row,
            int rowNumber,
            Dictionary<string, int> headers,
            HashSet<string> existingPhones,
            HashSet<string> existingEmails,
            HashSet<string> sheetPhones,
            HashSet<string> sheetEmails)
        {
            var errors = new List<string>();
            var record = new MemberImportRecord
            {
                FirstName = Read(row, headers, "First Name"),
                LastName = Read(row, headers, "Last Name"),
                OtherNames = Read(row, headers, "Other Names"),
                PhoneNumber = NormalizePhone(Read(row, headers, "Phone Number")),
                Email = Read(row, headers, "Email"),
                Nationality = Read(row, headers, "Nationality"),
                Address = Read(row, headers, "Address"),
                Location = Read(row, headers, "Location"),
                Hometown = Read(row, headers, "Hometown"),
                SpouseName = Read(row, headers, "Spouse Name"),
                SpouseContact = NormalizePhone(Read(row, headers, "Spouse Contact")),
                OccupationDescription = Read(row, headers, "Occupation Description"),
                PlaceOfBaptism = Read(row, headers, "Place of Baptism"),
                NextOfKinName = Read(row, headers, "Next of Kin Name"),
                NextOfKinContact = NormalizePhone(Read(row, headers, "Next of Kin Contact")),
                MotherName = Read(row, headers, "Mother Name"),
                MotherContact = NormalizePhone(Read(row, headers, "Mother Contact")),
                FatherName = Read(row, headers, "Father Name"),
                FatherContact = NormalizePhone(Read(row, headers, "Father Contact")),
                FamilyMemberName = Read(row, headers, "Family Member Name"),
                FamilyMemberContact = NormalizePhone(Read(row, headers, "Family Member Contact")),
                MemberRole = Read(row, headers, "Role In Church"),
                Skills = Read(row, headers, "Skills"),
                PreviousCongregation = Read(row, headers, "Previous Congregation")
            };

            string genderText = Read(row, headers, "Gender");
            if (!string.IsNullOrWhiteSpace(genderText) && TryParseEnum(genderText, out Member.Gender parsedGender))
                record.Gender = parsedGender;

            string maritalText = Read(row, headers, "Marital Status");
            if (!string.IsNullOrWhiteSpace(maritalText))
            {
                if (TryParseEnum(maritalText, out Member.MaritalStatus parsedMarital))
                    record.MaritalStatus = parsedMarital;
                else
                    errors.Add("Marital Status must be Married, Single, Widowed, or Divorced.");
            }

            string occupationText = Read(row, headers, "Occupation");
            if (!string.IsNullOrWhiteSpace(occupationText))
            {
                if (TryParseEnum(occupationText, out Member.OccupationType parsedOccupation))
                    record.Occupation = parsedOccupation;
                else
                    errors.Add("Occupation must be Self Employed, Employed, Student, Unemployed, Apprentice, or Retired.");
            }

            string educationText = Read(row, headers, "Education Level");
            if (!string.IsNullOrWhiteSpace(educationText))
            {
                if (TryParseEnum(educationText, out Member.EducationalLevel parsedEducation))
                    record.EducationLevel = parsedEducation;
                else
                    errors.Add("Education Level must be No Formal Education, Primary School, Secondary School, Tertiary, or Post Graduate.");
            }

            string zoneText = Read(row, headers, "Zone");
            if (!string.IsNullOrWhiteSpace(zoneText))
            {
                if (TryParseEnum(zoneText, out Member.Zone parsedZone))
                    record.Zone = parsedZone;
                else
                    errors.Add("Zone must be Galilea Zone, Iron City Zone, Amanfrom Zone, Brigade Zone, or Top Town Zone.");
            }

            if (!TryReadDate(row, headers, "Date of Birth", required: false, out var dateOfBirth, errors))
                dateOfBirth = null;
            record.DateOfBirth = dateOfBirth;

            if (!TryReadDate(row, headers, "Membership Start Date", required: false, out var membershipStart, errors))
                membershipStart = null;
            record.MembershipStartDate = membershipStart;

            if (!TryReadBool(Read(row, headers, "Is Baptized"), defaultValue: false, out var isBaptized))
                errors.Add("Is Baptized must be Yes or No.");
            record.IsBaptized = isBaptized;

            if (!TryReadDate(row, headers, "Baptism Date", required: false, out var baptismDate, errors, allowMonthYear: true))
                baptismDate = null;
            record.BaptismDate = baptismDate;

            if (!TryReadBool(Read(row, headers, "Has Family Member In Church"), defaultValue: false, out var hasFamily))
                errors.Add("Has Family Member In Church must be Yes or No.");
            record.HasFamilyMemberInChurch = hasFamily;

            if (!TryReadBool(Read(row, headers, "Is Active"), defaultValue: true, out var isActive))
                errors.Add("Is Active must be Yes or No.");
            record.IsActive = isActive;

            ValidateRecord(record, existingPhones, existingEmails, sheetPhones, sheetEmails, errors);

            Member? member = errors.Count == 0 ? BuildMember(record) : null;
            bool isExistingMember =
                errors.Contains(ExistingPhoneError) ||
                errors.Contains(ExistingEmailError);
            var pendingIssueId = Read(row, headers, PendingIssueIdColumn);
            return new MemberImportRow
            {
                RowNumber = rowNumber,
                FirstName = record.FirstName,
                LastName = record.LastName,
                PhoneNumber = record.PhoneNumber,
                PendingIssueId = string.IsNullOrWhiteSpace(pendingIssueId) ? null : pendingIssueId,
                Errors = string.Join(" ", errors),
                IsExistingMember = isExistingMember,
                Member = member,
                Record = record
            };
        }

        /// <summary>
        /// Runs the shared import rules (required fields, formats, duplicates).
        /// Required fields match the NOT NULL user fields in the Members table.
        /// Used by the Excel parser and the resolve-issue flow.
        /// </summary>
        public static void ValidateRecord(
            MemberImportRecord record,
            HashSet<string> existingPhones,
            HashSet<string> existingEmails,
            HashSet<string>? sheetPhones,
            HashSet<string>? sheetEmails,
            List<string> errors)
        {
            NormalizeRecord(record);

            if (string.IsNullOrWhiteSpace(record.FirstName))
                errors.Add("First Name is required.");
            else if (record.FirstName.Length > 50)
                errors.Add("First Name must be 50 characters or fewer.");

            if (string.IsNullOrWhiteSpace(record.LastName))
                errors.Add("Last Name is required.");
            else if (record.LastName.Length > 50)
                errors.Add("Last Name must be 50 characters or fewer.");

            if (!string.IsNullOrWhiteSpace(record.OtherNames) && record.OtherNames.Length > 50)
                errors.Add("Other Names must be 50 characters or fewer.");

            if (record.Gender == null)
                errors.Add("Gender must be Male or Female.");

            if (!string.IsNullOrWhiteSpace(record.PhoneNumber))
            {
                if (!Regex.IsMatch(record.PhoneNumber, @"^\d{10}$"))
                    errors.Add("Phone Number must be 10 digits.");
                else if (existingPhones.Contains(record.PhoneNumber))
                    errors.Add(ExistingPhoneError);
                else if (sheetPhones != null && sheetPhones.Contains(record.PhoneNumber))
                    errors.Add("This phone number is repeated in the sheet.");
            }

            if (!string.IsNullOrWhiteSpace(record.Email))
            {
                if (record.Email.Length > 50)
                    errors.Add("Email must be 50 characters or fewer.");
                else if (!Regex.IsMatch(record.Email, @"^[^@\s]+@[^@\s]+\.[^@\s]+$"))
                    errors.Add("Email format is invalid.");
                else if (existingEmails.Contains(record.Email))
                    errors.Add(ExistingEmailError);
                else if (sheetEmails != null && sheetEmails.Contains(record.Email))
                    errors.Add("This email is repeated in the sheet.");
            }

            if (record.DateOfBirth.HasValue && record.DateOfBirth > DateTime.Today)
                errors.Add("Date of Birth must be a past date.");

            CheckMaxLength(errors, record.Nationality, 100, "Nationality");
            CheckMaxLength(errors, record.Address, 200, "Address");
            CheckMaxLength(errors, record.Location, 200, "Location");
            CheckMaxLength(errors, record.Hometown, 100, "Hometown");
            CheckMaxLength(errors, record.SpouseName, 100, "Spouse Name");
            CheckMaxLength(errors, record.OccupationDescription, 100, "Occupation Description");
            CheckMaxLength(errors, record.MotherName, 100, "Mother Name");
            CheckMaxLength(errors, record.FatherName, 100, "Father Name");
            CheckMaxLength(errors, record.FamilyMemberName, 100, "Family Member Name");
            CheckMaxLength(errors, record.MemberRole, 100, "Role In Church");
            CheckMaxLength(errors, record.Skills, 500, "Skills");
            CheckMaxLength(errors, record.PreviousCongregation, 500, "Previous Congregation");

            // Marital Status is NOT NULL in the Members table, so it is required.
            if (!record.MaritalStatus.HasValue)
                errors.Add("Marital Status is required.");

            // Spouse, baptism, and family member details are nullable in the database,
            // so they are optional. Formats still apply when a value is present.
            if (!string.IsNullOrWhiteSpace(record.SpouseContact) && !Regex.IsMatch(record.SpouseContact, @"^\d{10}$"))
                errors.Add("Spouse Contact must be 10 digits.");

            if (record.BaptismDate.HasValue && record.BaptismDate > DateTime.Today)
                errors.Add("Baptism Date must be a past date.");

            CheckMaxLength(errors, record.NextOfKinName, 100, "Next of Kin Name");
            if (!string.IsNullOrWhiteSpace(record.NextOfKinContact) && !Regex.IsMatch(record.NextOfKinContact, @"^\d{10}$"))
                errors.Add("Next of Kin Contact must be 10 digits.");

            if (!string.IsNullOrWhiteSpace(record.MotherContact) && !Regex.IsMatch(record.MotherContact, @"^\d{10}$"))
                errors.Add("Mother Contact must be 10 digits.");
            if (!string.IsNullOrWhiteSpace(record.FatherContact) && !Regex.IsMatch(record.FatherContact, @"^\d{10}$"))
                errors.Add("Father Contact must be 10 digits.");
            if (!string.IsNullOrWhiteSpace(record.FamilyMemberContact) && !Regex.IsMatch(record.FamilyMemberContact, @"^\d{10}$"))
                errors.Add("Family Member Contact must be 10 digits.");

            if (errors.Count == 0)
            {
                if (sheetPhones != null && !string.IsNullOrWhiteSpace(record.PhoneNumber))
                    sheetPhones.Add(record.PhoneNumber);
                if (sheetEmails != null && !string.IsNullOrWhiteSpace(record.Email))
                    sheetEmails.Add(record.Email);
            }
        }

        public static async Task<List<string>> ValidateRecordAsync(MemberImportRecord record, DbContext context)
        {
            var existingPhones = await context.Set<Member>()
                .Where(m => m.PhoneNumber != null)
                .Select(m => m.PhoneNumber!)
                .ToListAsync();
            var existingEmails = await context.Set<Member>()
                .Where(m => m.Email != null)
                .Select(m => m.Email!)
                .ToListAsync();

            var errors = new List<string>();
            ValidateRecord(
                record,
                new HashSet<string>(existingPhones, StringComparer.OrdinalIgnoreCase),
                new HashSet<string>(existingEmails, StringComparer.OrdinalIgnoreCase),
                sheetPhones: null,
                sheetEmails: null,
                errors);
            return errors;
        }

        public static Member BuildMember(MemberImportRecord record)
        {
            NormalizeRecord(record);

            return new Member
            {
                FirstName = record.FirstName,
                LastName = record.LastName,
                OtherNames = NullIfEmpty(record.OtherNames),
                Sex = record.Gender ?? default,
                PhoneNumber = NullIfEmpty(record.PhoneNumber),
                Email = NullIfEmpty(record.Email),
                DateOfBirth = record.DateOfBirth,
                MembershipStartDate = record.MembershipStartDate ?? DateTime.Today,
                IsActive = record.IsActive,
                Nationality = NullIfEmpty(record.Nationality),
                Address = NullIfEmpty(record.Address),
                Location = NullIfEmpty(record.Location),
                Hometown = NullIfEmpty(record.Hometown),
                zone = record.Zone,
                maritalStatus = record.MaritalStatus ?? default,
                SpouseName = NullIfEmpty(record.SpouseName),
                SpouseContact = NullIfEmpty(record.SpouseContact),
                occupationType = record.Occupation,
                OccupationDescription = NullIfEmpty(record.OccupationDescription),
                educationalLevel = record.EducationLevel,
                IsBaptized = record.IsBaptized,
                BaptismDate = record.BaptismDate,
                PlaceOfBaptism = NullIfEmpty(record.PlaceOfBaptism),
                NextOfKinName = NullIfEmpty(record.NextOfKinName),
                NextOfKinContact = NullIfEmpty(record.NextOfKinContact),
                MotherName = NullIfEmpty(record.MotherName),
                MotherContact = NullIfEmpty(record.MotherContact),
                FatherName = NullIfEmpty(record.FatherName),
                FatherContact = NullIfEmpty(record.FatherContact),
                HasFamilyMemberInChurch = record.HasFamilyMemberInChurch,
                FamilyMemberName = NullIfEmpty(record.FamilyMemberName),
                FamilyMemberContact = NullIfEmpty(record.FamilyMemberContact),
                MemberRole = NullIfEmpty(record.MemberRole),
                Skills = NullIfEmpty(record.Skills),
                PreviousCongregation = NullIfEmpty(record.PreviousCongregation),
                PicturePath = null,
                LastModified = DateTime.UtcNow,
                SyncStatus = false
            };
        }

        public static string NormalizePhone(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || IsPlaceholderValue(value))
                return string.Empty;

            var digits = new string(value.Where(char.IsDigit).ToArray());
            if (digits.Length == 0)
                return value.Trim();
            if (digits.StartsWith("233") && digits.Length == 12)
                digits = "0" + digits[3..];
            if (digits.Length == 9)
                digits = "0" + digits;
            return digits;
        }

        private static void NormalizeRecord(MemberImportRecord record)
        {
            record.FirstName = NormalizeText(record.FirstName);
            record.LastName = NormalizeText(record.LastName);
            record.OtherNames = NormalizeText(record.OtherNames);
            record.PhoneNumber = NormalizePhone(record.PhoneNumber);
            record.Email = NormalizeText(record.Email);
            record.Nationality = NormalizeText(record.Nationality);
            record.Address = NormalizeText(record.Address);
            record.Location = NormalizeText(record.Location);
            record.Hometown = NormalizeText(record.Hometown);
            record.SpouseName = NormalizeText(record.SpouseName);
            record.SpouseContact = NormalizePhone(record.SpouseContact);
            record.OccupationDescription = NormalizeText(record.OccupationDescription);
            record.PlaceOfBaptism = NormalizeText(record.PlaceOfBaptism);
            record.NextOfKinName = NormalizeText(record.NextOfKinName);
            record.NextOfKinContact = NormalizePhone(record.NextOfKinContact);
            record.MotherName = NormalizeText(record.MotherName);
            record.MotherContact = NormalizePhone(record.MotherContact);
            record.FatherName = NormalizeText(record.FatherName);
            record.FatherContact = NormalizePhone(record.FatherContact);
            record.FamilyMemberName = NormalizeText(record.FamilyMemberName);
            record.FamilyMemberContact = NormalizePhone(record.FamilyMemberContact);
            record.MemberRole = NormalizeText(record.MemberRole);
            record.Skills = NormalizeText(record.Skills);
            record.PreviousCongregation = NormalizeText(record.PreviousCongregation);
        }

        private static string NormalizeText(string? value) =>
            IsPlaceholderValue(value) ? string.Empty : value?.Trim() ?? string.Empty;

        /// <summary>
        /// Spreadsheets commonly use placeholders such as "-" or "N/A" for empty cells.
        /// Treat them as blank so nullable fields are stored as null and optional format
        /// rules do not flag them.
        /// </summary>
        private static bool IsPlaceholderValue(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return false;

            var trimmed = value.Trim();
            return trimmed is "-" or "--" or "—" or "–" ||
                trimmed.Equals("N/A", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsEmptyRow(IXLRow row, IEnumerable<int> columns)
        {
            return columns.All(column => string.IsNullOrWhiteSpace(CellText(row.Cell(column))));
        }

        private static string Read(IXLRow row, Dictionary<string, int> headers, string column)
        {
            if (!headers.TryGetValue(NormalizeHeader(column), out int index))
                return string.Empty;

            var text = CellText(row.Cell(index));
            return IsPlaceholderValue(text) ? string.Empty : text;
        }

        private static bool TryReadDate(IXLRow row, Dictionary<string, int> headers, string column, bool required, out DateTime? value, List<string> errors, bool allowMonthYear = false)
        {
            value = null;
            if (!headers.TryGetValue(NormalizeHeader(column), out int index))
            {
                if (required)
                    errors.Add($"{column} is required.");
                return !required;
            }

            var cell = row.Cell(index);
            var cellText = CellText(cell);
            if (cell.IsEmpty() || string.IsNullOrWhiteSpace(cellText) || IsPlaceholderValue(cellText))
            {
                if (required)
                    errors.Add($"{column} is required.");
                return !required;
            }

            if (cell.DataType == XLDataType.DateTime)
            {
                value = cell.GetDateTime().Date;
                return true;
            }

            if (cell.DataType == XLDataType.Number && cell.TryGetValue(out double serial) && serial >= 1 && serial <= 2958465)
            {
                bool isDateFormatted = cell.Style.DateFormat.NumberFormatId != -1
                    || !string.IsNullOrWhiteSpace(cell.Style.DateFormat.Format);
                if (isDateFormatted || (serial >= 20000 && serial <= 80000))
                {
                    value = DateTime.FromOADate(serial).Date;
                    return true;
                }
            }

            var text = cellText;
            if (allowMonthYear && TryParseMonthYearText(text, out var monthYear))
            {
                value = monthYear;
                return true;
            }

            if (TryParseDateText(text, out var parsed))
            {
                value = parsed;
                return true;
            }

            errors.Add(allowMonthYear
                ? $"{column} must be a date or month/year, for example 15/03/1990 or 03/2010."
                : $"{column} must be a date, for example 15/03/1990 or 3/15/1990.");
            return false;
        }

        /// <summary>
        /// Parses Excel short date text (for example 3/15/1990, 15/03/1990, 3/15/90,
        /// 15-03-1990, 15.03.1990, or 15-Mar-1990) into a date.
        /// </summary>
        public static bool TryParseDateText(string? text, out DateTime value)
        {
            value = default;
            if (string.IsNullOrWhiteSpace(text))
                return false;

            text = text.Trim();
            if (DateTime.TryParseExact(text, DateTextFormats, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var parsed))
            {
                value = parsed.Date;
                return true;
            }

            // A month/year value is not a full date; only fields that allow partial dates handle it.
            if (TryParseMonthYearText(text, out _))
                return false;

            if (DateTime.TryParse(text, CultureInfo.GetCultureInfo("en-GB"), DateTimeStyles.AllowWhiteSpaces, out parsed) ||
                DateTime.TryParse(text, CultureInfo.GetCultureInfo("en-US"), DateTimeStyles.AllowWhiteSpaces, out parsed) ||
                DateTime.TryParse(text, CultureInfo.CurrentCulture, DateTimeStyles.AllowWhiteSpaces, out parsed))
            {
                value = parsed.Date;
                return true;
            }

            return false;
        }

        /// <summary>
        /// Parses a month/year entry such as 03/2010, 2010-03, or March 2010.
        /// The returned date is normalized to the first day of that month.
        /// </summary>
        public static bool TryParseMonthYearText(string? text, out DateTime value)
        {
            value = default;
            if (string.IsNullOrWhiteSpace(text))
                return false;

            text = text.Trim();
            if (DateTime.TryParseExact(text, MonthYearTextFormats, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var parsed))
            {
                value = new DateTime(parsed.Year, parsed.Month, 1);
                return true;
            }

            return false;
        }

        private static string CellText(IXLCell cell)
        {
            if (cell.IsEmpty())
                return string.Empty;

            if (cell.DataType == XLDataType.DateTime)
                return cell.GetDateTime().ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

            if (cell.DataType == XLDataType.Number)
            {
                double number = cell.GetDouble();
                if (Math.Abs(number - Math.Round(number)) < 0.0000001)
                    return ((long)Math.Round(number)).ToString(CultureInfo.InvariantCulture);
                return number.ToString(CultureInfo.InvariantCulture);
            }

            if (cell.DataType == XLDataType.Boolean)
                return cell.GetBoolean() ? "Yes" : "No";

            return cell.GetFormattedString().Trim();
        }

        private static bool TryReadBool(string value, bool defaultValue, out bool result)
        {
            if (string.IsNullOrWhiteSpace(value) || IsPlaceholderValue(value))
            {
                result = defaultValue;
                return true;
            }

            switch (value.Trim().ToLowerInvariant())
            {
                case "yes":
                case "y":
                case "true":
                case "1":
                    result = true;
                    return true;
                case "no":
                case "n":
                case "false":
                case "0":
                    result = false;
                    return true;
                default:
                    result = defaultValue;
                    return false;
            }
        }

        private static bool TryParseEnum<T>(string value, out T result) where T : struct, Enum
        {
            result = default;
            if (string.IsNullOrWhiteSpace(value))
                return false;

            var compact = Compact(value);
            foreach (var name in Enum.GetNames<T>())
            {
                if (Compact(name).Equals(compact, StringComparison.OrdinalIgnoreCase))
                {
                    result = Enum.Parse<T>(name);
                    return true;
                }

                var field = typeof(T).GetField(name);
                var display = field?.GetCustomAttribute<DisplayAttribute>()?.Name;
                if (!string.IsNullOrWhiteSpace(display) && Compact(display).Equals(compact, StringComparison.OrdinalIgnoreCase))
                {
                    result = Enum.Parse<T>(name);
                    return true;
                }
            }

            return false;
        }

        private static string NormalizeHeader(string value) =>
            string.Join(" ", value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        private static string Compact(string value) =>
            new string(value.Where(c => !char.IsWhiteSpace(c) && c != '-' && c != '_').ToArray());

        private static void CheckMaxLength(List<string> errors, string value, int maxLength, string fieldName)
        {
            if (!string.IsNullOrWhiteSpace(value) && value.Trim().Length > maxLength)
                errors.Add($"{fieldName} must be {maxLength} characters or fewer.");
        }

        private static string? NullIfEmpty(string value) =>
            string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
