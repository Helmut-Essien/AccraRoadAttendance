using AccraRoadAttendance.Data;
using AccraRoadAttendance.Models;
using Microsoft.EntityFrameworkCore;
using NUlid;
using System.IO;

namespace AccraRoadAttendance.Services
{
    public sealed class MemberImportSaveResult
    {
        public int ImportedCount { get; init; }
        public int StagedCount { get; init; }
        public int UpdatedIssueCount { get; init; }
        public int ResolvedIssueCount { get; init; }
        public int SkippedExistingCount { get; init; }
        public string? Error { get; init; }
        public bool Succeeded => string.IsNullOrEmpty(Error);
    }

    /// <summary>
    /// Saves parsed import rows: valid rows go to Members, rows with issues go to
    /// MemberImportStaging so they can be fixed and moved to Members later.
    /// </summary>
    public static class MemberImportStagingService
    {
        public static async Task<MemberImportSaveResult> SaveImportAsync(
            AttendanceDbContext context,
            MemberImportResult result,
            string sourceFilePath,
            CancellationToken cancellationToken = default)
        {
            var validRows = result.Rows.Where(r => r.IsValid && r.Member != null).ToList();
            var invalidRows = result.Rows.Where(r => r.IsIssue).ToList();
            var skippedExistingCount = result.Rows.Count(r => r.IsExistingMember);

            var phones = validRows
                .Select(r => r.Member!.PhoneNumber)
                .Where(p => !string.IsNullOrWhiteSpace(p))
                .Select(p => p!)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            var emails = validRows
                .Select(r => r.Member!.Email)
                .Where(e => !string.IsNullOrWhiteSpace(e))
                .Select(e => e!)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            bool phoneTaken = phones.Count > 0 && await context.Members
                .AnyAsync(m => m.PhoneNumber != null && phones.Contains(m.PhoneNumber), cancellationToken);
            bool emailTaken = emails.Count > 0 && await context.Members
                .AnyAsync(m => m.Email != null && emails.Contains(m.Email), cancellationToken);
            if (phoneTaken || emailTaken)
            {
                return new MemberImportSaveResult
                {
                    Error = "A phone number or email in this file is already saved. Choose the file again to refresh the preview."
                };
            }

            var batchId = Ulid.NewUlid().ToString();
            var fileName = Path.GetFileName(sourceFilePath);
            var now = DateTime.UtcNow;

            var addedMembers = validRows.Select(r => r.Member!).ToList();
            foreach (var member in addedMembers)
            {
                member.LastModified = now;
                member.SyncStatus = false;
            }

            // Reuse existing pending issues so importing the same file again does not
            // create duplicate Import issues. A valid row also resolves any pending
            // issue for the same source row or person instead of leaving it behind.
            var pendingRows = validRows.Count > 0 || invalidRows.Count > 0
                ? await context.MemberImportStaging
                    .Where(s => s.Status == MemberImportStagingStatus.Pending)
                    .OrderBy(s => s.CreatedUtc)
                    .ToListAsync(cancellationToken)
                : [];

            var stagingRows = new List<MemberImportStaging>();
            var matchedPendingIds = new HashSet<string>();
            int updatedIssueCount = 0;
            int resolvedIssueCount = 0;

            foreach (var row in validRows)
            {
                var existing = FindPendingMatch(pendingRows, matchedPendingIds, fileName, row.RowNumber, row.Record, row.PendingIssueId);
                if (existing == null)
                    continue;

                matchedPendingIds.Add(existing.Id);
                existing.ImportBatchId = batchId;
                existing.SourceFileName = fileName;
                existing.SourceRowNumber = row.RowNumber;
                ApplyRecord(existing, row.Record, null);
                existing.Status = MemberImportStagingStatus.Resolved;
                existing.LastModified = now;
                existing.SyncStatus = false;
                resolvedIssueCount++;
            }

            foreach (var row in invalidRows)
            {
                var existing = FindPendingMatch(pendingRows, matchedPendingIds, fileName, row.RowNumber, row.Record, row.PendingIssueId);
                if (existing != null)
                {
                    matchedPendingIds.Add(existing.Id);
                    existing.ImportBatchId = batchId;
                    existing.SourceFileName = fileName;
                    existing.SourceRowNumber = row.RowNumber;
                    ApplyRecord(existing, row.Record, row.Errors);
                    existing.LastModified = now;
                    existing.SyncStatus = false;
                    updatedIssueCount++;
                    continue;
                }

                var staging = CreateStaging(row, batchId, fileName);
                staging.CreatedUtc = now;
                staging.LastModified = now;
                stagingRows.Add(staging);
            }

            if (addedMembers.Count > 0)
                context.Members.AddRange(addedMembers);
            if (stagingRows.Count > 0)
                context.MemberImportStaging.AddRange(stagingRows);

            try
            {
                await context.SaveChangesAsync(cancellationToken);
            }
            catch
            {
                // The Members page reuses this context. A failed save must not leave the
                // new rows Added, or the next save inserts them again alongside the retry.
                foreach (var member in addedMembers)
                    Detach(context, member);
                foreach (var staging in stagingRows)
                    Detach(context, staging);
                foreach (var staging in pendingRows)
                    Detach(context, staging);
                throw;
            }

            return new MemberImportSaveResult
            {
                ImportedCount = addedMembers.Count,
                StagedCount = stagingRows.Count,
                UpdatedIssueCount = updatedIssueCount,
                ResolvedIssueCount = resolvedIssueCount,
                SkippedExistingCount = skippedExistingCount
            };
        }

        public static async Task<List<MemberImportStaging>> LoadPendingAsync(
            AttendanceDbContext context,
            CancellationToken cancellationToken = default)
        {
            return await context.MemberImportStaging
                .AsNoTracking()
                .Where(s => s.Status == MemberImportStagingStatus.Pending)
                .OrderBy(s => s.CreatedUtc)
                .ThenBy(s => s.SourceFileName)
                .ThenBy(s => s.SourceRowNumber)
                .ToListAsync(cancellationToken);
        }

        public static Task<int> CountPendingAsync(
            AttendanceDbContext context,
            CancellationToken cancellationToken = default)
        {
            return context.MemberImportStaging
                .CountAsync(s => s.Status == MemberImportStagingStatus.Pending, cancellationToken);
        }

        /// <summary>
        /// Validates the edited record with the same import rules. If it is clean,
        /// the member is added to Members and the staging row is marked Resolved;
        /// otherwise the staging row keeps the edits and the latest errors.
        /// </summary>
        public static async Task<List<string>> SaveResolutionAsync(
            AttendanceDbContext context,
            MemberImportStaging staging,
            MemberImportRecord record,
            CancellationToken cancellationToken = default)
        {
            var errors = await MemberImportService.ValidateRecordAsync(record, context);
            EnsureStagingAttached(context, staging);
            try
            {
                if (errors.Count > 0)
                {
                    ApplyRecord(staging, record, string.Join(" ", errors));
                    await context.SaveChangesAsync(cancellationToken);
                    return errors;
                }

                var member = MemberImportService.BuildMember(record);
                context.Members.Add(member);

                ApplyRecord(staging, record, null);
                staging.Status = MemberImportStagingStatus.Resolved;
                staging.LastModified = DateTime.UtcNow;
                staging.SyncStatus = false;

                try
                {
                    await context.SaveChangesAsync(cancellationToken);
                }
                catch
                {
                    // Do not leave a failed member insert queued for the next save.
                    context.Entry(member).State = EntityState.Detached;
                    throw;
                }

                return errors;
            }
            finally
            {
                DetachStaging(context, staging);
            }
        }

        public static async Task DiscardAsync(
            AttendanceDbContext context,
            MemberImportStaging staging,
            CancellationToken cancellationToken = default)
        {
            EnsureStagingAttached(context, staging);
            try
            {
                staging.Status = MemberImportStagingStatus.Discarded;
                staging.LastModified = DateTime.UtcNow;
                staging.SyncStatus = false;
                await context.SaveChangesAsync(cancellationToken);
            }
            finally
            {
                DetachStaging(context, staging);
            }
        }

        public static async Task<int> DiscardAllAsync(
            AttendanceDbContext context,
            CancellationToken cancellationToken = default)
        {
            var pending = await context.MemberImportStaging
                .Where(s => s.Status == MemberImportStagingStatus.Pending)
                .ToListAsync(cancellationToken);
            if (pending.Count == 0)
                return 0;

            var now = DateTime.UtcNow;
            foreach (var staging in pending)
            {
                staging.Status = MemberImportStagingStatus.Discarded;
                staging.LastModified = now;
                staging.SyncStatus = false;
            }

            await context.SaveChangesAsync(cancellationToken);
            return pending.Count;
        }

        // Staging rows are loaded AsNoTracking for the issues list. Attach the row the
        // caller is editing and drop any stale tracked copy so SaveChanges updates it.
        private static void EnsureStagingAttached(AttendanceDbContext context, MemberImportStaging staging)
        {
            var tracked = context.MemberImportStaging.Local
                .FirstOrDefault(s => s.Id == staging.Id);
            if (tracked != null && !ReferenceEquals(tracked, staging))
                context.Entry(tracked).State = EntityState.Detached;

            if (context.Entry(staging).State == EntityState.Detached)
                context.MemberImportStaging.Attach(staging);
        }

        private static void DetachStaging(AttendanceDbContext context, MemberImportStaging staging) =>
            Detach(context, staging);

        private static void Detach(AttendanceDbContext context, object entity)
        {
            if (context.Entry(entity).State != EntityState.Detached)
                context.Entry(entity).State = EntityState.Detached;
        }

        public static MemberImportStaging CreateStaging(MemberImportRow row, string batchId, string sourceFileName)
        {
            var staging = new MemberImportStaging
            {
                ImportBatchId = batchId,
                SourceFileName = sourceFileName,
                SourceRowNumber = row.RowNumber,
                Status = MemberImportStagingStatus.Pending
            };
            ApplyRecord(staging, row.Record, row.Errors);
            staging.CreatedUtc = DateTime.UtcNow;
            return staging;
        }

        public static MemberImportRecord ToRecord(MemberImportStaging staging)
        {
            return new MemberImportRecord
            {
                FirstName = staging.FirstName ?? string.Empty,
                LastName = staging.LastName ?? string.Empty,
                OtherNames = staging.OtherNames ?? string.Empty,
                Gender = staging.Gender,
                PhoneNumber = staging.PhoneNumber ?? string.Empty,
                Email = staging.Email ?? string.Empty,
                DateOfBirth = staging.DateOfBirth,
                MembershipStartDate = staging.MembershipStartDate,
                IsActive = staging.IsActive,
                Nationality = staging.Nationality ?? string.Empty,
                Address = staging.Address ?? string.Empty,
                Location = staging.Location ?? string.Empty,
                Hometown = staging.Hometown ?? string.Empty,
                Zone = staging.Zone,
                MaritalStatus = staging.MaritalStatus,
                SpouseName = staging.SpouseName ?? string.Empty,
                SpouseContact = staging.SpouseContact ?? string.Empty,
                Occupation = staging.Occupation,
                OccupationDescription = staging.OccupationDescription ?? string.Empty,
                EducationLevel = staging.EducationLevel,
                IsBaptized = staging.IsBaptized,
                BaptismDate = staging.BaptismDate,
                PlaceOfBaptism = staging.PlaceOfBaptism ?? string.Empty,
                NextOfKinName = staging.NextOfKinName ?? string.Empty,
                NextOfKinContact = staging.NextOfKinContact ?? string.Empty,
                MotherName = staging.MotherName ?? string.Empty,
                MotherContact = staging.MotherContact ?? string.Empty,
                FatherName = staging.FatherName ?? string.Empty,
                FatherContact = staging.FatherContact ?? string.Empty,
                HasFamilyMemberInChurch = staging.HasFamilyMemberInChurch,
                FamilyMemberName = staging.FamilyMemberName ?? string.Empty,
                FamilyMemberContact = staging.FamilyMemberContact ?? string.Empty,
                MemberRole = staging.MemberRole ?? string.Empty,
                Skills = staging.Skills ?? string.Empty,
                PreviousCongregation = staging.PreviousCongregation ?? string.Empty
            };
        }

        public static void ApplyRecord(MemberImportStaging staging, MemberImportRecord record, string? validationErrors)
        {
            staging.FirstName = NullIfEmpty(record.FirstName);
            staging.LastName = NullIfEmpty(record.LastName);
            staging.OtherNames = NullIfEmpty(record.OtherNames);
            staging.Gender = record.Gender;
            staging.PhoneNumber = NullIfEmpty(record.PhoneNumber);
            staging.Email = NullIfEmpty(record.Email);
            staging.DateOfBirth = record.DateOfBirth;
            staging.MembershipStartDate = record.MembershipStartDate;
            staging.IsActive = record.IsActive;
            staging.Nationality = NullIfEmpty(record.Nationality);
            staging.Address = NullIfEmpty(record.Address);
            staging.Location = NullIfEmpty(record.Location);
            staging.Hometown = NullIfEmpty(record.Hometown);
            staging.Zone = record.Zone;
            staging.MaritalStatus = record.MaritalStatus;
            staging.SpouseName = NullIfEmpty(record.SpouseName);
            staging.SpouseContact = NullIfEmpty(record.SpouseContact);
            staging.Occupation = record.Occupation;
            staging.OccupationDescription = NullIfEmpty(record.OccupationDescription);
            staging.EducationLevel = record.EducationLevel;
            staging.IsBaptized = record.IsBaptized;
            staging.BaptismDate = record.BaptismDate;
            staging.PlaceOfBaptism = NullIfEmpty(record.PlaceOfBaptism);
            staging.NextOfKinName = NullIfEmpty(record.NextOfKinName);
            staging.NextOfKinContact = NullIfEmpty(record.NextOfKinContact);
            staging.MotherName = NullIfEmpty(record.MotherName);
            staging.MotherContact = NullIfEmpty(record.MotherContact);
            staging.FatherName = NullIfEmpty(record.FatherName);
            staging.FatherContact = NullIfEmpty(record.FatherContact);
            staging.HasFamilyMemberInChurch = record.HasFamilyMemberInChurch;
            staging.FamilyMemberName = NullIfEmpty(record.FamilyMemberName);
            staging.FamilyMemberContact = NullIfEmpty(record.FamilyMemberContact);
            staging.MemberRole = NullIfEmpty(record.MemberRole);
            staging.Skills = NullIfEmpty(record.Skills);
            staging.PreviousCongregation = NullIfEmpty(record.PreviousCongregation);
            staging.ValidationErrors = validationErrors;
            staging.LastModified = DateTime.UtcNow;
            staging.SyncStatus = false;
        }

        private static MemberImportStaging? FindPendingMatch(
            List<MemberImportStaging> pendingRows,
            HashSet<string> matchedPendingIds,
            string sourceFileName,
            int sourceRowNumber,
            MemberImportRecord record,
            string? pendingIssueId)
        {
            var unmatched = pendingRows
                .Where(s => !matchedPendingIds.Contains(s.Id))
                .ToList();

            if (!string.IsNullOrWhiteSpace(pendingIssueId))
            {
                var byId = unmatched.FirstOrDefault(s =>
                    string.Equals(s.Id, pendingIssueId.Trim(), StringComparison.OrdinalIgnoreCase));
                if (byId != null)
                    return byId;
            }

            // Same file name and row number means the user edited and re-uploaded
            // the same spreadsheet row, even if name, phone, email, or DOB changed.
            return unmatched.FirstOrDefault(s =>
                    s.SourceRowNumber == sourceRowNumber &&
                    string.Equals(
                        Path.GetFileName(s.SourceFileName ?? string.Empty),
                        sourceFileName,
                        StringComparison.OrdinalIgnoreCase))
                ?? unmatched.FirstOrDefault(s => IsSamePendingIssue(s, record));
        }

        private static bool IsSamePendingIssue(MemberImportStaging existing, MemberImportRecord record)
        {
            var existingPhone = MemberImportService.NormalizePhone(existing.PhoneNumber ?? string.Empty);
            var recordPhone = MemberImportService.NormalizePhone(record.PhoneNumber);
            var existingEmail = Clean(existing.Email);
            var recordEmail = Clean(record.Email);
            bool namesSame =
                NameEquals(existing.FirstName, record.FirstName) &&
                NameEquals(existing.LastName, record.LastName);

            if (existingPhone.Length > 0 &&
                string.Equals(existingPhone, recordPhone, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (existingEmail.Length > 0 &&
                string.Equals(existingEmail, recordEmail, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            bool existingHasNoContact = existingPhone.Length == 0 && existingEmail.Length == 0;
            bool recordHasNoContact = recordPhone.Length == 0 && recordEmail.Length == 0;
            return namesSame &&
                existingHasNoContact &&
                recordHasNoContact &&
                existing.DateOfBirth?.Date == record.DateOfBirth?.Date;
        }

        private static bool NameEquals(string? left, string? right) =>
            string.Equals(Clean(left), Clean(right), StringComparison.OrdinalIgnoreCase);

        private static string Clean(string? value) =>
            string.Join(" ", (value ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        private static string? NullIfEmpty(string? value) =>
            string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
