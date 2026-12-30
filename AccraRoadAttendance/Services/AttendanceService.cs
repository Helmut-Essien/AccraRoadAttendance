using AccraRoadAttendance.Data;
using AccraRoadAttendance.Models;
using Microsoft.EntityFrameworkCore;

namespace AccraRoadAttendance.Services
{
    public sealed class AttendanceRoll
    {
        public DateTime ServiceDate { get; init; }
        public ServiceType? ServiceType { get; init; }
        public List<Models.Attendance> Records { get; init; } = [];
        public int SavedVisitors { get; init; }
        public int SavedChildren { get; init; }
        public decimal SavedOffering { get; init; }
        public string SavedTheme { get; init; } = string.Empty;
        public bool HasExistingRecords { get; init; }
        public DateTime? LastSavedUtc { get; init; }
        public string? RecordedByEmail { get; init; }
        public string? LastModifiedByEmail { get; init; }
    }

    public sealed record AttendanceEntry(string MemberId, AttendanceStatus Status, string? Notes);

    public sealed class AttendanceSaveRequest
    {
        public DateTime ServiceDate { get; init; }
        public ServiceType ServiceType { get; init; }
        public List<AttendanceEntry> Entries { get; init; } = [];
        public int Visitors { get; init; }
        public int Children { get; init; }
        public decimal OfferingAmount { get; init; }
        public string? ServiceTheme { get; init; }
    }

    public sealed class AttendanceSaveResult
    {
        public int InsertedCount { get; init; }
        public int UpdatedCount { get; init; }
        public int UnchangedCount { get; init; }
        public int TotalPresent { get; init; }
        public int TotalMalePresent { get; init; }
        public int TotalFemalePresent { get; init; }
        public int TotalActiveMembers { get; init; }
        public DateTime SavedAtUtc { get; init; }
    }

    /// <summary>
    /// Owns loading the attendance roll and saving attendance + summary for a service.
    /// UI code should only collect user input and display results.
    /// </summary>
    public class AttendanceService
    {
        public const int MaxNotesLength = 500;
        public const int MaxThemeLength = 500;

        private readonly AttendanceDbContext _context;
        private readonly CurrentUserService _currentUserService;

        public AttendanceService(AttendanceDbContext context, CurrentUserService currentUserService)
        {
            _context = context;
            _currentUserService = currentUserService;
        }

        /// <summary>
        /// Loads active members (alphabetically) merged with any existing attendance
        /// for the selected date and service type. Every member without a saved record
        /// defaults to <see cref="AttendanceStatus.Absent"/>.
        /// </summary>
        public async Task<AttendanceRoll> LoadRollAsync(DateTime serviceDate, ServiceType? serviceType)
        {
            serviceDate = serviceDate.Date;

            var members = await _context.Members
                .AsNoTracking()
                .Where(m => m.IsActive)
                .OrderBy(m => m.LastName)
                .ThenBy(m => m.FirstName)
                .ThenBy(m => m.OtherNames)
                .ToListAsync();

            var existingRecords = new List<Models.Attendance>();
            ChurchAttendanceSummary? summary = null;

            if (serviceType.HasValue)
            {
                existingRecords = await _context.Attendances
                    .AsNoTracking()
                    .Where(a => a.ServiceDate == serviceDate && a.ServiceType == serviceType.Value)
                    .ToListAsync();

                summary = await _context.ChurchAttendanceSummaries
                    .AsNoTracking()
                    .FirstOrDefaultAsync(s => s.SummaryDate == serviceDate && s.ServiceType == serviceType.Value);
            }

            var existingByMember = existingRecords
                .Where(a => a.MemberId != null)
                .GroupBy(a => a.MemberId!)
                .ToDictionary(g => g.Key, g => g.First());

            var records = members.Select(member =>
            {
                existingByMember.TryGetValue(member.Id, out var existing);
                return new Models.Attendance
                {
                    MemberId = member.Id,
                    Member = member,
                    ServiceDate = serviceDate,
                    ServiceType = serviceType ?? ServiceType.SundayService,
                    Status = existing?.Status ?? AttendanceStatus.Absent,
                    RecordedAt = existing?.RecordedAt ?? DateTime.UtcNow,
                    Notes = existing?.Notes ?? string.Empty
                };
            }).ToList();

            var recordedByEmail = await ResolveEmailAsync(summary?.RecordedByUserId);
            var lastModifiedByEmail = await ResolveEmailAsync(summary?.LastModifiedByUserId);

            return new AttendanceRoll
            {
                ServiceDate = serviceDate,
                ServiceType = serviceType,
                Records = records,
                SavedVisitors = summary?.Visitors ?? 0,
                SavedChildren = summary?.Children ?? 0,
                SavedOffering = summary?.OfferingAmount ?? 0,
                SavedTheme = summary?.ServiceTheme ?? string.Empty,
                HasExistingRecords = existingRecords.Count > 0 || summary != null,
                LastSavedUtc = summary == null
                    ? null
                    : DateTime.SpecifyKind(summary.SummaryLastModified, DateTimeKind.Utc),
                RecordedByEmail = recordedByEmail,
                LastModifiedByEmail = lastModifiedByEmail
            };
        }

        public async Task<bool> HasExistingRecordsAsync(DateTime serviceDate, ServiceType serviceType)
        {
            var date = serviceDate.Date;
            // A summary without member rows is possible for legacy/empty-roll data, so check both.
            return await _context.Attendances.AnyAsync(a => a.ServiceDate == date && a.ServiceType == serviceType)
                || await _context.ChurchAttendanceSummaries.AnyAsync(s => s.SummaryDate == date && s.ServiceType == serviceType);
        }

        public async Task<AttendanceSaveResult> SaveAsync(AttendanceSaveRequest request)
        {
            Validate(request);

            var serviceDate = request.ServiceDate.Date;
            var serviceType = request.ServiceType;
            var now = DateTime.UtcNow;
            var userId = _currentUserService.GetUserId();
            var serviceTheme = NormalizeText(request.ServiceTheme, MaxThemeLength, "Service theme");

            var entriesByMember = request.Entries
                .GroupBy(e => e.MemberId)
                .ToDictionary(g => g.Key, g => g.Last());

            await using var transaction = await _context.Database.BeginTransactionAsync();
            try
            {
                var activeMembers = await _context.Members
                    .AsNoTracking()
                    .Where(m => m.IsActive)
                    .Select(m => new { m.Id, m.Sex })
                    .ToListAsync();
                var activeById = activeMembers.ToDictionary(m => m.Id);

                var existingRecords = await _context.Attendances
                    .Where(a => a.ServiceDate == serviceDate && a.ServiceType == serviceType)
                    .ToListAsync();
                var existingByMember = existingRecords
                    .Where(a => a.MemberId != null)
                    .GroupBy(a => a.MemberId!)
                    .ToDictionary(g => g.Key, g => g.First());

                int inserted = 0, updated = 0, unchanged = 0;

                foreach (var entry in entriesByMember.Values)
                {
                    // Skip members who were deactivated after the roll was loaded.
                    if (!activeById.ContainsKey(entry.MemberId))
                        continue;

                    var notes = NormalizeText(entry.Notes, MaxNotesLength, "Notes");

                    if (existingByMember.TryGetValue(entry.MemberId, out var existing))
                    {
                        var oldNotes = string.IsNullOrWhiteSpace(existing.Notes) ? null : existing.Notes;
                        if (existing.Status == entry.Status && string.Equals(oldNotes, notes, StringComparison.Ordinal))
                        {
                            unchanged++;
                            continue;
                        }

                        existing.Status = entry.Status;
                        existing.Notes = notes;
                        existing.LastModifiedByUserId = userId;
                        existing.AttendanceLastModified = now;
                        existing.AttendanceSyncStatus = false;
                        updated++;
                    }
                    else
                    {
                        _context.Attendances.Add(CreateNewAttendance(
                            entry.MemberId, serviceDate, serviceType, entry.Status, notes, now, userId));
                        inserted++;
                    }
                }

                // Any active member missing from the submitted entries (for example, a member
                // added after the roll was loaded) is still part of the roll and defaults to Absent.
                foreach (var member in activeMembers)
                {
                    if (entriesByMember.ContainsKey(member.Id) || existingByMember.ContainsKey(member.Id))
                        continue;

                    _context.Attendances.Add(CreateNewAttendance(
                        member.Id, serviceDate, serviceType, AttendanceStatus.Absent, null, now, userId));
                    inserted++;
                }

                // Totals are based on the current active roll.
                var statusByMember = new Dictionary<string, AttendanceStatus>();
                foreach (var member in activeMembers)
                {
                    if (entriesByMember.TryGetValue(member.Id, out var entry))
                        statusByMember[member.Id] = entry.Status;
                    else if (existingByMember.TryGetValue(member.Id, out var existing))
                        statusByMember[member.Id] = existing.Status;
                    else
                        statusByMember[member.Id] = AttendanceStatus.Absent;
                }

                int totalPresent = 0, totalMalePresent = 0, totalFemalePresent = 0;
                foreach (var member in activeMembers)
                {
                    if (statusByMember[member.Id] != AttendanceStatus.Present)
                        continue;

                    totalPresent++;
                    if (member.Sex == Member.Gender.Male) totalMalePresent++;
                    else if (member.Sex == Member.Gender.Female) totalFemalePresent++;
                }

                var summary = await _context.ChurchAttendanceSummaries
                    .FirstOrDefaultAsync(s => s.SummaryDate == serviceDate && s.ServiceType == serviceType);

                if (summary == null)
                {
                    summary = new ChurchAttendanceSummary
                    {
                        SummaryDate = serviceDate,
                        ServiceType = serviceType,
                        RecordedByUserId = userId
                    };
                    _context.ChurchAttendanceSummaries.Add(summary);
                }

                summary.TotalPresent = totalPresent;
                summary.TotalMalePresent = totalMalePresent;
                summary.TotalFemalePresent = totalFemalePresent;
                summary.TotalMembers = activeMembers.Count;
                summary.Visitors = request.Visitors;
                summary.Children = request.Children;
                summary.OfferingAmount = request.OfferingAmount;
                summary.ServiceTheme = serviceTheme;
                summary.SummaryLastModified = now;
                summary.SummarySyncStatus = false;
                summary.LastModifiedByUserId = userId;

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                _context.ChangeTracker.Clear();

                return new AttendanceSaveResult
                {
                    InsertedCount = inserted,
                    UpdatedCount = updated,
                    UnchangedCount = unchanged,
                    TotalPresent = totalPresent,
                    TotalMalePresent = totalMalePresent,
                    TotalFemalePresent = totalFemalePresent,
                    TotalActiveMembers = activeMembers.Count,
                    SavedAtUtc = now
                };
            }
            catch
            {
                await transaction.RollbackAsync();
                _context.ChangeTracker.Clear();
                throw;
            }
        }

        private static Models.Attendance CreateNewAttendance(
            string memberId,
            DateTime serviceDate,
            ServiceType serviceType,
            AttendanceStatus status,
            string? notes,
            DateTime now,
            string? userId) => new()
        {
            MemberId = memberId,
            Member = null!,
            ServiceDate = serviceDate,
            ServiceType = serviceType,
            Status = status,
            Notes = notes,
            RecordedAt = now,
            AttendanceLastModified = now,
            AttendanceSyncStatus = false,
            RecordedByUserId = userId,
            LastModifiedByUserId = userId
        };

        private static void Validate(AttendanceSaveRequest request)
        {
            if (request.ServiceDate == default)
                throw new ArgumentException("Please select a service date.");
            if (request.ServiceDate.Date > DateTime.Today)
                throw new ArgumentException("Attendance cannot be saved for a future date.");
            if (!Enum.IsDefined(request.ServiceType))
                throw new ArgumentException("Please select a valid service type.");
            if (request.Visitors < 0)
                throw new ArgumentException("Visitors cannot be negative.");
            if (request.Children < 0)
                throw new ArgumentException("Children cannot be negative.");
            if (request.OfferingAmount < 0)
                throw new ArgumentException("Offering amount cannot be negative.");
            if ((request.ServiceTheme?.Trim().Length ?? 0) > MaxThemeLength)
                throw new ArgumentException($"Service theme cannot exceed {MaxThemeLength} characters.");

            foreach (var entry in request.Entries)
            {
                if (string.IsNullOrWhiteSpace(entry.MemberId))
                    throw new ArgumentException("Attendance entry is missing a member.");
                if (!Enum.IsDefined(entry.Status))
                    throw new ArgumentException("Attendance status is invalid.");
                if ((entry.Notes?.Trim().Length ?? 0) > MaxNotesLength)
                    throw new ArgumentException($"Notes cannot exceed {MaxNotesLength} characters.");
            }
        }

        private static string? NormalizeText(string? value, int maxLength, string fieldName)
        {
            if (string.IsNullOrWhiteSpace(value))
                return null;
            var trimmed = value.Trim();
            if (trimmed.Length > maxLength)
                throw new ArgumentException($"{fieldName} cannot exceed {maxLength} characters.");
            return trimmed;
        }

        private async Task<string?> ResolveEmailAsync(string? userId)
        {
            if (string.IsNullOrWhiteSpace(userId))
                return null;
            return await _context.Users
                .AsNoTracking()
                .Where(u => u.Id == userId)
                .Select(u => u.Email)
                .FirstOrDefaultAsync();
        }
    }
}
