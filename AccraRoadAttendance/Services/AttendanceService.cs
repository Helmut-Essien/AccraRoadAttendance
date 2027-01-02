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
        public bool HasSummaryValues { get; init; }
        public DateTime? LastSavedUtc { get; init; }
        public string? RecordedByEmail { get; init; }
        public string? LastModifiedByEmail { get; init; }
        public bool HasDraft { get; init; }
        public DateTime? DraftLastModifiedUtc { get; init; }
        public string? DraftLastModifiedByEmail { get; init; }
        public List<Visitor> Visitors { get; init; } = [];
        public bool HasVisitorRecords { get; init; }
    }

    public sealed record AttendanceEntry(string MemberId, AttendanceStatus Status, string? Notes);

    public sealed class VisitorSaveRequest
    {
        public string? Id { get; init; }
        public DateTime ServiceDate { get; init; }
        public ServiceType ServiceType { get; init; }
        public string FullName { get; init; } = string.Empty;
        public string? ResidentialAddress { get; init; }
        public bool IsChurchMember { get; init; }
        public string? CongregationName { get; init; }
        public bool? AttendsOtherChurch { get; init; }
        public string? OtherChurchName { get; init; }
        public VisitorPurpose Purpose { get; init; }
        public string? Contact { get; init; }
    }

    public sealed class AttendanceDraftSaveRequest
    {
        public DateTime ServiceDate { get; init; }
        public ServiceType ServiceType { get; init; }
        public List<AttendanceEntry> Entries { get; init; } = [];
        public string? ServiceTheme { get; init; }
        public int? Visitors { get; init; }
        public int? Children { get; init; }
        public decimal? OfferingAmount { get; init; }
    }

    public sealed class AttendanceDraftSaveResult
    {
        public DateTime SavedAtUtc { get; init; }
        public string? LastModifiedByEmail { get; init; }
    }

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
        public const int MaxVisitorNameLength = 200;
        public const int MaxVisitorAddressLength = 500;
        public const int MaxVisitorChurchLength = 200;
        public const int MaxVisitorContactLength = 100;

        private readonly AttendanceDbContext _context;
        private readonly CurrentUserService _currentUserService;
        // Serialises every use of the scoped DbContext. Draft auto-save runs on a
        // thread-pool thread, so reads must take the same gate or they race that write.
        private readonly SemaphoreSlim _writeGate = new(1, 1);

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
            await _writeGate.WaitAsync().ConfigureAwait(false);
            try
            {
                return await LoadRollCoreAsync(serviceDate, serviceType).ConfigureAwait(false);
            }
            finally
            {
                _writeGate.Release();
            }
        }

        private async Task<AttendanceRoll> LoadRollCoreAsync(DateTime serviceDate, ServiceType? serviceType)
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
            AttendanceDraft? draft = null;
            var visitorRows = new List<Visitor>();

            if (serviceType.HasValue)
            {
                existingRecords = await _context.Attendances
                    .AsNoTracking()
                    .Where(a => a.ServiceDate == serviceDate && a.ServiceType == serviceType.Value)
                    .ToListAsync();

                summary = await _context.ChurchAttendanceSummaries
                    .AsNoTracking()
                    .FirstOrDefaultAsync(s => s.SummaryDate == serviceDate && s.ServiceType == serviceType.Value);

                // A local draft, if present, overrides the official roll for this service so
                // unfinished marks are restored automatically when the page is reopened.
                draft = await _context.AttendanceDrafts
                    .AsNoTracking()
                    .Include(d => d.Members)
                    .FirstOrDefaultAsync(d => d.ServiceDate == serviceDate && d.ServiceType == serviceType.Value);

                // Include tombstones here so a service whose visitor details were all removed is
                // still treated as "details managed" instead of falling back to a legacy count.
                visitorRows = await _context.Visitors
                    .AsNoTracking()
                    .Where(v => v.ServiceDate == serviceDate && v.ServiceType == serviceType.Value)
                    .OrderBy(v => v.FullName)
                    .ThenBy(v => v.RecordedAt)
                    .ToListAsync();
            }

            var visitors = visitorRows.Where(v => !v.IsDeleted).ToList();
            var hasVisitorRecords = visitorRows.Count > 0;

            var existingByMember = existingRecords
                .Where(a => a.MemberId != null)
                .GroupBy(a => a.MemberId!)
                .ToDictionary(g => g.Key, g => g.First());

            var draftByMember = draft?.Members
                .GroupBy(m => m.MemberId)
                .ToDictionary(g => g.Key, g => g.Last());

            var records = members.Select(member =>
            {
                existingByMember.TryGetValue(member.Id, out var existing);
                AttendanceDraftMember? draftEntry = null;
                draftByMember?.TryGetValue(member.Id, out draftEntry);
                return new Models.Attendance
                {
                    MemberId = member.Id,
                    Member = member,
                    ServiceDate = serviceDate,
                    ServiceType = serviceType ?? ServiceType.SundayService,
                    Status = draftEntry?.Status ?? existing?.Status ?? AttendanceStatus.Absent,
                    RecordedAt = existing?.RecordedAt ?? DateTime.UtcNow,
                    Notes = draftEntry != null
                        ? draftEntry.Notes ?? string.Empty
                        : existing?.Notes ?? string.Empty
                };
            }).ToList();

            var recordedByEmail = await ResolveEmailAsync(summary?.RecordedByUserId);
            var lastModifiedByEmail = await ResolveEmailAsync(summary?.LastModifiedByUserId);
            var draftLastModifiedByEmail = await ResolveEmailAsync(draft?.LastModifiedByUserId);

            var savedVisitors = hasVisitorRecords
                ? visitors.Count
                : draft?.Visitors ?? summary?.Visitors ?? 0;
            var children = draft?.Children ?? summary?.Children ?? 0;
            var offering = draft?.OfferingAmount ?? summary?.OfferingAmount ?? 0;
            var theme = draft != null
                ? draft.ServiceTheme ?? string.Empty
                : summary?.ServiceTheme ?? string.Empty;

            return new AttendanceRoll
            {
                ServiceDate = serviceDate,
                ServiceType = serviceType,
                Records = records,
                SavedVisitors = savedVisitors,
                SavedChildren = children,
                SavedOffering = offering,
                SavedTheme = theme,
                HasExistingRecords = existingRecords.Count > 0 || summary != null,
                HasSummaryValues = summary != null
                    || draft?.Visitors != null
                    || draft?.Children != null
                    || draft?.OfferingAmount != null
                    || hasVisitorRecords,
                LastSavedUtc = summary == null
                    ? null
                    : DateTime.SpecifyKind(summary.SummaryLastModified, DateTimeKind.Utc),
                RecordedByEmail = recordedByEmail,
                LastModifiedByEmail = lastModifiedByEmail,
                HasDraft = draft != null,
                DraftLastModifiedUtc = draft == null
                    ? null
                    : DateTime.SpecifyKind(draft.LastModifiedUtc, DateTimeKind.Utc),
                DraftLastModifiedByEmail = draftLastModifiedByEmail,
                Visitors = visitors,
                HasVisitorRecords = hasVisitorRecords
            };
        }

        public async Task<bool> HasExistingRecordsAsync(DateTime serviceDate, ServiceType serviceType)
        {
            await _writeGate.WaitAsync().ConfigureAwait(false);
            try
            {
                var date = serviceDate.Date;
                // A summary without member rows is possible for legacy/empty-roll data, so check both.
                return await _context.Attendances.AnyAsync(a => a.ServiceDate == date && a.ServiceType == serviceType)
                    || await _context.ChurchAttendanceSummaries.AnyAsync(s => s.SummaryDate == date && s.ServiceType == serviceType);
            }
            finally
            {
                _writeGate.Release();
            }
        }

        public async Task<List<Visitor>> GetVisitorsAsync(DateTime serviceDate, ServiceType serviceType)
        {
            await _writeGate.WaitAsync().ConfigureAwait(false);
            try
            {
                var date = serviceDate.Date;
                return await _context.Visitors
                    .AsNoTracking()
                    .Where(v => v.ServiceDate == date && v.ServiceType == serviceType && !v.IsDeleted)
                    .OrderBy(v => v.FullName)
                    .ThenBy(v => v.RecordedAt)
                    .ToListAsync();
            }
            finally
            {
                _writeGate.Release();
            }
        }

        /// <summary>
        /// Creates or updates one visitor record for a service. Saving immediately marks it
        /// unsynced for the next sync and keeps an existing service summary's visitor count in step.
        /// </summary>
        public async Task<Visitor> SaveVisitorAsync(VisitorSaveRequest request)
        {
            var serviceDate = request.ServiceDate.Date;
            if (request.ServiceDate == default)
                throw new ArgumentException("Please select a service date.");
            if (serviceDate > DateTime.Today)
                throw new ArgumentException("Visitors cannot be saved for a future date.");
            if (!Enum.IsDefined(request.ServiceType))
                throw new ArgumentException("Please select a valid service type.");
            if (!Enum.IsDefined(request.Purpose))
                throw new ArgumentException("Please select why the visitor is here.");

            var fullName = NormalizeRequiredText(request.FullName, MaxVisitorNameLength, "Visitor name");
            var address = NormalizeText(request.ResidentialAddress, MaxVisitorAddressLength, "Residential address");
            var contact = NormalizeText(request.Contact, MaxVisitorContactLength, "Contact");

            string? congregationName = null;
            bool? attendsOtherChurch = null;
            string? otherChurchName = null;

            if (request.IsChurchMember)
            {
                congregationName = NormalizeRequiredText(
                    request.CongregationName, MaxVisitorChurchLength, "Congregation name");
            }
            else
            {
                if (!request.AttendsOtherChurch.HasValue)
                    throw new ArgumentException("Please indicate whether the visitor attends another church.");

                attendsOtherChurch = request.AttendsOtherChurch.Value;
                if (attendsOtherChurch.Value)
                {
                    otherChurchName = NormalizeRequiredText(
                        request.OtherChurchName, MaxVisitorChurchLength, "Name of church");
                }
            }

            await _writeGate.WaitAsync().ConfigureAwait(false);
            try
            {
                var now = DateTime.UtcNow;
                var userId = _currentUserService.GetUserId();
                Visitor visitor;
                var isNew = string.IsNullOrWhiteSpace(request.Id);

                if (isNew)
                {
                    visitor = new Visitor
                    {
                        ServiceDate = serviceDate,
                        ServiceType = request.ServiceType,
                        RecordedAt = now,
                        RecordedByUserId = userId
                    };
                    _context.Visitors.Add(visitor);
                }
                else
                {
                    var visitorId = request.Id!;
                    visitor = await _context.Visitors
                        .FirstOrDefaultAsync(v => v.Id == visitorId && !v.IsDeleted)
                        .ConfigureAwait(false)
                        ?? throw new InvalidOperationException(
                            "The visitor record could not be found. It may already have been removed.");

                    if (visitor.ServiceDate.Date != serviceDate || visitor.ServiceType != request.ServiceType)
                        throw new ArgumentException("The visitor record does not belong to this service.");
                }

                visitor.FullName = fullName;
                visitor.ResidentialAddress = address;
                visitor.IsChurchMember = request.IsChurchMember;
                visitor.CongregationName = congregationName;
                visitor.AttendsOtherChurch = attendsOtherChurch;
                visitor.OtherChurchName = otherChurchName;
                visitor.Purpose = request.Purpose;
                visitor.Contact = contact;
                visitor.LastModified = now;
                visitor.SyncStatus = false;
                visitor.LastModifiedByUserId = userId;

                if (isNew)
                {
                    var activeCount = await _context.Visitors
                        .CountAsync(v => v.ServiceDate == serviceDate &&
                                         v.ServiceType == request.ServiceType &&
                                         !v.IsDeleted)
                        .ConfigureAwait(false);
                    await UpdateSummaryVisitorCountAsync(
                        serviceDate, request.ServiceType, activeCount + 1, now, userId).ConfigureAwait(false);
                }

                await _context.SaveChangesAsync().ConfigureAwait(false);
                _context.ChangeTracker.Clear();
                return visitor;
            }
            catch
            {
                _context.ChangeTracker.Clear();
                throw;
            }
            finally
            {
                _writeGate.Release();
            }
        }

        /// <summary>
        /// Removes a visitor from the active list by writing a syncable tombstone.
        /// </summary>
        public async Task DeleteVisitorAsync(string visitorId)
        {
            if (string.IsNullOrWhiteSpace(visitorId))
                throw new ArgumentException("Visitor id is required.", nameof(visitorId));

            await _writeGate.WaitAsync().ConfigureAwait(false);
            try
            {
                var visitor = await _context.Visitors
                    .FirstOrDefaultAsync(v => v.Id == visitorId && !v.IsDeleted)
                    .ConfigureAwait(false);
                if (visitor == null)
                    return;

                var now = DateTime.UtcNow;
                var userId = _currentUserService.GetUserId();
                var activeBefore = await _context.Visitors
                    .CountAsync(v => v.ServiceDate == visitor.ServiceDate &&
                                     v.ServiceType == visitor.ServiceType &&
                                     !v.IsDeleted)
                    .ConfigureAwait(false);

                visitor.IsDeleted = true;
                visitor.LastModified = now;
                visitor.SyncStatus = false;
                visitor.LastModifiedByUserId = userId;

                await UpdateSummaryVisitorCountAsync(
                    visitor.ServiceDate,
                    visitor.ServiceType,
                    Math.Max(0, activeBefore - 1),
                    now,
                    userId).ConfigureAwait(false);

                await _context.SaveChangesAsync().ConfigureAwait(false);
                _context.ChangeTracker.Clear();
            }
            catch
            {
                _context.ChangeTracker.Clear();
                throw;
            }
            finally
            {
                _writeGate.Release();
            }
        }

        private async Task UpdateSummaryVisitorCountAsync(
            DateTime serviceDate,
            ServiceType serviceType,
            int visitorCount,
            DateTime now,
            string? userId)
        {
            var summary = await _context.ChurchAttendanceSummaries
                .FirstOrDefaultAsync(s => s.SummaryDate == serviceDate && s.ServiceType == serviceType)
                .ConfigureAwait(false);
            if (summary == null || summary.Visitors == visitorCount)
                return;

            summary.Visitors = visitorCount;
            summary.SummaryLastModified = now;
            summary.SummarySyncStatus = false;
            summary.LastModifiedByUserId = userId;
        }

        /// <summary>
        /// Persists the current roll as a local draft without touching official attendance
        /// or summary rows and without requiring visitors/children/offering.
        /// </summary>
        public async Task<AttendanceDraftSaveResult> SaveDraftAsync(AttendanceDraftSaveRequest request)
        {
            ValidateDraft(request);

            await _writeGate.WaitAsync().ConfigureAwait(false);
            try
            {
                var serviceDate = request.ServiceDate.Date;
                var serviceType = request.ServiceType;
                var now = DateTime.UtcNow;
                var userId = _currentUserService.GetUserId();
                var serviceTheme = NormalizeText(request.ServiceTheme, MaxThemeLength, "Service theme");

                var entriesByMember = request.Entries
                    .Where(e => !string.IsNullOrWhiteSpace(e.MemberId))
                    .GroupBy(e => e.MemberId)
                    .ToDictionary(g => g.Key, g => g.Last());

                await using var transaction = await _context.Database.BeginTransactionAsync().ConfigureAwait(false);
                try
                {
                    var draft = await _context.AttendanceDrafts
                        .Include(d => d.Members)
                        .FirstOrDefaultAsync(d => d.ServiceDate == serviceDate && d.ServiceType == serviceType)
                        .ConfigureAwait(false);

                    if (draft == null)
                    {
                        draft = new AttendanceDraft
                        {
                            ServiceDate = serviceDate,
                            ServiceType = serviceType,
                            CreatedAtUtc = now,
                            CreatedByUserId = userId
                        };
                        _context.AttendanceDrafts.Add(draft);
                    }

                    draft.ServiceTheme = serviceTheme;
                    draft.Visitors = request.Visitors;
                    draft.Children = request.Children;
                    draft.OfferingAmount = request.OfferingAmount;
                    draft.LastModifiedUtc = now;
                    draft.LastModifiedByUserId = userId;

                    var existingMembers = draft.Members
                        .GroupBy(m => m.MemberId)
                        .ToDictionary(g => g.Key, g => g.Last());

                    foreach (var stale in draft.Members.Where(m => !entriesByMember.ContainsKey(m.MemberId)).ToList())
                    {
                        draft.Members.Remove(stale);
                        _context.AttendanceDraftMembers.Remove(stale);
                    }

                    foreach (var entry in entriesByMember.Values)
                    {
                        var notes = NormalizeText(entry.Notes, MaxNotesLength, "Notes");
                        if (existingMembers.TryGetValue(entry.MemberId, out var existing))
                        {
                            existing.Status = entry.Status;
                            existing.Notes = notes;
                        }
                        else
                        {
                            draft.Members.Add(new AttendanceDraftMember
                            {
                                DraftId = draft.Id,
                                MemberId = entry.MemberId,
                                Status = entry.Status,
                                Notes = notes
                            });
                        }
                    }

                    await _context.SaveChangesAsync().ConfigureAwait(false);
                    await transaction.CommitAsync().ConfigureAwait(false);
                    _context.ChangeTracker.Clear();

                    return new AttendanceDraftSaveResult
                    {
                        SavedAtUtc = now,
                        LastModifiedByEmail = await ResolveEmailAsync(userId).ConfigureAwait(false)
                    };
                }
                catch
                {
                    await transaction.RollbackAsync().ConfigureAwait(false);
                    _context.ChangeTracker.Clear();
                    throw;
                }
            }
            finally
            {
                _writeGate.Release();
            }
        }

        public async Task<AttendanceSaveResult> SaveAsync(AttendanceSaveRequest request)
        {
            Validate(request);

            await _writeGate.WaitAsync();
            try
            {
                return await SaveAsyncCore(request);
            }
            finally
            {
                _writeGate.Release();
            }
        }

        private async Task<AttendanceSaveResult> SaveAsyncCore(AttendanceSaveRequest request)
        {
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

                // When visitor details have been captured for this service, they are the source
                // of truth for the summary count (including 0 after all details are removed).
                var visitorRows = await _context.Visitors
                    .Where(v => v.ServiceDate == serviceDate && v.ServiceType == serviceType)
                    .Select(v => v.IsDeleted)
                    .ToListAsync();
                var summaryVisitors = visitorRows.Count > 0
                    ? visitorRows.Count(deleted => !deleted)
                    : request.Visitors;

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
                summary.Visitors = summaryVisitors;
                summary.Children = request.Children;
                summary.OfferingAmount = request.OfferingAmount;
                summary.ServiceTheme = serviceTheme;
                summary.SummaryLastModified = now;
                summary.SummarySyncStatus = false;
                summary.LastModifiedByUserId = userId;

                // Finalising consumes the local draft atomically with the official write.
                var draft = await _context.AttendanceDrafts
                    .Include(d => d.Members)
                    .FirstOrDefaultAsync(d => d.ServiceDate == serviceDate && d.ServiceType == serviceType);
                if (draft != null)
                    _context.AttendanceDrafts.Remove(draft);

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

        private static void ValidateDraft(AttendanceDraftSaveRequest request)
        {
            if (request.ServiceDate == default)
                throw new ArgumentException("Please select a service date.");
            if (request.ServiceDate.Date > DateTime.Today)
                throw new ArgumentException("Attendance cannot be saved for a future date.");
            if (!Enum.IsDefined(request.ServiceType))
                throw new ArgumentException("Please select a valid service type.");
            if (request.Visitors is < 0)
                throw new ArgumentException("Visitors cannot be negative.");
            if (request.Children is < 0)
                throw new ArgumentException("Children cannot be negative.");
            if (request.OfferingAmount is < 0)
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

        private static string NormalizeRequiredText(string? value, int maxLength, string fieldName)
        {
            var normalized = NormalizeText(value, maxLength, fieldName);
            if (normalized == null)
                throw new ArgumentException($"{fieldName} is required.");
            return normalized;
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
