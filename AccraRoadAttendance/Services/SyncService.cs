using AccraRoadAttendance.Data;
using AccraRoadAttendance.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using System.Globalization;
using Member = AccraRoadAttendance.Models.Member;

namespace AccraRoadAttendance.Services
{
    public class SyncService
    {
        private const int MaxSyncAttempts = 3;
        private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(2);

        private readonly AttendanceDbContext _localContext;
        private readonly OnlineAttendanceDbContext _onlineContext;
        private readonly INavigationService _navigationService;
        private readonly ILogger<SyncService> _logger;
        private DateTime _lastSyncTime;
        private int _conflictCount;
        private int _failedRowCount;
        private readonly HashSet<string> _conflictKeys = new();

        public SyncService(
            AttendanceDbContext localContext,
            OnlineAttendanceDbContext onlineContext,
            ILogger<SyncService> logger,
            INavigationService navigationService)
        {
            _localContext = localContext ?? throw new ArgumentNullException(nameof(localContext));
            _onlineContext = onlineContext ?? throw new ArgumentNullException(nameof(onlineContext));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
            _navigationService = navigationService;

            _lastSyncTime = LoadLastSyncTime();
            _logger.LogInformation("Initial lastSyncTime: {LastSyncTime:u}", _lastSyncTime);
        }

        public async Task SyncDataAsync(IProgress<string>? progress = null, CancellationToken cancellationToken = default)
        {
            for (var attempt = 1; attempt <= MaxSyncAttempts; attempt++)
            {
                try
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    progress?.Report("Starting synchronization...");
                    _logger.LogInformation(
                        "Starting synchronization (attempt {Attempt}/{MaxAttempts})",
                        attempt, MaxSyncAttempts);

                    SyncOnce(progress, cancellationToken);

                    _logger.LogInformation("SyncData completed successfully at {Now:u}", DateTime.UtcNow);
                    progress?.Report(BuildSyncSummaryMessage());
                    return;
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    ClearChangeTrackers();
                    _logger.LogInformation("Synchronization skipped by user.");
                    return;
                }
                catch (Exception ex)
                {
                    ClearChangeTrackers();
                    _logger.LogWarning(
                        ex,
                        "SyncData failed on attempt {Attempt}/{MaxAttempts}: {Message}",
                        attempt, MaxSyncAttempts, ex.Message);

                    if (attempt == MaxSyncAttempts)
                    {
                        _logger.LogError(ex, "Sync ultimately failed after {MaxAttempts} attempts.", MaxSyncAttempts);
                        progress?.Report($"Synchronization failed after {MaxSyncAttempts} attempts.");
                        return;
                    }

                    progress?.Report(
                        $"Synchronization failed. Retrying in {RetryDelay.TotalSeconds:0}s ({attempt}/{MaxSyncAttempts})...");
                    await Task.Delay(RetryDelay, cancellationToken);
                }
            }
        }

        internal int ConflictCount => _conflictCount;

        internal int FailedRowCount => _failedRowCount;

        // One complete push + pull pass without the retry/backoff delays used by SyncDataAsync.
        internal void SyncOnce(IProgress<string>? progress = null, CancellationToken cancellationToken = default)
        {
            _conflictCount = 0;
            _failedRowCount = 0;
            _conflictKeys.Clear();
            ClearChangeTrackers();

            try
            {
                PushLocalChanges(progress, cancellationToken);
                PullOnlineChanges(progress, cancellationToken);

                cancellationToken.ThrowIfCancellationRequested();

                // Only advance the watermark when every row succeeded; otherwise a failed
                // pull would be permanently skipped on the next sync because its timestamp
                // is older than the new watermark. Local unsynced/failed rows remain eligible
                // for retry either way.
                if (_failedRowCount == 0)
                    SaveLastSyncTime(DateTime.UtcNow);
            }
            finally
            {
                ClearChangeTrackers();
            }
        }

        private void ClearChangeTrackers()
        {
            _onlineContext.ChangeTracker.Clear();
            _localContext.ChangeTracker.Clear();
        }

        private string BuildSyncSummaryMessage()
        {
            if (_conflictCount == 0 && _failedRowCount == 0)
                return "Synchronization complete.";

            var parts = new List<string>();
            if (_failedRowCount > 0)
                parts.Add($"{_failedRowCount} failed row(s)");
            if (_conflictCount > 0)
                parts.Add($"{_conflictCount} conflict(s) — local edits were kept");
            return $"Synchronization complete with {string.Join(" and ", parts)}.";
        }

        private void LogConflict(string entity, string key)
        {
            // The same conflict can be seen once in push and again in pull; count it once.
            if (!_conflictKeys.Add($"{entity}|{key}"))
                return;

            _conflictCount++;
            _logger.LogWarning(
                "Sync conflict on {Entity} {Key}: local unsynced edit and newer online row. Local row kept.",
                entity, key);
        }

        // Pushing Local Changes
        private void PushLocalChanges(IProgress<string>? progress = null, CancellationToken cancellationToken = default)
        {
            // Order matters: Members first due to Attendance dependency
            cancellationToken.ThrowIfCancellationRequested();
            progress?.Report("Uploading local members...");
            PushMembers(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            progress?.Report("Uploading local import issues...");
            PushImportStaging(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            progress?.Report("Uploading local visitors...");
            PushVisitors(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            progress?.Report("Uploading local attendances...");
            PushAttendances(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            progress?.Report("Uploading local summaries...");
            PushSummaries(cancellationToken);
        }

        private void PushMembers(CancellationToken cancellationToken = default)
        {
            var localMembers = _localContext.Members
                .Where(m => !m.SyncStatus || m.LastModified > _lastSyncTime)
                .ToList();

            _logger.LogInformation(
                "Pushing local members: candidates={Count}, since={LastSyncTime:u}",
                localMembers.Count, _lastSyncTime);

            if (localMembers.Count == 0)
            {
                _localContext.ChangeTracker.Clear();
                return;
            }

            var memberIds = localMembers.Select(m => m.Id).ToList();
            var onlineById = _onlineContext.Members
                .AsNoTracking()
                .Where(m => memberIds.Contains(m.Id))
                .ToList()
                .GroupBy(m => m.Id)
                .ToDictionary(group => group.Key, group => group.First());

            var pending = new List<PendingRow<Member>>();
            foreach (var member in localMembers)
            {
                cancellationToken.ThrowIfCancellationRequested();

                onlineById.TryGetValue(member.Id, out var onlineMember);
                if (onlineMember != null && onlineMember.LastModified >= member.LastModified)
                {
                    _logger.LogDebug("Skipping Member {MemberId} (no newer changes).", member.Id);
                    continue;
                }

                var snapshot = CloneMember(member);
                var existingOnline = onlineMember;
                pending.Add(new PendingRow<Member>
                {
                    Item = member,
                    Description = $"member {member.Id}",
                    Apply = () =>
                    {
                        if (existingOnline == null)
                        {
                            _onlineContext.Members.Add(snapshot);
                        }
                        else
                        {
                            _onlineContext.Members.Attach(existingOnline);
                            _onlineContext.Entry(existingOnline).CurrentValues.SetValues(snapshot);
                            _onlineContext.Entry(existingOnline).State = EntityState.Modified;
                        }
                    }
                });
            }

            var succeeded = SavePendingRows(_onlineContext, pending, cancellationToken);
            foreach (var member in succeeded)
                member.SyncStatus = true;

            SaveLocalChanges();
        }

        private void PushImportStaging(CancellationToken cancellationToken = default)
        {
            var localRows = _localContext.MemberImportStaging
                .Where(s => !s.SyncStatus || s.LastModified > _lastSyncTime)
                .ToList();

            _logger.LogInformation(
                "Pushing local import issues: candidates={Count}, since={LastSyncTime:u}",
                localRows.Count, _lastSyncTime);

            if (localRows.Count == 0)
            {
                _localContext.ChangeTracker.Clear();
                return;
            }

            var rowIds = localRows.Select(s => s.Id).ToList();
            var onlineById = _onlineContext.MemberImportStaging
                .AsNoTracking()
                .Where(s => rowIds.Contains(s.Id))
                .ToList()
                .GroupBy(s => s.Id)
                .ToDictionary(group => group.Key, group => group.First());

            var pending = new List<PendingRow<MemberImportStaging>>();
            foreach (var row in localRows)
            {
                cancellationToken.ThrowIfCancellationRequested();

                onlineById.TryGetValue(row.Id, out var onlineRow);
                if (onlineRow != null && onlineRow.LastModified >= row.LastModified)
                {
                    _logger.LogDebug("Skipping import issue {ImportIssueId} (no newer changes).", row.Id);
                    continue;
                }

                var snapshot = CloneImportStaging(row);
                var existingOnline = onlineRow;
                pending.Add(new PendingRow<MemberImportStaging>
                {
                    Item = row,
                    Description = $"import issue {row.Id}",
                    Apply = () =>
                    {
                        if (existingOnline == null)
                        {
                            _onlineContext.MemberImportStaging.Add(snapshot);
                        }
                        else
                        {
                            _onlineContext.MemberImportStaging.Attach(snapshot);
                            _onlineContext.Entry(snapshot).State = EntityState.Modified;
                        }
                    }
                });
            }

            var succeeded = SavePendingRows(_onlineContext, pending, cancellationToken);
            foreach (var row in succeeded)
                row.SyncStatus = true;

            SaveLocalChanges();
        }

        private void PushVisitors(CancellationToken cancellationToken = default)
        {
            var localVisitors = _localContext.Visitors
                .Where(v => !v.SyncStatus || v.LastModified > _lastSyncTime)
                .ToList();

            _logger.LogInformation(
                "Pushing local visitors: candidates={Count}, since={LastSyncTime:u}",
                localVisitors.Count, _lastSyncTime);

            if (localVisitors.Count == 0)
            {
                _localContext.ChangeTracker.Clear();
                return;
            }

            var visitorIds = localVisitors.Select(v => v.Id).ToList();
            var onlineById = _onlineContext.Visitors
                .AsNoTracking()
                .Where(v => visitorIds.Contains(v.Id))
                .ToList()
                .GroupBy(v => v.Id)
                .ToDictionary(group => group.Key, group => group.First());

            var pending = new List<PendingRow<Visitor>>();
            foreach (var visitor in localVisitors)
            {
                cancellationToken.ThrowIfCancellationRequested();

                onlineById.TryGetValue(visitor.Id, out var onlineVisitor);
                if (onlineVisitor != null && onlineVisitor.LastModified >= visitor.LastModified)
                {
                    _logger.LogDebug("Skipping visitor {VisitorId} (no newer changes).", visitor.Id);
                    continue;
                }

                var snapshot = CloneVisitor(visitor);
                snapshot.SyncStatus = true;
                var existingOnline = onlineVisitor;
                pending.Add(new PendingRow<Visitor>
                {
                    Item = visitor,
                    Description = $"visitor {visitor.Id}",
                    Apply = () =>
                    {
                        if (existingOnline == null)
                        {
                            _onlineContext.Visitors.Add(snapshot);
                        }
                        else
                        {
                            _onlineContext.Visitors.Attach(existingOnline);
                            _onlineContext.Entry(existingOnline).CurrentValues.SetValues(snapshot);
                            _onlineContext.Entry(existingOnline).State = EntityState.Modified;
                        }
                    }
                });
            }

            var succeeded = SavePendingRows(_onlineContext, pending, cancellationToken);
            foreach (var visitor in succeeded)
                visitor.SyncStatus = true;

            SaveLocalChanges();
        }

        private void PushAttendances(CancellationToken cancellationToken = default)
        {
            var localAttendances = _localContext.Attendances
                .Where(a => !a.AttendanceSyncStatus || a.AttendanceLastModified > _lastSyncTime)
                .ToList();

            _logger.LogInformation(
                "Pushing local attendances: candidates={Count}, since={LastSyncTime:u}",
                localAttendances.Count, _lastSyncTime);

            if (localAttendances.Count == 0)
            {
                _localContext.ChangeTracker.Clear();
                return;
            }

            var localIds = localAttendances.Select(a => a.Id).ToList();
            var localMemberIds = localAttendances
                .Where(a => a.MemberId != null)
                .Select(a => a.MemberId!)
                .Distinct()
                .ToList();
            var localDates = localAttendances
                .Select(a => a.ServiceDate)
                .Distinct()
                .ToList();

            var onlineCandidates = _onlineContext.Attendances
                .AsNoTracking()
                .Where(a => localIds.Contains(a.Id) ||
                            (localDates.Contains(a.ServiceDate) &&
                             a.MemberId != null &&
                             localMemberIds.Contains(a.MemberId)))
                .ToList();

            var onlineById = new Dictionary<string, Attendance>();
            var onlineByKey = new Dictionary<(string? MemberId, DateTime ServiceDate, ServiceType ServiceType), Attendance>();
            foreach (var online in onlineCandidates)
            {
                onlineById.TryAdd(online.Id, online);
                onlineByKey.TryAdd((online.MemberId, online.ServiceDate, online.ServiceType), online);
            }

            var pending = new List<PendingRow<Attendance>>();
            foreach (var attendance in localAttendances)
            {
                cancellationToken.ThrowIfCancellationRequested();

                Attendance? onlineAttendance = null;
                if (onlineById.TryGetValue(attendance.Id, out var byId))
                {
                    onlineAttendance = byId;
                }
                else if (onlineByKey.TryGetValue(
                             (attendance.MemberId, attendance.ServiceDate, attendance.ServiceType),
                             out var byKey))
                {
                    onlineAttendance = byKey;
                }

                if (onlineAttendance == null)
                {
                    var newOnline = CloneAttendance(attendance);
                    newOnline.AttendanceSyncStatus = true;
                    pending.Add(new PendingRow<Attendance>
                    {
                        Item = attendance,
                        Description = $"attendance {attendance.Id}",
                        Apply = () => _onlineContext.Attendances.Add(newOnline)
                    });
                }
                else if (onlineAttendance.AttendanceLastModified < attendance.AttendanceLastModified)
                {
                    var values = CloneAttendance(attendance);
                    values.Id = onlineAttendance.Id;
                    values.AttendanceSyncStatus = true;
                    var existingOnline = onlineAttendance;
                    pending.Add(new PendingRow<Attendance>
                    {
                        Item = attendance,
                        Description = $"attendance {attendance.Id}",
                        Apply = () =>
                        {
                            _onlineContext.Attendances.Attach(existingOnline);
                            _onlineContext.Entry(existingOnline).CurrentValues.SetValues(values);
                            _onlineContext.Entry(existingOnline).State = EntityState.Modified;
                        }
                    });
                }
                else if (!attendance.AttendanceSyncStatus && AttendanceContentMatches(attendance, onlineAttendance))
                {
                    // The online copy already has the same values; only the local sync flag is stale.
                    // Adopt the online timestamp and mark the local row synced instead of reporting a
                    // conflict that would repeat on every sync.
                    _logger.LogDebug(
                        "Attendance {AttendanceId} already matches online; marking as synced locally.",
                        attendance.Id);
                    attendance.AttendanceLastModified = onlineAttendance.AttendanceLastModified;
                    attendance.AttendanceSyncStatus = true;
                }
                else
                {
                    if (!attendance.AttendanceSyncStatus)
                    {
                        LogConflict(
                            "Attendance",
                            $"{attendance.MemberId}|{attendance.ServiceDate:yyyy-MM-dd}|{attendance.ServiceType}");
                    }
                    else
                    {
                        _logger.LogDebug("Skipping attendance {AttendanceId} (no newer changes).", attendance.Id);
                    }
                }
            }

            var succeeded = SavePendingRows(_onlineContext, pending, cancellationToken);
            foreach (var attendance in succeeded)
                attendance.AttendanceSyncStatus = true;

            SaveLocalChanges();
        }

        private void PushSummaries(CancellationToken cancellationToken = default)
        {
            var localSummaries = _localContext.ChurchAttendanceSummaries
                .Where(s => !s.SummarySyncStatus || s.SummaryLastModified > _lastSyncTime)
                .ToList();

            _logger.LogInformation(
                "Pushing local summaries: candidates={Count}, since={LastSyncTime:u}",
                localSummaries.Count, _lastSyncTime);

            if (localSummaries.Count == 0)
            {
                _localContext.ChangeTracker.Clear();
                return;
            }

            var localDates = localSummaries
                .Select(s => s.SummaryDate)
                .Distinct()
                .ToList();
            var onlineByKey = _onlineContext.ChurchAttendanceSummaries
                .AsNoTracking()
                .Where(s => localDates.Contains(s.SummaryDate))
                .ToList()
                .GroupBy(s => (s.SummaryDate, s.ServiceType))
                .ToDictionary(group => group.Key, group => group.First());

            var pending = new List<PendingRow<ChurchAttendanceSummary>>();
            foreach (var summary in localSummaries)
            {
                cancellationToken.ThrowIfCancellationRequested();

                onlineByKey.TryGetValue((summary.SummaryDate, summary.ServiceType), out var onlineSummary);

                if (onlineSummary == null)
                {
                    var newOnlineSummary = CloneSummary(summary);
                    newOnlineSummary.SummarySyncStatus = true;
                    pending.Add(new PendingRow<ChurchAttendanceSummary>
                    {
                        Item = summary,
                        Description = $"summary {summary.SummaryDate:yyyy-MM-dd}|{summary.ServiceType}",
                        Apply = () => _onlineContext.ChurchAttendanceSummaries.Add(newOnlineSummary)
                    });
                }
                else if (onlineSummary.SummaryLastModified < summary.SummaryLastModified)
                {
                    var summaryValues = CloneSummary(summary);
                    summaryValues.SummarySyncStatus = true;
                    var existingOnline = onlineSummary;
                    pending.Add(new PendingRow<ChurchAttendanceSummary>
                    {
                        Item = summary,
                        Description = $"summary {summary.SummaryDate:yyyy-MM-dd}|{summary.ServiceType}",
                        Apply = () =>
                        {
                            _onlineContext.ChurchAttendanceSummaries.Attach(existingOnline);
                            _onlineContext.Entry(existingOnline).CurrentValues.SetValues(summaryValues);
                            _onlineContext.Entry(existingOnline).State = EntityState.Modified;
                        }
                    });
                }
                else if (!summary.SummarySyncStatus && SummaryContentMatches(summary, onlineSummary))
                {
                    // The online copy already has the same values; only the local sync flag is stale.
                    // Adopt the online timestamp and mark the local row synced instead of reporting a
                    // conflict that would repeat on every sync.
                    _logger.LogDebug(
                        "Summary {Date}-{Type} already matches online; marking as synced locally.",
                        summary.SummaryDate, summary.ServiceType);
                    summary.SummaryLastModified = onlineSummary.SummaryLastModified;
                    summary.SummarySyncStatus = true;
                }
                else
                {
                    if (!summary.SummarySyncStatus)
                    {
                        LogConflict("Summary", $"{summary.SummaryDate:yyyy-MM-dd}|{summary.ServiceType}");
                    }
                    else
                    {
                        _logger.LogDebug(
                            "Skipping summary {Date}-{Type} (no newer changes).",
                            summary.SummaryDate, summary.ServiceType);
                    }
                }
            }

            var succeeded = SavePendingRows(_onlineContext, pending, cancellationToken);
            foreach (var summary in succeeded)
                summary.SummarySyncStatus = true;

            SaveLocalChanges();
        }

        // Pulling Online Changes
        private void PullOnlineChanges(IProgress<string>? progress = null, CancellationToken cancellationToken = default)
        {
            // Order matters: Members first due to Attendance dependency
            cancellationToken.ThrowIfCancellationRequested();
            progress?.Report("Downloading online members...");
            PullMembers(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            progress?.Report("Downloading online import issues...");
            PullImportStaging(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            progress?.Report("Downloading online visitors...");
            PullVisitors(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            progress?.Report("Downloading online attendances...");
            PullAttendances(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            progress?.Report("Downloading online summaries...");
            PullSummaries(cancellationToken);
        }

        private void PullMembers(CancellationToken cancellationToken = default)
        {
            var onlineMembers = _onlineContext.Members
                .Where(m => m.LastModified > _lastSyncTime)
                .AsNoTracking()
                .ToList();

            _logger.LogInformation(
                "Pulling online members changed since {LastSyncTime:u}: count={Count}",
                _lastSyncTime, onlineMembers.Count);

            if (onlineMembers.Count == 0)
            {
                _localContext.ChangeTracker.Clear();
                return;
            }

            var onlineIds = onlineMembers.Select(m => m.Id).ToList();
            var localById = _localContext.Members
                .AsNoTracking()
                .Where(m => onlineIds.Contains(m.Id))
                .ToList()
                .GroupBy(m => m.Id)
                .ToDictionary(group => group.Key, group => group.First());

            // New online members are rejected if their phone number is already stored locally.
            // Preload the matching phone numbers once instead of querying per member.
            var newOnlineMembers = onlineMembers.Where(m => !localById.ContainsKey(m.Id)).ToList();
            var phoneNumbers = newOnlineMembers
                .Where(m => m.PhoneNumber != null)
                .Select(m => m.PhoneNumber!)
                .Distinct()
                .ToList();
            var usedPhones = phoneNumbers.Count == 0
                ? new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                : _localContext.Members
                    .AsNoTracking()
                    .Where(m => m.PhoneNumber != null && phoneNumbers.Contains(m.PhoneNumber))
                    .Select(m => m.PhoneNumber!)
                    .ToList()
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var hasLocalNullPhone = newOnlineMembers.Any(m => m.PhoneNumber == null)
                && _localContext.Members.AsNoTracking().Any(m => m.PhoneNumber == null);

            var pending = new List<PendingRow<Member>>();
            foreach (var onlineMember in onlineMembers)
            {
                cancellationToken.ThrowIfCancellationRequested();

                localById.TryGetValue(onlineMember.Id, out var localMember);

                if (localMember != null)
                {
                    if (localMember.LastModified >= onlineMember.LastModified)
                        continue;

                    var incoming = onlineMember;
                    incoming.SyncStatus = true;
                    pending.Add(new PendingRow<Member>
                    {
                        Item = incoming,
                        Description = $"member {incoming.Id}",
                        Apply = () =>
                        {
                            _localContext.Members.Attach(incoming);
                            _localContext.Entry(incoming).State = EntityState.Modified;
                        }
                    });
                    continue;
                }

                var phoneConflict = onlineMember.PhoneNumber == null
                    ? hasLocalNullPhone
                    : usedPhones.Contains(onlineMember.PhoneNumber);
                if (phoneConflict)
                {
                    _logger.LogWarning(
                        "Skipped an online member because that phone number is already saved locally. Member id {MemberId}",
                        onlineMember.Id);
                    continue;
                }

                if (onlineMember.PhoneNumber == null)
                    hasLocalNullPhone = true;
                else
                    usedPhones.Add(onlineMember.PhoneNumber);

                onlineMember.SyncStatus = true;
                var newLocalMember = onlineMember;
                pending.Add(new PendingRow<Member>
                {
                    Item = newLocalMember,
                    Description = $"member {newLocalMember.Id}",
                    Apply = () => _localContext.Members.Add(newLocalMember)
                });
            }

            SavePendingRows(_localContext, pending, cancellationToken);
        }

        private void PullImportStaging(CancellationToken cancellationToken = default)
        {
            var onlineRows = _onlineContext.MemberImportStaging
                .Where(s => s.LastModified > _lastSyncTime)
                .AsNoTracking()
                .ToList();

            _logger.LogInformation(
                "Pulling online import issues changed since {LastSyncTime:u}: count={Count}",
                _lastSyncTime, onlineRows.Count);

            if (onlineRows.Count == 0)
            {
                _localContext.ChangeTracker.Clear();
                return;
            }

            var onlineIds = onlineRows.Select(s => s.Id).ToList();
            var localById = _localContext.MemberImportStaging
                .AsNoTracking()
                .Where(s => onlineIds.Contains(s.Id))
                .ToList()
                .GroupBy(s => s.Id)
                .ToDictionary(group => group.Key, group => group.First());

            var pending = new List<PendingRow<MemberImportStaging>>();
            foreach (var onlineRow in onlineRows)
            {
                cancellationToken.ThrowIfCancellationRequested();

                localById.TryGetValue(onlineRow.Id, out var localRow);
                if (localRow != null && localRow.LastModified >= onlineRow.LastModified)
                    continue;

                onlineRow.SyncStatus = true;
                var incoming = onlineRow;
                if (localRow == null)
                {
                    pending.Add(new PendingRow<MemberImportStaging>
                    {
                        Item = incoming,
                        Description = $"import issue {incoming.Id}",
                        Apply = () => _localContext.MemberImportStaging.Add(incoming)
                    });
                }
                else
                {
                    pending.Add(new PendingRow<MemberImportStaging>
                    {
                        Item = incoming,
                        Description = $"import issue {incoming.Id}",
                        Apply = () =>
                        {
                            _localContext.MemberImportStaging.Attach(incoming);
                            _localContext.Entry(incoming).State = EntityState.Modified;
                        }
                    });
                }
            }

            SavePendingRows(_localContext, pending, cancellationToken);
        }

        private void PullVisitors(CancellationToken cancellationToken = default)
        {
            var onlineVisitors = _onlineContext.Visitors
                .Where(v => v.LastModified > _lastSyncTime)
                .AsNoTracking()
                .ToList();

            _logger.LogInformation(
                "Pulling online visitors changed since {LastSyncTime:u}: count={Count}",
                _lastSyncTime, onlineVisitors.Count);

            if (onlineVisitors.Count == 0)
            {
                _localContext.ChangeTracker.Clear();
                return;
            }

            var onlineIds = onlineVisitors.Select(v => v.Id).ToList();
            var localById = _localContext.Visitors
                .AsNoTracking()
                .Where(v => onlineIds.Contains(v.Id))
                .ToList()
                .GroupBy(v => v.Id)
                .ToDictionary(group => group.Key, group => group.First());

            var pending = new List<PendingRow<Visitor>>();
            foreach (var onlineVisitor in onlineVisitors)
            {
                cancellationToken.ThrowIfCancellationRequested();

                localById.TryGetValue(onlineVisitor.Id, out var localVisitor);

                if (localVisitor == null)
                {
                    var incoming = CloneVisitor(onlineVisitor);
                    incoming.SyncStatus = true;
                    pending.Add(new PendingRow<Visitor>
                    {
                        Item = incoming,
                        Description = $"visitor {incoming.Id}",
                        Apply = () => _localContext.Visitors.Add(incoming)
                    });
                    continue;
                }

                if (localVisitor.LastModified >= onlineVisitor.LastModified)
                    continue;

                if (!localVisitor.SyncStatus)
                {
                    LogConflict("Visitor", onlineVisitor.Id);
                    continue;
                }

                var updated = CloneVisitor(onlineVisitor);
                updated.SyncStatus = true;
                pending.Add(new PendingRow<Visitor>
                {
                    Item = updated,
                    Description = $"visitor {updated.Id}",
                    Apply = () =>
                    {
                        _localContext.Visitors.Attach(updated);
                        _localContext.Entry(updated).State = EntityState.Modified;
                    }
                });
            }

            SavePendingRows(_localContext, pending, cancellationToken);
        }

        private void PullAttendances(CancellationToken cancellationToken = default)
        {
            var onlineAttendances = _onlineContext.Attendances
                .Where(a => a.AttendanceLastModified > _lastSyncTime)
                .AsNoTracking()
                .ToList();

            _logger.LogInformation(
                "Pulling online attendances changed since {LastSyncTime:u}: count={Count}",
                _lastSyncTime, onlineAttendances.Count);

            if (onlineAttendances.Count == 0)
            {
                _localContext.ChangeTracker.Clear();
                return;
            }

            var onlineIds = onlineAttendances.Select(a => a.Id).ToList();
            var onlineMemberIds = onlineAttendances
                .Where(a => a.MemberId != null)
                .Select(a => a.MemberId!)
                .Distinct()
                .ToList();
            var onlineDates = onlineAttendances
                .Select(a => a.ServiceDate)
                .Distinct()
                .ToList();
            var hasOnlineNullMember = onlineAttendances.Any(a => a.MemberId == null);

            var localCandidates = _localContext.Attendances
                .AsNoTracking()
                .Where(a => onlineIds.Contains(a.Id) ||
                            (onlineDates.Contains(a.ServiceDate) &&
                             ((a.MemberId != null && onlineMemberIds.Contains(a.MemberId)) ||
                              (a.MemberId == null && hasOnlineNullMember))))
                .ToList();

            var localById = new Dictionary<string, Attendance>();
            var localByKey = new Dictionary<(string? MemberId, DateTime ServiceDate, ServiceType ServiceType), Attendance>();
            foreach (var local in localCandidates)
            {
                localById.TryAdd(local.Id, local);
                localByKey.TryAdd((local.MemberId, local.ServiceDate, local.ServiceType), local);
            }

            var pending = new List<PendingRow<Attendance>>();
            foreach (var onlineAttendance in onlineAttendances)
            {
                cancellationToken.ThrowIfCancellationRequested();

                Attendance? localAttendance = null;
                if (localById.TryGetValue(onlineAttendance.Id, out var byId))
                {
                    localAttendance = byId;
                }
                else if (localByKey.TryGetValue(
                             (onlineAttendance.MemberId, onlineAttendance.ServiceDate, onlineAttendance.ServiceType),
                             out var byKey))
                {
                    localAttendance = byKey;
                }

                if (localAttendance == null)
                {
                    // The row already exists online, so it is synced by definition.
                    var newLocal = CloneAttendance(onlineAttendance);
                    newLocal.AttendanceSyncStatus = true;
                    newLocal.Member = null!;
                    pending.Add(new PendingRow<Attendance>
                    {
                        Item = newLocal,
                        Description = $"attendance {onlineAttendance.Id}",
                        Apply = () => _localContext.Attendances.Add(newLocal)
                    });
                    continue;
                }

                if (localAttendance.AttendanceLastModified >= onlineAttendance.AttendanceLastModified)
                    continue;

                if (!localAttendance.AttendanceSyncStatus)
                {
                    // Local edit was never pushed. Keep it and surface the conflict instead of overwriting it.
                    LogConflict(
                        "Attendance",
                        $"{onlineAttendance.MemberId}|{onlineAttendance.ServiceDate:yyyy-MM-dd}|{onlineAttendance.ServiceType}");
                    continue;
                }

                // Matched rows can have different local/online Ids (matched by member+date+type).
                // Keep the existing local primary key so the update targets the local row.
                var updated = CloneAttendance(onlineAttendance);
                updated.Id = localAttendance.Id;
                updated.AttendanceSyncStatus = true;
                updated.Member = null!;
                pending.Add(new PendingRow<Attendance>
                {
                    Item = updated,
                    Description = $"attendance {onlineAttendance.Id}",
                    Apply = () =>
                    {
                        _localContext.Attendances.Attach(updated);
                        _localContext.Entry(updated).State = EntityState.Modified;
                    }
                });
            }

            SavePendingRows(_localContext, pending, cancellationToken);
        }

        private void PullSummaries(CancellationToken cancellationToken = default)
        {
            var onlineSummaries = _onlineContext.ChurchAttendanceSummaries
                .Where(s => s.SummaryLastModified > _lastSyncTime)
                .AsNoTracking()
                .ToList();

            _logger.LogInformation(
                "Pulling online summaries changed since {LastSyncTime:u}: count={Count}",
                _lastSyncTime, onlineSummaries.Count);

            if (onlineSummaries.Count == 0)
            {
                _localContext.ChangeTracker.Clear();
                return;
            }

            var onlineDates = onlineSummaries
                .Select(s => s.SummaryDate)
                .Distinct()
                .ToList();
            var localByKey = _localContext.ChurchAttendanceSummaries
                .AsNoTracking()
                .Where(s => onlineDates.Contains(s.SummaryDate))
                .ToList()
                .GroupBy(s => (s.SummaryDate, s.ServiceType))
                .ToDictionary(group => group.Key, group => group.First());

            var pending = new List<PendingRow<ChurchAttendanceSummary>>();
            foreach (var onlineSummary in onlineSummaries)
            {
                cancellationToken.ThrowIfCancellationRequested();

                localByKey.TryGetValue((onlineSummary.SummaryDate, onlineSummary.ServiceType), out var localSummary);

                if (localSummary == null)
                {
                    // The row already exists online, so it is synced by definition.
                    var newLocal = CloneSummary(onlineSummary);
                    newLocal.SummarySyncStatus = true;
                    pending.Add(new PendingRow<ChurchAttendanceSummary>
                    {
                        Item = newLocal,
                        Description = $"summary {onlineSummary.SummaryDate:yyyy-MM-dd}|{onlineSummary.ServiceType}",
                        Apply = () => _localContext.ChurchAttendanceSummaries.Add(newLocal)
                    });
                    continue;
                }

                if (localSummary.SummaryLastModified >= onlineSummary.SummaryLastModified)
                    continue;

                if (!localSummary.SummarySyncStatus)
                {
                    LogConflict(
                        "Summary",
                        $"{onlineSummary.SummaryDate:yyyy-MM-dd}|{onlineSummary.ServiceType}");
                    continue;
                }

                var updated = CloneSummary(onlineSummary);
                updated.SummarySyncStatus = true;
                pending.Add(new PendingRow<ChurchAttendanceSummary>
                {
                    Item = updated,
                    Description = $"summary {onlineSummary.SummaryDate:yyyy-MM-dd}|{onlineSummary.ServiceType}",
                    Apply = () =>
                    {
                        _localContext.ChurchAttendanceSummaries.Attach(updated);
                        _localContext.Entry(updated).State = EntityState.Modified;
                    }
                });
            }

            SavePendingRows(_localContext, pending, cancellationToken);
        }

        /// <summary>
        /// Applies and saves a batch of rows in one round trip. If the batch fails, every row is
        /// retried individually so one bad row does not block the rest of the sync.
        /// </summary>
        private List<T> SavePendingRows<T>(
            DbContext context,
            List<PendingRow<T>> pending,
            CancellationToken cancellationToken)
        {
            var succeeded = new List<T>(pending.Count);
            if (pending.Count == 0)
                return succeeded;

            try
            {
                try
                {
                    foreach (var row in pending)
                        row.Apply();

                    context.SaveChanges();
                    foreach (var row in pending)
                        succeeded.Add(row.Item);
                    return succeeded;
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(
                        ex,
                        "Batch save of {Count} row(s) failed; retrying rows individually.",
                        pending.Count);
                    context.ChangeTracker.Clear();
                }

                foreach (var row in pending)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    try
                    {
                        row.Apply();
                        context.SaveChanges();
                        succeeded.Add(row.Item);
                    }
                    catch (Exception ex)
                    {
                        _failedRowCount++;
                        _logger.LogWarning(ex, "Failed to sync {Description}", row.Description);
                    }
                    finally
                    {
                        context.ChangeTracker.Clear();
                    }
                }

                return succeeded;
            }
            finally
            {
                context.ChangeTracker.Clear();
            }
        }

        private void SaveLocalChanges()
        {
            if (!_localContext.ChangeTracker.HasChanges())
            {
                _localContext.ChangeTracker.Clear();
                return;
            }

            var affected = _localContext.ChangeTracker.Entries()
                .Count(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted);
            try
            {
                _localContext.SaveChanges();
            }
            catch (Exception ex)
            {
                _failedRowCount += Math.Max(1, affected);
                _logger.LogWarning(ex, "Failed to save {Count} local sync flag update(s).", affected);
            }
            finally
            {
                _localContext.ChangeTracker.Clear();
            }
        }

        // Compares only synced data; timestamps and sync flags are handled by the caller.
        private static bool AttendanceContentMatches(Attendance local, Attendance online) =>
            local.MemberId == online.MemberId &&
            local.ServiceDate == online.ServiceDate &&
            local.ServiceType == online.ServiceType &&
            local.Status == online.Status &&
            local.Notes == online.Notes &&
            local.RecordedAt == online.RecordedAt &&
            local.RecordedByUserId == online.RecordedByUserId &&
            local.LastModifiedByUserId == online.LastModifiedByUserId;

        // Compares only synced data; timestamps and sync flags are handled by the caller.
        private static bool SummaryContentMatches(ChurchAttendanceSummary local, ChurchAttendanceSummary online) =>
            local.TotalPresent == online.TotalPresent &&
            local.TotalMalePresent == online.TotalMalePresent &&
            local.TotalFemalePresent == online.TotalFemalePresent &&
            local.TotalMembers == online.TotalMembers &&
            local.Visitors == online.Visitors &&
            local.Children == online.Children &&
            local.OfferingAmount == online.OfferingAmount &&
            local.ServiceTheme == online.ServiceTheme &&
            local.RecordedByUserId == online.RecordedByUserId &&
            local.LastModifiedByUserId == online.LastModifiedByUserId;

        private static Member CloneMember(Member source) => new()
        {
            Id = source.Id,
            FirstName = source.FirstName,
            LastName = source.LastName,
            OtherNames = source.OtherNames,
            PhoneNumber = source.PhoneNumber,
            Email = source.Email,
            Sex = source.Sex,
            PicturePath = source.PicturePath, // Initially set to local path
            MembershipStartDate = source.MembershipStartDate,
            IsActive = source.IsActive,
            DateOfBirth = source.DateOfBirth,
            Nationality = source.Nationality,
            educationalLevel = source.educationalLevel,
            Address = source.Address,
            Location = source.Location,
            HasFamilyMemberInChurch = source.HasFamilyMemberInChurch,
            maritalStatus = source.maritalStatus,
            occupationType = source.occupationType,
            IsBaptized = source.IsBaptized,
            PlaceOfBaptism = source.PlaceOfBaptism,
            BaptismDate = source.BaptismDate,
            Hometown = source.Hometown,
            NextOfKinName = source.NextOfKinName,
            NextOfKinContact = source.NextOfKinContact,
            MotherName = source.MotherName,
            MotherContact = source.MotherContact,
            FatherName = source.FatherName,
            FatherContact = source.FatherContact,
            FamilyMemberName = source.FamilyMemberName,
            FamilyMemberContact = source.FamilyMemberContact,
            MemberRole = source.MemberRole,
            Skills = source.Skills,
            LastModified = source.LastModified,
            SyncStatus = source.SyncStatus,
            SpouseName = source.SpouseName,
            SpouseContact = source.SpouseContact,
            OccupationDescription = source.OccupationDescription,
            PreviousCongregation = source.PreviousCongregation,
            zone = source.zone
        };

        private static MemberImportStaging CloneImportStaging(MemberImportStaging source) => new()
        {
            Id = source.Id,
            ImportBatchId = source.ImportBatchId,
            SourceFileName = source.SourceFileName,
            SourceRowNumber = source.SourceRowNumber,
            Status = source.Status,
            ValidationErrors = source.ValidationErrors,
            FirstName = source.FirstName,
            LastName = source.LastName,
            OtherNames = source.OtherNames,
            Gender = source.Gender,
            PhoneNumber = source.PhoneNumber,
            Email = source.Email,
            DateOfBirth = source.DateOfBirth,
            MembershipStartDate = source.MembershipStartDate,
            IsActive = source.IsActive,
            Nationality = source.Nationality,
            Address = source.Address,
            Location = source.Location,
            Hometown = source.Hometown,
            Zone = source.Zone,
            MaritalStatus = source.MaritalStatus,
            SpouseName = source.SpouseName,
            SpouseContact = source.SpouseContact,
            Occupation = source.Occupation,
            OccupationDescription = source.OccupationDescription,
            EducationLevel = source.EducationLevel,
            IsBaptized = source.IsBaptized,
            BaptismDate = source.BaptismDate,
            PlaceOfBaptism = source.PlaceOfBaptism,
            NextOfKinName = source.NextOfKinName,
            NextOfKinContact = source.NextOfKinContact,
            MotherName = source.MotherName,
            MotherContact = source.MotherContact,
            FatherName = source.FatherName,
            FatherContact = source.FatherContact,
            HasFamilyMemberInChurch = source.HasFamilyMemberInChurch,
            FamilyMemberName = source.FamilyMemberName,
            FamilyMemberContact = source.FamilyMemberContact,
            MemberRole = source.MemberRole,
            Skills = source.Skills,
            PreviousCongregation = source.PreviousCongregation,
            CreatedUtc = source.CreatedUtc,
            LastModified = source.LastModified,
            SyncStatus = source.SyncStatus
        };

        private static Visitor CloneVisitor(Visitor source) => new()
        {
            Id = source.Id,
            ServiceDate = source.ServiceDate,
            ServiceType = source.ServiceType,
            FullName = source.FullName,
            ResidentialAddress = source.ResidentialAddress,
            IsChurchMember = source.IsChurchMember,
            CongregationName = source.CongregationName,
            AttendsOtherChurch = source.AttendsOtherChurch,
            OtherChurchName = source.OtherChurchName,
            Purpose = source.Purpose,
            Contact = source.Contact,
            RecordedAt = source.RecordedAt,
            LastModified = source.LastModified,
            SyncStatus = source.SyncStatus,
            IsDeleted = source.IsDeleted,
            RecordedByUserId = source.RecordedByUserId,
            LastModifiedByUserId = source.LastModifiedByUserId
        };

        private static Attendance CloneAttendance(Attendance source) => new()
        {
            Id = source.Id,
            MemberId = source.MemberId,
            Member = null!,
            ServiceDate = source.ServiceDate,
            ServiceType = source.ServiceType,
            RecordedAt = source.RecordedAt,
            Status = source.Status,
            Notes = source.Notes,
            AttendanceLastModified = source.AttendanceLastModified,
            AttendanceSyncStatus = source.AttendanceSyncStatus,
            RecordedByUserId = source.RecordedByUserId,
            LastModifiedByUserId = source.LastModifiedByUserId
        };

        private static ChurchAttendanceSummary CloneSummary(ChurchAttendanceSummary source) => new()
        {
            SummaryDate = source.SummaryDate,
            ServiceType = source.ServiceType,
            TotalPresent = source.TotalPresent,
            TotalMalePresent = source.TotalMalePresent,
            TotalFemalePresent = source.TotalFemalePresent,
            TotalMembers = source.TotalMembers,
            Visitors = source.Visitors,
            Children = source.Children,
            OfferingAmount = source.OfferingAmount,
            ServiceTheme = source.ServiceTheme,
            SummaryLastModified = source.SummaryLastModified,
            SummarySyncStatus = source.SummarySyncStatus,
            RecordedByUserId = source.RecordedByUserId,
            LastModifiedByUserId = source.LastModifiedByUserId
        };

        // Helper Methods
        private DateTime LoadLastSyncTime()
        {
            // All LastModified/SyncMetadata timestamps are stored in UTC ("o" round-trip format).
            var syncMetadata = _localContext.SyncMetadata.AsNoTracking().FirstOrDefault(sm => sm.Key == "LastSyncTime");
            if (syncMetadata != null &&
                DateTime.TryParse(syncMetadata.Value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime lastSyncTime))
            {
                return lastSyncTime.Kind switch
                {
                    DateTimeKind.Utc => lastSyncTime,
                    DateTimeKind.Local => lastSyncTime.ToUniversalTime(),
                    _ => DateTime.SpecifyKind(lastSyncTime, DateTimeKind.Utc)
                };
            }

            return new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        }

        private void SaveLastSyncTime(DateTime time)
        {
            var syncMetadata = _localContext.SyncMetadata.FirstOrDefault(sm => sm.Key == "LastSyncTime");
            if (syncMetadata == null)
            {
                syncMetadata = new SyncMetadata { Key = "LastSyncTime", Value = time.ToString("o") };
                _localContext.SyncMetadata.Add(syncMetadata);
            }
            else
            {
                syncMetadata.Value = time.ToString("o");
            }
            _localContext.SaveChanges();
            _lastSyncTime = time;
        }

        private sealed class PendingRow<T>
        {
            public required T Item { get; init; }
            public required Action Apply { get; init; }
            public required string Description { get; init; }
        }
    }
}
