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
        public string Status => IsValid ? "Ready" : "Error";
        public string Errors { get; init; } = string.Empty;
        public bool IsValid => string.IsNullOrEmpty(Errors) && Member != null;
        public Member? Member { get; init; }
    }

    public sealed class MemberImportResult
    {
        public List<MemberImportRow> Rows { get; init; } = [];
        public string? FileError { get; init; }
        public int ReadyCount => Rows.Count(r => r.IsValid);
        public int ErrorCount => Rows.Count(r => !r.IsValid);
    }

    public static class MemberImportService
    {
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

        private static readonly string[] RequiredColumns =
        [
            "First Name",
            "Last Name",
            "Gender",
            "Phone Number",
            "Date of Birth",
            "Nationality",
            "Address",
            "Marital Status",
            "Occupation",
            "Education Level",
            "Next of Kin Name",
            "Next of Kin Contact"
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
            instructions.Cell(3, 1).Value = "Required columns: First Name, Last Name, Gender, Phone Number, Date of Birth, Nationality, Address, Marital Status, Occupation, Education Level, Next of Kin Name, Next of Kin Contact.";
            instructions.Cell(4, 1).Value = "Phone numbers must be 10 digits. Dates should be day/month/year, for example 15/03/1990.";
            instructions.Cell(5, 1).Value = "Yes/No fields accept Yes, No, True, False, 1, or 0. Leave Is Active blank to import the member as Active.";
            instructions.Cell(6, 1).Value = "Married members need Spouse Name and Spouse Contact. Baptized members need Baptism Date and Place of Baptism. Members with family in church need Family Member Name and Family Member Contact.";
            instructions.Cell(8, 1).Value = "Allowed values";
            instructions.Cell(8, 1).Style.Font.Bold = true;
            instructions.Cell(9, 1).Value = "Gender: Male, Female";
            instructions.Cell(10, 1).Value = "Marital Status: Married, Single, Widowed, Divorced";
            instructions.Cell(11, 1).Value = "Occupation: Self Employed, Employed, Student, Unemployed, Apprentice, Retired";
            instructions.Cell(12, 1).Value = "Education Level: No Formal Education, Primary School, Secondary School, Tertiary, Post Graduate";
            instructions.Cell(13, 1).Value = "Zone: Galilea Zone, Iron City Zone, Amanfrom Zone, Brigade Zone, Top Town Zone";
            instructions.Column(1).Width = 140;

            workbook.SaveAs(filePath);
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
            string firstName = Read(row, headers, "First Name");
            string lastName = Read(row, headers, "Last Name");
            string otherNames = Read(row, headers, "Other Names");
            string genderText = Read(row, headers, "Gender");
            string phone = NormalizePhone(Read(row, headers, "Phone Number"));
            string email = Read(row, headers, "Email");
            string nationality = Read(row, headers, "Nationality");
            string address = Read(row, headers, "Address");
            string maritalText = Read(row, headers, "Marital Status");
            string spouseName = Read(row, headers, "Spouse Name");
            string spouseContact = NormalizePhone(Read(row, headers, "Spouse Contact"));
            string occupationText = Read(row, headers, "Occupation");
            string educationText = Read(row, headers, "Education Level");
            string nextOfKinName = Read(row, headers, "Next of Kin Name");
            string nextOfKinContact = NormalizePhone(Read(row, headers, "Next of Kin Contact"));
            string zoneText = Read(row, headers, "Zone");
            string motherContact = NormalizePhone(Read(row, headers, "Mother Contact"));
            string fatherContact = NormalizePhone(Read(row, headers, "Father Contact"));
            string familyContact = NormalizePhone(Read(row, headers, "Family Member Contact"));

            if (string.IsNullOrWhiteSpace(firstName))
                errors.Add("First Name is required.");
            else if (firstName.Length > 50)
                errors.Add("First Name must be 50 characters or fewer.");

            if (string.IsNullOrWhiteSpace(lastName))
                errors.Add("Last Name is required.");
            else if (lastName.Length > 50)
                errors.Add("Last Name must be 50 characters or fewer.");

            if (!string.IsNullOrWhiteSpace(otherNames) && otherNames.Length > 50)
                errors.Add("Other Names must be 50 characters or fewer.");

            if (!TryParseEnum(genderText, out Member.Gender gender))
                errors.Add("Gender must be Male or Female.");

            if (string.IsNullOrWhiteSpace(phone))
                errors.Add("Phone Number is required.");
            else if (!Regex.IsMatch(phone, @"^\d{10}$"))
                errors.Add("Phone Number must be 10 digits.");
            else if (existingPhones.Contains(phone))
                errors.Add("A member with this phone number already exists.");
            else if (sheetPhones.Contains(phone))
                errors.Add("This phone number is repeated in the sheet.");

            if (!string.IsNullOrWhiteSpace(email))
            {
                if (email.Length > 50)
                    errors.Add("Email must be 50 characters or fewer.");
                else if (!Regex.IsMatch(email, @"^[^@\s]+@[^@\s]+\.[^@\s]+$"))
                    errors.Add("Email format is invalid.");
                else if (existingEmails.Contains(email))
                    errors.Add("A member with this email already exists.");
                else if (sheetEmails.Contains(email))
                    errors.Add("This email is repeated in the sheet.");
            }

            if (!TryReadDate(row, headers, "Date of Birth", required: true, out var dateOfBirth, errors))
                dateOfBirth = null;
            else if (dateOfBirth > DateTime.Today)
                errors.Add("Date of Birth must be a past date.");

            if (!TryReadDate(row, headers, "Membership Start Date", required: false, out var membershipStart, errors))
                membershipStart = null;

            if (string.IsNullOrWhiteSpace(nationality))
                errors.Add("Nationality is required.");
            else
                CheckMaxLength(errors, nationality, 100, "Nationality");
            if (string.IsNullOrWhiteSpace(address))
                errors.Add("Address is required.");
            else
                CheckMaxLength(errors, address, 200, "Address");

            CheckMaxLength(errors, Read(row, headers, "Location"), 200, "Location");
            CheckMaxLength(errors, Read(row, headers, "Hometown"), 100, "Hometown");
            CheckMaxLength(errors, spouseName, 100, "Spouse Name");
            CheckMaxLength(errors, Read(row, headers, "Occupation Description"), 100, "Occupation Description");
            CheckMaxLength(errors, Read(row, headers, "Mother Name"), 100, "Mother Name");
            CheckMaxLength(errors, Read(row, headers, "Father Name"), 100, "Father Name");
            CheckMaxLength(errors, Read(row, headers, "Family Member Name"), 100, "Family Member Name");
            CheckMaxLength(errors, Read(row, headers, "Role In Church"), 100, "Role In Church");
            CheckMaxLength(errors, Read(row, headers, "Skills"), 500, "Skills");
            CheckMaxLength(errors, Read(row, headers, "Previous Congregation"), 500, "Previous Congregation");

            if (!TryParseEnum(maritalText, out Member.MaritalStatus maritalStatus))
                errors.Add("Marital Status must be Married, Single, Widowed, or Divorced.");
            else if (maritalStatus == Member.MaritalStatus.Married)
            {
                if (string.IsNullOrWhiteSpace(spouseName))
                    errors.Add("Spouse Name is required for a married member.");
                if (string.IsNullOrWhiteSpace(spouseContact))
                    errors.Add("Spouse Contact is required for a married member.");
            }

            if (!string.IsNullOrWhiteSpace(spouseContact) && !Regex.IsMatch(spouseContact, @"^\d{10}$"))
                errors.Add("Spouse Contact must be 10 digits.");

            if (!TryParseEnum(occupationText, out Member.OccupationType occupation))
                errors.Add("Occupation must be Self Employed, Employed, Student, Unemployed, Apprentice, or Retired.");

            if (!TryParseEnum(educationText, out Member.EducationalLevel education))
                errors.Add("Education Level must be No Formal Education, Primary School, Secondary School, Tertiary, or Post Graduate.");

            Member.Zone? zone = null;
            if (!string.IsNullOrWhiteSpace(zoneText))
            {
                if (TryParseEnum(zoneText, out Member.Zone parsedZone))
                    zone = parsedZone;
                else
                    errors.Add("Zone must be Galilea Zone, Iron City Zone, Amanfrom Zone, Brigade Zone, or Top Town Zone.");
            }

            if (!TryReadBool(Read(row, headers, "Is Baptized"), defaultValue: false, out var isBaptized))
                errors.Add("Is Baptized must be Yes or No.");

            DateTime? baptismDate = null;
            string placeOfBaptism = Read(row, headers, "Place of Baptism");
            if (isBaptized)
            {
                if (!TryReadDate(row, headers, "Baptism Date", required: true, out baptismDate, errors))
                    baptismDate = null;
                else if (baptismDate > DateTime.Today)
                    errors.Add("Baptism Date must be a past date.");
                if (string.IsNullOrWhiteSpace(placeOfBaptism))
                    errors.Add("Place of Baptism is required for a baptized member.");
            }
            else
            {
                TryReadDate(row, headers, "Baptism Date", required: false, out baptismDate, errors);
            }

            if (string.IsNullOrWhiteSpace(nextOfKinName))
                errors.Add("Next of Kin Name is required.");
            else
                CheckMaxLength(errors, nextOfKinName, 100, "Next of Kin Name");
            if (string.IsNullOrWhiteSpace(nextOfKinContact))
                errors.Add("Next of Kin Contact is required.");
            else if (!Regex.IsMatch(nextOfKinContact, @"^\d{10}$"))
                errors.Add("Next of Kin Contact must be 10 digits.");

            if (!string.IsNullOrWhiteSpace(motherContact) && !Regex.IsMatch(motherContact, @"^\d{10}$"))
                errors.Add("Mother Contact must be 10 digits.");
            if (!string.IsNullOrWhiteSpace(fatherContact) && !Regex.IsMatch(fatherContact, @"^\d{10}$"))
                errors.Add("Father Contact must be 10 digits.");

            if (!TryReadBool(Read(row, headers, "Has Family Member In Church"), defaultValue: false, out var hasFamily))
                errors.Add("Has Family Member In Church must be Yes or No.");

            string familyName = Read(row, headers, "Family Member Name");
            if (hasFamily)
            {
                if (string.IsNullOrWhiteSpace(familyName))
                    errors.Add("Family Member Name is required.");
                if (string.IsNullOrWhiteSpace(familyContact))
                    errors.Add("Family Member Contact is required.");
                else if (!Regex.IsMatch(familyContact, @"^\d{10}$"))
                    errors.Add("Family Member Contact must be 10 digits.");
            }

            if (!TryReadBool(Read(row, headers, "Is Active"), defaultValue: true, out var isActive))
                errors.Add("Is Active must be Yes or No.");

            if (errors.Count == 0)
            {
                if (!string.IsNullOrWhiteSpace(phone))
                    sheetPhones.Add(phone);
                if (!string.IsNullOrWhiteSpace(email))
                    sheetEmails.Add(email);
            }

            Member? member = null;
            if (errors.Count == 0)
            {
                member = new Member
                {
                    FirstName = firstName.Trim(),
                    LastName = lastName.Trim(),
                    OtherNames = NullIfEmpty(otherNames),
                    Sex = gender,
                    PhoneNumber = phone,
                    Email = NullIfEmpty(email),
                    DateOfBirth = dateOfBirth,
                    MembershipStartDate = membershipStart ?? DateTime.Today,
                    IsActive = isActive,
                    Nationality = nationality.Trim(),
                    Address = address.Trim(),
                    Location = NullIfEmpty(Read(row, headers, "Location")),
                    Hometown = NullIfEmpty(Read(row, headers, "Hometown")),
                    zone = zone,
                    maritalStatus = maritalStatus,
                    SpouseName = NullIfEmpty(spouseName),
                    SpouseContact = NullIfEmpty(spouseContact),
                    occupationType = occupation,
                    OccupationDescription = NullIfEmpty(Read(row, headers, "Occupation Description")),
                    educationalLevel = education,
                    IsBaptized = isBaptized,
                    BaptismDate = baptismDate,
                    PlaceOfBaptism = NullIfEmpty(placeOfBaptism),
                    NextOfKinName = nextOfKinName.Trim(),
                    NextOfKinContact = nextOfKinContact,
                    MotherName = NullIfEmpty(Read(row, headers, "Mother Name")),
                    MotherContact = NullIfEmpty(motherContact),
                    FatherName = NullIfEmpty(Read(row, headers, "Father Name")),
                    FatherContact = NullIfEmpty(fatherContact),
                    HasFamilyMemberInChurch = hasFamily,
                    FamilyMemberName = NullIfEmpty(familyName),
                    FamilyMemberContact = NullIfEmpty(familyContact),
                    MemberRole = NullIfEmpty(Read(row, headers, "Role In Church")),
                    Skills = NullIfEmpty(Read(row, headers, "Skills")),
                    PreviousCongregation = NullIfEmpty(Read(row, headers, "Previous Congregation")),
                    PicturePath = null,
                    LastModified = DateTime.UtcNow,
                    SyncStatus = false
                };
            }

            return new MemberImportRow
            {
                RowNumber = rowNumber,
                FirstName = firstName,
                LastName = lastName,
                PhoneNumber = phone,
                Errors = string.Join(" ", errors),
                Member = member
            };
        }

        private static bool IsEmptyRow(IXLRow row, IEnumerable<int> columns)
        {
            return columns.All(column => string.IsNullOrWhiteSpace(CellText(row.Cell(column))));
        }

        private static string Read(IXLRow row, Dictionary<string, int> headers, string column)
        {
            return headers.TryGetValue(NormalizeHeader(column), out int index)
                ? CellText(row.Cell(index))
                : string.Empty;
        }

        private static bool TryReadDate(IXLRow row, Dictionary<string, int> headers, string column, bool required, out DateTime? value, List<string> errors)
        {
            value = null;
            if (!headers.TryGetValue(NormalizeHeader(column), out int index))
            {
                if (required)
                    errors.Add($"{column} is required.");
                return !required;
            }

            var cell = row.Cell(index);
            if (cell.IsEmpty() || string.IsNullOrWhiteSpace(CellText(cell)))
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

            if (cell.DataType == XLDataType.Number && cell.TryGetValue(out double serial) && serial > 20000 && serial < 80000)
            {
                value = DateTime.FromOADate(serial).Date;
                return true;
            }

            var text = CellText(cell);
            string[] formats = ["d/M/yyyy", "dd/MM/yyyy", "d-M-yyyy", "dd-MM-yyyy", "yyyy-MM-dd", "d/M/yy", "dd/MM/yy"];
            if (DateTime.TryParseExact(text, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed) ||
                DateTime.TryParse(text, CultureInfo.GetCultureInfo("en-GB"), DateTimeStyles.None, out parsed))
            {
                value = parsed.Date;
                return true;
            }

            errors.Add($"{column} must be a date, for example 15/03/1990.");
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

        private static string NormalizePhone(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return string.Empty;

            var digits = new string(value.Where(char.IsDigit).ToArray());
            if (digits.StartsWith("233") && digits.Length == 12)
                digits = "0" + digits[3..];
            if (digits.Length == 9)
                digits = "0" + digits;
            return digits;
        }

        private static bool TryReadBool(string value, bool defaultValue, out bool result)
        {
            if (string.IsNullOrWhiteSpace(value))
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
