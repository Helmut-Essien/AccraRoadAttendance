using AccraRoadAttendance.Data;
using AccraRoadAttendance.Models;
using AccraRoadAttendance.Views.Pages.Dashboard;
using DocumentFormat.OpenXml.Spreadsheet;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using Member = AccraRoadAttendance.Models.Member;

namespace AccraRoadAttendance.Services
{
    public class SyncService
    {
        private readonly AttendanceDbContext _localContext;
        private readonly OnlineAttendanceDbContext _onlineContext;
        //private readonly GoogleDriveService _googleDriveService;
        private readonly INavigationService _navigationService;
        private readonly ILogger<SyncService> _logger;
        private DateTime _lastSyncTime;
        private int _conflictCount;
        private int _failedRowCount;
        private readonly HashSet<string> _conflictKeys = new();

        public SyncService(AttendanceDbContext localContext, OnlineAttendanceDbContext onlineContext, /*GoogleDriveService googleDriveService,*/ ILogger<SyncService> logger, INavigationService navigationService)
        {
            _localContext = localContext ?? throw new ArgumentNullException(nameof(localContext));
            _onlineContext = onlineContext ?? throw new ArgumentNullException(nameof(onlineContext));
            //_googleDriveService = googleDriveService ?? throw new ArgumentNullException(nameof(googleDriveService));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));

            _lastSyncTime = LoadLastSyncTime();
            //MessageBox.Show($"Initial lastSyncTime: {_lastSyncTime}", "Debug");
            _logger.LogInformation("Initial lastSyncTime: {LastSyncTime:u}", _lastSyncTime);
            _navigationService = navigationService;
        }

        public async Task SyncDataAsync(IProgress<string>? progress = null)
        {
            const int maxRetries = 3;
            const int delayMs = 2000; // 5 seconds
            int attempt = 0;
            TimeSpan delay = TimeSpan.FromSeconds(5);
            bool syncSucceeded = false;

            while (attempt < maxRetries)
            {
                try
                {
                    progress?.Report("Starting synchronization...");
                    _logger.LogInformation("Starting synchronization");

                    _conflictCount = 0;
                    _failedRowCount = 0;
                    _conflictKeys.Clear();

                    PushLocalChanges(progress);
                    PullOnlineChanges(progress);

                    // Only advance the watermark when every row succeeded; otherwise a failed
                    // pull would be permanently skipped on the next sync because its timestamp
                    // is older than the new watermark. Local unsynced/failed rows remain eligible
                    // for retry either way.
                    if (_failedRowCount == 0)
                        SaveLastSyncTime(DateTime.UtcNow);
                    //progress?.Report("Synchronization complete.");
                    _logger.LogInformation("SyncData completed successfully at {Now:u}", DateTime.UtcNow);
                    await Task.Delay(delayMs);
                    

                    syncSucceeded = true;
                    break; // <-- Add this line to exit the loop on s
                }
                catch (Exception ex)
                {
                    attempt++;
                    // Log the exception (e.g., using ILogger)
                    progress?.Report($"Synchronization failed.");
                    //progress?.Report($"Synchronization /*attempt {attempt}*/ failed.");
                    await Task.Delay(delayMs);
                    //progress?.Report($"Retrying in {delay.TotalSeconds}s ({attempt}/{maxRetries})...");

                    _logger.LogInformation(ex, "SyncData failed on attempt {Attempt}: {Message}", attempt, ex.Message);
                    //throw new InvalidOperationException("Synchronization failed.", ex);
                    //throw new InvalidOperationException("Synchronization failed.", ex); // Pass 'ex' as the inner exception
                    if (attempt < maxRetries)
                    {
                        for (int i = (int)delay.TotalSeconds; i > 0; i--)
                        {
                            progress?.Report($"Retrying in {i}s ({attempt}/{maxRetries})...");
                            
                            await Task.Delay(1000);
                        }
                    }
                    if (attempt == maxRetries)
                    {
                        try
                        {
                            //progress?.Report($"Synchronization attempt {attempt}failed.");
                            progress?.Report($"Synchronization failed.");
                            await Task.Delay(delayMs);

                            _logger.LogError(ex, "Sync ultimately failed after {MaxRetries} attempts.", maxRetries);
                            progress?.Report($"Synchronization failed after {maxRetries} attempts.");


                            throw new InvalidOperationException($"Synchronization failed after {maxRetries} attempts.");
                        }
                        catch (InvalidOperationException ioe)
                {
                    // Handle the exception (e.g., log it, show a message, etc.)
                    _logger.LogError(ioe, "Sync failed after max retries.");
                            //MessageBox.Show(ioe.Message, "Sync Error", MessageBoxButton.OK, MessageBoxImage.Error);
                            progress?.Report($"Synchronization failed after {maxRetries} attempts.");
                            await Task.Delay(delayMs);
                            return; // Exit the method if max retries reached
                }


            }
                    // Wait before retrying
                    await Task.Delay(delayMs);
                }
                
            }
            if (syncSucceeded)
            {
                progress?.Report(BuildSyncSummaryMessage());
            }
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
            _logger.LogWarning("Sync conflict on {Entity} {Key}: local unsynced edit and newer online row. Local row kept.", entity, key);
        }


    

         // Pushing Local Changes
        private void PushLocalChanges(IProgress<string>? progress = null)
        {
            // Order matters: Members first due to Attendance dependency
            //MessageBox.Show("Pushing Local Changes", "Syncing", MessageBoxButton.OK, MessageBoxImage.Information);
            progress?.Report("Uploading local members...");
            PushMembers();
            progress?.Report("Uploading local attendances...");
            PushAttendances();
            progress?.Report("Uploading local summaries...");
            PushSummaries();
            //MessageBox.Show("Local Changes Pushed", "Syncing", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        

        private void PushMembers()
        {
            var localMembers = _localContext.Members
                .AsNoTracking()
                .Where(m => !m.SyncStatus || m.LastModified > _lastSyncTime)
                .ToList();

            _logger.LogInformation("Pushing local members: count={Count}, since={LastSyncTime:u}",
                             localMembers.Count, _lastSyncTime);

            //if (localMembers.Any())
            //{
            //    _logger.LogInformation("First member LastModified: {FirstLastModified:u}",
            //                     localMembers.First().LastModified);
            //}

            foreach (var member in localMembers)
            {
                try
                {
                    _logger.LogInformation("Processing member {MemberId}", member.Id);

                    var onlineMember = _onlineContext.Members
                       .AsNoTracking()
                       .SingleOrDefault(m => m.Id == member.Id);
                    bool needsSync = onlineMember == null || onlineMember.LastModified < member.LastModified /*|| member.SyncStatus == false*/;

                    _logger.LogInformation("Found online? {Exists}, onlineLastModified={OnlineLastModified:u}, needsSync={NeedsSync}",
                                     onlineMember != null, onlineMember?.LastModified, needsSync);
                    if (!needsSync)
                    {
                        _logger.LogInformation("Skipping Member {MemberId} (no newer changes).", member.Id);
                        continue;
                    }

                    // Create a new Member object for the online context with all properties
                    var onlineMemberToSync = new Member
                    {
                        Id = member.Id,
                        FirstName = member.FirstName,
                        LastName = member.LastName,
                        OtherNames = member.OtherNames,
                        PhoneNumber = member.PhoneNumber,
                        Email = member.Email,
                        Sex = member.Sex,
                        PicturePath = member.PicturePath, // Initially set to local path
                        MembershipStartDate = member.MembershipStartDate,
                        IsActive = member.IsActive,
                        DateOfBirth = member.DateOfBirth,
                        Nationality = member.Nationality,
                        educationalLevel = member.educationalLevel,
                        Address = member.Address,
                        Location = member.Location,
                        HasFamilyMemberInChurch = member.HasFamilyMemberInChurch,
                        maritalStatus = member.maritalStatus,
                        occupationType = member.occupationType,
                        IsBaptized = member.IsBaptized,
                        PlaceOfBaptism = member.PlaceOfBaptism,
                        BaptismDate = member.BaptismDate,
                        Hometown = member.Hometown,
                        NextOfKinName = member.NextOfKinName,
                        NextOfKinContact = member.NextOfKinContact,
                        MotherName = member.MotherName,
                        MotherContact = member.MotherContact,
                        FatherName = member.FatherName,
                        FatherContact = member.FatherContact,
                        FamilyMemberName = member.FamilyMemberName,
                        FamilyMemberContact = member.FamilyMemberContact,
                        MemberRole = member.MemberRole,
                        Skills = member.Skills,
                        LastModified = member.LastModified,
                        SyncStatus = member.SyncStatus,
                        SpouseName = member.SpouseName,
                        SpouseContact = member.SpouseContact,
                        OccupationDescription = member.OccupationDescription,
                        PreviousCongregation = member.PreviousCongregation,
                        zone = member.zone
                    };


                    if (needsSync)
                    {
                        
                        // 3. Detach any tracked copy of this Member in the online context
                        var trackedInOnline = _onlineContext.ChangeTracker
                            .Entries<Member>()
                            .FirstOrDefault(e => e.Entity.Id == member.Id);
                        if (trackedInOnline != null)
                        {
                            trackedInOnline.State = EntityState.Detached;
                        }

                        //_logger.LogInformation("Local member {MemberId} PicturePath: {PicturePath}", member.Id, member.PicturePath);
                        //if (!string.IsNullOrEmpty(onlineMemberToSync.PicturePath)
                        //    && !onlineMemberToSync.PicturePath.StartsWith("https://drive.google.com"))
                        //{
                        //    _logger.LogInformation("Uploading image for member {MemberId}", member.Id);
                        //    onlineMemberToSync.PicturePath = _googleDriveService.UploadImage(member.PicturePath);
                        //    _logger.LogInformation("Image uploaded: {PicturePath}", onlineMemberToSync.PicturePath);
                        //}

                        if (onlineMember == null)
                        {
                            _logger.LogInformation("Adding new member {MemberId} to online DB", member.Id);
                            _onlineContext.Members.Add(onlineMemberToSync);
                        }
                       
                        else if (onlineMember.LastModified < member.LastModified)
                        {
                            _onlineContext.Members.Attach(onlineMember);
                            _onlineContext.Entry(onlineMember).CurrentValues.SetValues(onlineMemberToSync);
                            _onlineContext.Entry(onlineMember).State = EntityState.Modified;
                        }
                        else
                        {
                            continue; // No newer changes
                        }

                        _onlineContext.SaveChanges();

                        member.SyncStatus = true;
                        // Instead of attaching, do this:
                        _localContext.Members
                            .Where(m => m.Id == member.Id)
                            .ExecuteUpdate(setters => setters.SetProperty(m => m.SyncStatus, true));
                        _localContext.SaveChanges();

                        _logger.LogInformation("Local member {MemberId} Sync Status: {SyncStatus}", member.Id, member.SyncStatus);
                        _logger.LogInformation("Successfully synced member {MemberId}", member.Id);
                        
                        
                    }
                    else
                    {
                        _logger.LogInformation("Skipping sync for member {MemberId}", member.Id);
                    }
                }
                catch (Exception ex)
                {
                    _failedRowCount++;
                    _logger.LogWarning(ex, "Failed to sync member {MemberId}", member.Id);
                    _onlineContext.ChangeTracker.Clear();
                    continue;
                }
            }

            _onlineContext.ChangeTracker.Clear();
            _localContext.ChangeTracker.Clear();
            _logger.LogInformation("Local members pushed.");
        }


        private void PushAttendances()
        {
            var localAttendances = _localContext.Attendances
                .Where(a => !a.AttendanceSyncStatus || a.AttendanceLastModified > _lastSyncTime)
                .ToList();

            _logger.LogInformation("Pushing {Count} local Attendances (since {LastSyncTime:u})", localAttendances.Count, _lastSyncTime);

            foreach (var attendance in localAttendances)
            {
                try
                {
                    // Tracked query (single instance per row).
                    var onlineAttendance = _onlineContext.Attendances
                        .SingleOrDefault(a =>
                            a.Id == attendance.Id ||
                            (a.MemberId == attendance.MemberId &&
                             a.ServiceDate == attendance.ServiceDate &&
                             a.ServiceType == attendance.ServiceType));

                    if (onlineAttendance == null)
                    {
                        _logger.LogInformation("Adding new attendance {AttendanceId} to online DB", attendance.Id);
                        var newOnline = CloneAttendance(attendance);
                        newOnline.AttendanceSyncStatus = true;
                        _onlineContext.Attendances.Add(newOnline);
                    }
                    else if (onlineAttendance.AttendanceLastModified < attendance.AttendanceLastModified)
                    {
                        _logger.LogInformation("Updating existing online Attendance {AttendanceId}.", onlineAttendance.Id);
                        var values = CloneAttendance(attendance);
                        values.Id = onlineAttendance.Id;
                        values.AttendanceSyncStatus = true;
                        _onlineContext.Entry(onlineAttendance).CurrentValues.SetValues(values);
                    }
                    else if (!attendance.AttendanceSyncStatus && AttendanceContentMatches(attendance, onlineAttendance))
                    {
                        // The online copy already has the same values; only the local sync flag is stale.
                        // Adopt the online timestamp and mark the local row synced instead of reporting a
                        // conflict that would repeat on every sync.
                        _logger.LogInformation("Attendance {AttendanceId} already matches online; marking as synced locally.", attendance.Id);
                        attendance.AttendanceLastModified = onlineAttendance.AttendanceLastModified;
                        attendance.AttendanceSyncStatus = true;
                        _localContext.SaveChanges();
                        _onlineContext.ChangeTracker.Clear();
                        continue;
                    }
                    else
                    {
                        if (!attendance.AttendanceSyncStatus)
                        {
                            LogConflict("Attendance", $"{attendance.MemberId}|{attendance.ServiceDate:yyyy-MM-dd}|{attendance.ServiceType}");
                        }
                        else
                        {
                            _logger.LogInformation("Skipping attendance {AttendanceId} (no newer changes).", attendance.Id);
                        }

                        _onlineContext.ChangeTracker.Clear();
                        continue;
                    }

                    _onlineContext.SaveChanges();
                    _onlineContext.ChangeTracker.Clear();

                    attendance.AttendanceSyncStatus = true;
                    _localContext.SaveChanges();
                    _logger.LogInformation("Attendance {AttendanceId} successfully pushed online.", attendance.Id);
                }
                catch (Exception ex)
                {
                    _failedRowCount++;
                    _logger.LogWarning(ex, "Failed to sync attendance {AttendanceId}", attendance.Id);
                    _onlineContext.ChangeTracker.Clear();
                    continue;
                }
            }
        }

        private void PushSummaries()
        {
            var localSummaries = _localContext.ChurchAttendanceSummaries
                .Where(s => !s.SummarySyncStatus || s.SummaryLastModified > _lastSyncTime)
                .ToList();

            _logger.LogInformation("Pushing {Count} local Summaries (since {LastSyncTime:u})", localSummaries.Count, _lastSyncTime);

            foreach (var summary in localSummaries)
            {
                try
                {
                    var onlineSummary = _onlineContext.ChurchAttendanceSummaries
                        .SingleOrDefault(s =>
                            s.SummaryDate == summary.SummaryDate &&
                            s.ServiceType == summary.ServiceType);

                    if (onlineSummary == null)
                    {
                        _logger.LogInformation(
                            "Adding new Summary {Date}-{Type} to online DB.",
                            summary.SummaryDate, summary.ServiceType);
                        var newOnlineSummary = CloneSummary(summary);
                        newOnlineSummary.SummarySyncStatus = true;
                        _onlineContext.ChurchAttendanceSummaries.Add(newOnlineSummary);
                    }
                    else if (onlineSummary.SummaryLastModified < summary.SummaryLastModified)
                    {
                        _logger.LogInformation(
                            "Updating existing online Summary {Date}-{Type}.",
                            summary.SummaryDate, summary.ServiceType);
                        var summaryValues = CloneSummary(summary);
                        summaryValues.SummarySyncStatus = true;
                        _onlineContext.Entry(onlineSummary).CurrentValues.SetValues(summaryValues);
                    }
                    else if (!summary.SummarySyncStatus && SummaryContentMatches(summary, onlineSummary))
                    {
                        // The online copy already has the same values; only the local sync flag is stale.
                        // Adopt the online timestamp and mark the local row synced instead of reporting a
                        // conflict that would repeat on every sync.
                        _logger.LogInformation(
                            "Summary {Date}-{Type} already matches online; marking as synced locally.",
                            summary.SummaryDate, summary.ServiceType);
                        summary.SummaryLastModified = onlineSummary.SummaryLastModified;
                        summary.SummarySyncStatus = true;
                        _localContext.SaveChanges();
                        _onlineContext.ChangeTracker.Clear();
                        continue;
                    }
                    else
                    {
                        if (!summary.SummarySyncStatus)
                        {
                            LogConflict("Summary", $"{summary.SummaryDate:yyyy-MM-dd}|{summary.ServiceType}");
                        }

                        _onlineContext.ChangeTracker.Clear();
                        continue;
                    }

                    _onlineContext.SaveChanges();
                    _onlineContext.ChangeTracker.Clear();

                    summary.SummarySyncStatus = true;
                    _localContext.SaveChanges();
                }
                catch (Exception ex)
                {
                    _failedRowCount++;
                    _logger.LogWarning(ex, "Failed to sync summary {Date}-{Type}", summary.SummaryDate, summary.ServiceType);
                    _onlineContext.ChangeTracker.Clear();
                    continue;
                }
            }
        }

        //Pulling Online Changes
        private void PullOnlineChanges(IProgress<string>? progress = null)
        {
            // Order matters: Members first due to Attendance dependency
            //MessageBox.Show("Pulling Online Changes", "Syncing", MessageBoxButton.OK, MessageBoxImage.Information);
            progress?.Report("Downloading online members...");
            PullMembers();
            progress?.Report("Downloading online attendances...");
            PullAttendances();
            progress?.Report("Downloading online summaries...");
            PullSummaries();
            //MessageBox.Show("Online Changes Pulled", "Syncing", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void PullMembers()
        {
            //var onlineMembers = _onlineContext.Members
            //    .Where(m => m.LastModified > _lastSyncTime)
            //    .ToList();

            //var onlineMembers = _onlineContext.Members
            //   .Where(m => m.LastModified > _lastSyncTime)
            //   .AsNoTracking()
            //   .ToList();

            var onlineMembers = _onlineContext.Members
            .AsNoTracking()
            .ToList();
            // Debug: Show number of members to pull and _lastSyncTime
            //MessageBox.Show($"Members to pull: {onlineMembers.Count}, lastSyncTime: {_lastSyncTime}", "Debug");
            //if (onlineMembers.Any())
            //{
            //    // Debug: Show LastModified of the first member
            //    MessageBox.Show($"First online member LastModified: {onlineMembers.First().LastModified}", "Debug");
            //}

            foreach (var onlineMember in onlineMembers)
            {
                try
                {
                    //var localMember = _localContext.Members.Find(onlineMember.Id);
                    var localMember = _localContext.Members
                        .AsNoTracking()
                        .SingleOrDefault(m => m.Id == onlineMember.Id);

                    if (localMember == null || localMember.LastModified < onlineMember.LastModified)
                    {
                        var trackedInLocal = _localContext.ChangeTracker
                        .Entries<Member>()
                        .FirstOrDefault(e => e.Entity.Id == onlineMember.Id);
                        if (trackedInLocal != null)
                        {
                            trackedInLocal.State = EntityState.Detached;
                        }

                        

                        //_logger.LogInformation("Before download, PicturePath: {PicturePath}", onlineMember.PicturePath);
                        //// Handle image download if necessary
                        //if (!string.IsNullOrEmpty(onlineMember.PicturePath) && onlineMember.PicturePath.StartsWith("https://drive.google.com"))
                        //{
                        //    onlineMember.PicturePath = _googleDriveService.DownloadImage(onlineMember.PicturePath);
                        //    _logger.LogInformation("After download, PicturePath: {PicturePath}", onlineMember.PicturePath);
                        //}

                        // The pulled row now matches the online DB, so mark the local copy synced.
                        // Without this, online rows saved with SyncStatus=false are pushed/scanned
                        // again on every sync even though nothing changed locally.
                        onlineMember.SyncStatus = true;

                        if (localMember == null)
                        {
                            var existingMember = _localContext.Members.FirstOrDefault(m => m.PhoneNumber == onlineMember.PhoneNumber);
                            if (existingMember == null)
                            {
                                _localContext.Members.Add(onlineMember);
                                _logger.LogInformation("After download, PicturePath: {PicturePath}", onlineMember.PicturePath);
                            }
                            else
                            {
                                _logger.LogWarning("Skipped an online member because that phone number is already saved locally. Member id {MemberId}", onlineMember.Id);
                            }
                            //_localContext.Members.Add(onlineMember);
                            //_logger.LogInformation("After download, PicturePath: {PicturePath}", onlineMember.PicturePath);
                        }
                        else
                        {
                            //_localContext.Entry(localMember).CurrentValues.SetValues(onlineMember);
                            _localContext.Members.Attach(onlineMember);
                            _localContext.Entry(onlineMember).State = EntityState.Modified;
                            _logger.LogInformation("After download, PicturePath: {PicturePath}", onlineMember.PicturePath);
                        }

                        _logger.LogInformation("After download, PicturePath: {PicturePath}", onlineMember.PicturePath);
                        _localContext.SaveChanges();
                    }
                }
                catch (Exception ex)
                {
                    _failedRowCount++;
                    _logger.LogWarning(ex, "Failed to pull member {MemberId}", onlineMember.Id);
                    _localContext.ChangeTracker.Clear();
                    continue;
                }
            }

            _localContext.ChangeTracker.Clear();
            //MessageBox.Show("Online Members Pulled", "Syncing", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void PullAttendances()
        {
            var onlineAttendances = _onlineContext.Attendances
                .Where(a => a.AttendanceLastModified > _lastSyncTime)
                .AsNoTracking()
                .ToList();

            foreach (var onlineAttendance in onlineAttendances)
            {
                try
                {
                    var localAttendance = _localContext.Attendances
                        .AsNoTracking()
                        .SingleOrDefault(a =>
                            a.Id == onlineAttendance.Id ||
                            (a.MemberId == onlineAttendance.MemberId &&
                             a.ServiceDate == onlineAttendance.ServiceDate &&
                             a.ServiceType == onlineAttendance.ServiceType));

                    if (localAttendance == null)
                    {
                        // The row already exists online, so it is synced by definition.
                        onlineAttendance.AttendanceSyncStatus = true;
                        _localContext.Attendances.Add(onlineAttendance);
                        _localContext.SaveChanges();
                        _localContext.ChangeTracker.Clear();
                        continue;
                    }

                    if (localAttendance.AttendanceLastModified >= onlineAttendance.AttendanceLastModified)
                        continue;

                    if (!localAttendance.AttendanceSyncStatus)
                    {
                        // Local edit was never pushed. Keep it and surface the conflict instead of overwriting it.
                        LogConflict("Attendance", $"{onlineAttendance.MemberId}|{onlineAttendance.ServiceDate:yyyy-MM-dd}|{onlineAttendance.ServiceType}");
                        continue;
                    }

                    _logger.LogInformation("Updating existing local Attendance {AttendanceId}.", onlineAttendance.Id);
                    var trackedLocal = _localContext.Attendances.FirstOrDefault(a => a.Id == localAttendance.Id);
                    var values = CloneAttendance(onlineAttendance);
                    // The row comes from the online DB, so mark it synced locally. Without this,
                    // SQL Server datetime rounding makes the online timestamp look newer and the
                    // next sync would push/conflict on an already-synced row forever.
                    values.AttendanceSyncStatus = true;
                    // Matched rows can have different local/online Ids (matched by member+date+type).
                    // Keep the existing local primary key so the update targets the local row.
                    values.Id = localAttendance.Id;
                    if (trackedLocal == null)
                    {
                        _localContext.Attendances.Attach(values);
                        _localContext.Entry(values).State = EntityState.Modified;
                    }
                    else
                    {
                        _localContext.Entry(trackedLocal).CurrentValues.SetValues(values);
                    }

                    _localContext.SaveChanges();
                    _localContext.ChangeTracker.Clear();
                }
                catch (Exception ex)
                {
                    _failedRowCount++;
                    _logger.LogWarning(ex, "Failed to pull attendance {AttendanceId}", onlineAttendance.Id);
                    _localContext.ChangeTracker.Clear();
                    continue;
                }
            }
        }

        private void PullSummaries()
        {
            var onlineSummaries = _onlineContext.ChurchAttendanceSummaries
                .Where(s => s.SummaryLastModified > _lastSyncTime)
                .AsNoTracking()
                .ToList();

            foreach (var onlineSummary in onlineSummaries)
            {
                try
                {
                    var localSummary = _localContext.ChurchAttendanceSummaries
                        .AsNoTracking()
                        .SingleOrDefault(s =>
                            s.SummaryDate == onlineSummary.SummaryDate &&
                            s.ServiceType == onlineSummary.ServiceType);

                    if (localSummary == null)
                    {
                        // The row already exists online, so it is synced by definition.
                        onlineSummary.SummarySyncStatus = true;
                        _localContext.ChurchAttendanceSummaries.Add(onlineSummary);
                        _localContext.SaveChanges();
                        _localContext.ChangeTracker.Clear();
                        continue;
                    }

                    if (localSummary.SummaryLastModified >= onlineSummary.SummaryLastModified)
                        continue;

                    if (!localSummary.SummarySyncStatus)
                    {
                        LogConflict("Summary", $"{onlineSummary.SummaryDate:yyyy-MM-dd}|{onlineSummary.ServiceType}");
                        continue;
                    }

                    var trackedLocalSummary = _localContext.ChurchAttendanceSummaries.FirstOrDefault(s =>
                        s.SummaryDate == onlineSummary.SummaryDate &&
                        s.ServiceType == onlineSummary.ServiceType);
                    var summaryValues = CloneSummary(onlineSummary);
                    summaryValues.SummarySyncStatus = true;
                    if (trackedLocalSummary == null)
                    {
                        _localContext.ChurchAttendanceSummaries.Attach(summaryValues);
                        _localContext.Entry(summaryValues).State = EntityState.Modified;
                    }
                    else
                    {
                        _localContext.Entry(trackedLocalSummary).CurrentValues.SetValues(summaryValues);
                    }

                    _localContext.SaveChanges();
                    _localContext.ChangeTracker.Clear();
                }
                catch (Exception ex)
                {
                    _failedRowCount++;
                    _logger.LogWarning(ex, "Failed to pull summary {Date}-{Type}", onlineSummary.SummaryDate, onlineSummary.ServiceType);
                    _localContext.ChangeTracker.Clear();
                    continue;
                }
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
            // Save the last sync time to the local context
            //MessageBox.Show("Saving Last Sync Time", "Syncing", MessageBoxButton.OK, MessageBoxImage.Information);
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
            //MessageBox.Show("Last Sync Time Saved", "Syncing", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }
}