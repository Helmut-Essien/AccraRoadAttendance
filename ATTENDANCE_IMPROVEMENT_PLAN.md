# Attendance Improvement Plan

Status: Phases 0–4 implemented; Phase 5 deferred (optional, separate releases)
Scope: Attendance capture, data integrity, sync, reports, and supporting schema changes
Applies to: `AccraRoadAttendance` (WPF, .NET 10, EF Core 10, SQL Server LocalDB local + SQL Server online sync)

## Implementation status

- [x] Phase 0 — A1–A6 (timestamps/`RecordedAt`, no historical deletion, double-save guard, navigation/exit guard, sync update fixes, active `TotalMembers`).
- [x] Phase 1 — B1 audit fields on `Attendance` and `ChurchAttendanceSummary` (both contexts/migrations), B2 `AttendanceService`, B3 xUnit test project (`AccraRoadAttendance.Tests`, 13 tests) + CI test job.
- [x] Phase 2 — C1 pre-save roll review + 0-present warning/`Save anyway`, C2 bulk actions + `P`/`A`/`E`/`Ctrl+S` shortcuts, C3 alphabetical roll + zone filter + richer search, C4 weekday service-type suggestion + mismatch confirmation, C5 save status caption and post-save reload.
- [x] Phase 3 — D1 Service Type Report columns, D2 absentee report rules (calculator + service-type filter), D3 notes only, D4 offering period-total edge case.
- [x] Phase 4 — E1 UTC-safe sync timestamps, E2 conflict rule (local unsynced edits kept, counted once), E3 sync completion summary with conflicts/failed rows.
- [ ] Phase 5 — deferred (`ServiceSession`, visitor records, soft delete); not started by design.

Outstanding release steps (not done locally): apply `AddAttendanceAuditFields` to the online database before deploying the new client, back up the online DB first, and verify the release workflow's online migration succeeds. `ApplicationRevision` was bumped to `57`.

---

## 1. Guiding decisions

1. **Keep `Absent` as the default status for every active member on the roll.** Do not switch to "default Present" and do not add an `Unmarked` status. Safety against accidental incomplete saves comes from review/warnings and bulk actions, not from changing the default.
2. **The roll is active members only**, one row per active member per `(ServiceDate, ServiceType)`.
3. **Every schema change is made in both contexts** (`AttendanceDbContext` and `OnlineAttendanceDbContext`) with matching migrations, because sync copies entities field-by-field.
4. **Work in small, releasable phases.** Phases 0–2 are the core delivery. Phases 3–5 are separate releases.
5. **No behaviour changes to unrelated screens** (Members, Users, Login) beyond the navigation-guard hook needed for unsaved attendance.
6. Build gate for every phase: `dotnet build AccraRoadAttendance.sln -c Release --nologo` must succeed with 0 warnings and 0 errors. Update `README.md` whenever behaviour or schema changes.

---

## 2. Current state (reference)

| Area | Today | Source |
|---|---|---|
| Roll loading | All active members; missing records default to `Absent`; existing records loaded `AsNoTracking` | `Views/Pages/Attendance/MarkAttendance.xaml.cs` (`LoadAttendanceAsync`) |
| Editing | Per-row `ComboBox` (Present/Absent/Excused), free-text notes, search, paging | `MarkAttendance.xaml`, `MarkAttendance.xaml.cs` |
| Save | `VisitorsInputWindow` collects visitors/children/offering/theme; transaction updates/inserts `Attendances` and upserts `ChurchAttendanceSummaries` | `SaveAttendance_Click` |
| History handling | Existing rows whose `MemberId` is not in the current active roll are **deleted** | `MarkAttendance.xaml.cs:749-758` |
| Sync timestamps | Existing rows do not bump `AttendanceLastModified` or reset `AttendanceSyncStatus`; `RecordedAt` is overwritten | `MarkAttendance.xaml.cs:727-747` |
| Sync push | Update branch of `PushAttendances` attaches two instances of the same record | `Services/SyncService.cs:346-368` |
| Audit | Nobody is recorded as having taken attendance | `Models/Attendance.cs`, `ChurchAttendanceSummary.cs` |
| Unsaved changes | Prompt only when changing date/service type; not on navigation, logout, exit, or window close | `MarkAttendance.xaml.cs`, `MainWindow.xaml.cs` |
| Reports | Service Type Report counts children in `TotalPresent`; Absentee Report includes inactive/new members, all service types, and treats Excused as absent | `Views/Pages/Reports/ReportsPage.xaml.cs`, `ReportGenerator.cs` |
| Totals | `TotalMembers` counts all members including inactive | `MarkAttendance.xaml.cs:778-789` |
| Tests | None | — |

---

## 3. Phase overview

| Phase | Theme | Schema change | Size | Depends on |
|---|---|---|---|---|
| 0 | Correctness & data-safety fixes | No | S–M | — |
| 1 | Audit fields + save service extraction + tests | Yes (both contexts) | M | Phase 0 |
| 2 | Taking-attendance UX (default Absent kept) | No | M | Phase 0 |
| 3 | Report consistency & semantics | No | M | Phase 1 (empty DB optional) |
| 4 | Sync hardening & conflict handling | Optional log table | M–L | Phase 1 |
| 5 | Structural extras: `ServiceSession`, visitor records, soft delete | Yes (both contexts) | L | Phases 1–4 |

Recommended release slicing:
- **Release A**: Phase 0 + Phase 2 (fast, visible, no migrations).
- **Release B**: Phase 1 + Phase 3 (one migration set, report semantics aligned).
- **Release C**: Phase 4 (sync rebuild, requires both DBs migrated).
- **Release D**: Phase 5 items individually.

---

## Phase 0 — Correctness and data-safety fixes (no schema change)

### A1. Fix attendance sync timestamps and preserve `RecordedAt`
**Problem:** Edits to attendance records that were already synced never reach the online DB. `SaveAttendance_Click` updates only `Status`, `Notes`, `RecordedAt`. New records inherit `AttendanceLastModified` from page-load time. The original marking time is overwritten on every save.

**Change** (`MarkAttendance.xaml.cs`, `SaveAttendance_Click`):
- On **insert**: set `AttendanceLastModified = DateTime.UtcNow`, `AttendanceSyncStatus = false`, `RecordedAt = DateTime.UtcNow`.
- On **update**: compare against the existing row. Only if `Status` or `Notes` actually changed:
  - assign `Status`, `Notes`
  - set `AttendanceLastModified = DateTime.UtcNow`
  - set `AttendanceSyncStatus = false`
  - leave `RecordedAt` untouched (first recorded time)
- Unchanged existing rows must not be touched (no timestamp bump, no re-sync churn).
- Do not copy `AttendanceLastModified` from page-load time anywhere.
- **Summary**: on insert set `SummaryLastModified = DateTime.UtcNow`, `SummarySyncStatus = false`; on update set both as well (`SummaryLastModified = DateTime.UtcNow`, `SummarySyncStatus = false`).
- After a successful commit: `_context.ChangeTracker.Clear()` to avoid stale tracked copies on repeat saves in the same page scope, then update `_savedVisitors/_savedChildren/_savedOffering`, `_loadedDate`, `_loadedServiceType`, `_hasUnsavedChanges = false`, totals.

**Acceptance criteria**
- Edit a synced record, save, verify `AttendanceLastModified` changed and `AttendanceSyncStatus = false` in the local DB.
- Re-save with no changes: no `AttendanceLastModified` changes on untouched rows.
- `RecordedAt` is identical before and after an update.
- New rows saved at 10:05 carry a 10:05 timestamp, not the time the page was opened (regression check: open page, wait, save).

### A2. Stop deleting historical rows when re-saving
**Problem:** `recordsToRemove` deletes existing attendance for members not on the current active roll. Deactivating a member and re-saving an old service erases their history.

**Change:** remove the deletion block entirely. Existing rows for inactive members stay untouched. Deleted members are already handled by the `Member` → `Attendance` cascade. Loading still filters to `IsActive` members only.

**Acceptance criteria**
- Deactivate a member who has attendance on a date; re-open that date/type and save; the inactive member's row still exists in the DB and still appears in Individual Attendance and Demographic reports.
- Re-saving does not remove any row for a member who was not on the page.

### A3. Guard against double-save and concurrent re-entry
**Change:**
- Add `_isSaving`; ignore re-entrant `SaveAttendance_Click` calls.
- Disable the Save button (and the visitors dialog launch) while the transaction is running; re-enable in `finally`.
- Disable the Save button while `_isLoadingAttendance` or while no date/service type is selected.
- While saving, ignore date/service-type reload triggers (`_isLoadingAttendance` already gates; reuse the same flag).

**Acceptance criteria**
- Rapid double-click on Save opens at most one visitors dialog and performs at most one transaction.
- Save button is disabled during the transaction and re-enabled after success or failure.

### A4. Unsaved-changes guard on navigation, logout, exit, and window close
**Problem:** `_hasUnsavedChanges` is only checked when the date or service type changes. Navigating to Dashboard/Reports/Members (which disposes the page scope), signing out, or closing the app loses the roll silently.

**Change:**
- Add `INavigationGuard` (new file `Services/INavigationGuard.cs` or inside `INavigationService.cs`):
  ```csharp
  public interface INavigationGuard
  {
      bool ConfirmLeave(); // true = allow leaving
  }
  ```
- `NavigationService.NavigateTo<T>(...)` checks `_mainContent?.Content is INavigationGuard guard && !guard.ConfirmLeave()` and returns without disposing the current scope.
- `MarkAttendance` implements `INavigationGuard.ConfirmLeave()`: if `!_hasUnsavedChanges` return true; otherwise show the existing Yes/No unsaved-changes prompt ("You have unsaved attendance changes. Leave without saving?").
- `MainWindow`:
  - Logout handler checks current content via `MainContent.Content is INavigationGuard g && !g.ConfirmLeave()` before proceeding.
  - `ExitApp` checks the same guard before calling `Application.Current.Shutdown()`.
  - Handle `Window.Closing` (covers Alt+F4 and OS close): call the guard, cancel if it returns false. Use a small `_isShuttingDown` flag so exit does not prompt twice.
- Sync button (`TestGoogleDrive` / Sync data) does not navigate away, so it does not need the guard.

**Acceptance criteria**
- With unsaved edits: navigating away, logging out, clicking Exit, or pressing Alt+F4 prompts; choosing No keeps the page and edits; choosing Yes proceeds.
- After a successful save there is no prompt.
- With no edits there is no prompt anywhere.

### A5. Fix sync update branches in `SyncService`
**Problem:** `PushAttendances` update branch attaches both `attendance` and `onlineAttendance` with the same key to `_onlineContext` (throws duplicate-key tracking, swallowed by the per-row catch, so updates are never pushed and local rows are not marked synced). `PushAttendances` add branch attaches the local `attendance.Member` instance to the online context. Review `PushSummaries` for the same pattern.

**Change (`Services/SyncService.cs`):**
- Query the online row tracked (or attach a detached copy only), apply values with `Entry(target).CurrentValues.SetValues(source)` once, set `State = Modified`, save. Never attach two instances with the same key.
- For inserts, do not attach the local `Member` navigation; either set only `MemberId` or re-fetch/attach the online member as `Unchanged`.
- Apply the same audit/field-copy discipline to all fields added in Phase 1.
- Keep per-row try/catch, but log at Warning/Error with the exception (currently `LogInformation`).

**Acceptance criteria**
- Two-database manual test: add, then edit, then re-edit an attendance row and a summary from the local app; after manual sync the online DB has the latest values and `AttendanceSyncStatus` / `SummarySyncStatus` are true locally.
- No swallowed duplicate-tracking exceptions in logs.

### A6. Small `TotalMembers` correction
**Change:** `TotalMembers` on the summary = count of active members at save time (the roll size), not `_context.Members.Count()` of all members. Update the dashboard? No — dashboard member totals are a separate concern; leave for Phase 3 notes.

**Acceptance criteria:** summary `TotalMembers` equals active member count at save time.

---

## Phase 1 — Auditability, save-service extraction, tests

### B1. Audit fields on attendance and summary (schema change)
**Add to `Models/Attendance.cs`:**
- `public string? RecordedByUserId { get; set; }` — who first recorded this row (`MaxLength(450)`)
- `public string? LastModifiedByUserId { get; set; }` — who last changed it (`MaxLength(450)`)

**Add to `Models/ChurchAttendanceSummary.cs`:**
- `public string? RecordedByUserId { get; set; }` — who first saved the service summary
- `public string? LastModifiedByUserId { get; set; }` — who last saved it

**Configuration (`AttendanceDbContext` and `OnlineAttendanceDbContext`):**
- `HasMaxLength(450)` on all four properties.
- Plain columns, **no FK constraint** to `AspNetUsers` (avoids sync ordering and user-deletion issues; IDs remain resolvable while the user exists).
- No new indexes needed.

**Behaviour:**
- Inject `CurrentUserService` into the attendance page/service.
- Insert: `RecordedByUserId = LastModifiedByUserId = currentUserId`.
- Update (only when row actually changed): `LastModifiedByUserId = currentUserId`; never overwrite `RecordedByUserId`.
- Summary insert: both fields set; update: only `LastModifiedByUserId`.
- Sync copies all four fields unchanged.
- Display on `MarkAttendance`: a small caption near the Save button, e.g. `Last saved 14 Dec 2026, 10:32 by admin@example.com` (resolve email via `_context.Users` by ID; show the raw state "Saved (user unknown)" if user was deleted); show "Not saved yet" for a new service.
- Surface `RecordedByEmail` / `LastModifiedByEmail` in the **Church Attendance Summary** report grid and Excel export (resolve user IDs to emails in the report query). PDF table unchanged in this pass.

**Migration (both contexts):**
```bash
cd AccraRoadAttendance
dotnet ef migrations add AddAttendanceAuditFields --context AttendanceDbContext --output-dir Migrations/AttendanceDb
dotnet ef migrations add AddAttendanceAuditFields --context OnlineAttendanceDbContext --output-dir Migrations
```
- Columns are nullable → safe on existing rows.
- Update `README.md` attendance/summary field lists.
- Online DB must be migrated before clients on the new build sync (the release workflow already runs the online migration step).

**Acceptance criteria**
- Creating a service stores the signed-in user's ID in `RecordedByUserId` and `LastModifiedByUserId`; editing another user's service changes only `LastModifiedByUserId`.
- Audit fields survive a sync round trip.
- Existing rows read back with null audit fields without errors.

### B2. Extract attendance save into a testable service
**Why:** the save transaction is the highest-risk code in the app; today it lives in a WPF code-behind `async void` handler and cannot be tested.

**Change:**
- New `Services/AttendanceService.cs` (scoped, injected with `AttendanceDbContext`, `CurrentUserService`):
  - `Task<AttendanceRoll> LoadRollAsync(DateTime date, ServiceType type)` — active members ordered by name, existing records merged, default `Absent`, plus saved summary values and last-saved info.
  - `Task<AttendanceSaveResult> SaveAsync(AttendanceSaveRequest request)` — owns the transaction, dirty-aware upsert (A1), no deletions (A2), audit fields (B1), summary upsert, totals computation, returns whether existing records were found and who/when saved. Validates: service type present, date present, date not in future, notes ≤ 500 chars, theme ≤ 500 chars, non-negative visitors/children/offering.
  - `Task<bool> HasExistingRecordsAsync(DateTime date, ServiceType type)`.
- `MarkAttendance.xaml.cs` keeps only UI concerns: collecting grid values into the request, showing dialogs/prompts, disabling controls, refreshing the grid.
- Move the "existing attendance — update?" decision out of the transaction: check existence before opening the transaction / before showing the visitors dialog, so the user is not prompted while a transaction is open.

**Acceptance criteria**
- Page behaviour unchanged except prompts now arrive before any transaction begins.
- No EF tracking leaks across repeated saves (service uses a fresh change tracker or clears it).
- All Phase 0 behaviours are now implemented in `AttendanceService`.

### B3. Add a test project (recommended)
- Add `AccraRoadAttendance.Tests` (xUnit) to the solution, targeting `net10.0-windows`; reference the app project.
- Use SQLite in-memory via the already-referenced `Microsoft.EntityFrameworkCore.Sqlite` package (or add `Microsoft.EntityFrameworkCore.InMemory`) — no LocalDB dependency.
- Test cases to cover:
  - Default status is `Absent` for every active member.
  - Insert sets sync flags false, timestamps, `RecordedByUserId`, `RecordedAt`.
  - Updating changed rows bumps `AttendanceLastModified`, resets `AttendanceSyncStatus`, preserves `RecordedAt` and `RecordedByUserId`.
  - Unchanged rows keep timestamps.
  - Re-saving does not delete rows for inactive members.
  - Summary totals (present, male, female, active `TotalMembers`, visitors/children/offering/theme) are correct; summary sync flags/timestamps update.
  - Validations reject future date, missing type, negative amounts.
  - (Optional) sync field-copy unit test if `SyncService` mapping is isolated.
- Wire `dotnet test` into `.github/workflows/ci.yml`.

**Acceptance criteria:** `dotnet test AccraRoadAttendance.sln` runs and passes; CI runs it.

---

## Phase 2 — Taking-attendance UX (default `Absent` stays)

### C1. Pre-save review inside the service-details dialog
**Problem:** because everyone defaults to `Absent`, saving a half-taken roll records the rest as absent and creates the summary.

**Change:**
- Keep the default `Absent` exactly as-is.
- Extend `VisitorsInputWindow` with parameters for the roll counts: `PresentCount`, `AbsentCount`, `ExcusedCount`, `TotalActive`, and `IsFirstSave` (or `ExistingRecordsFound`).
- Show a read-only summary block at the top: `Roll: 48 active members — 12 Present, 35 Absent, 1 Excused`.
- When `PresentCount == 0`, show a warning banner: `No member is marked Present. All 48 active members will be saved as Absent.` Confirm button text stays "Save summary"; the user can still save (no hard block). Optional: require a second click or change the button text to "Save anyway" in that case.
- Title/button wording: "Save service details".
- On the main page, show `Absent` and `Excused` counts next to the existing `Total Present` / male / female / visitors / children totals so the taker can see the ratio before clicking Save.

**Acceptance criteria**
- Fresh roll shows all members `Absent`; totals line reads Present 0 / Absent N.
- Saving with 0 present shows the warning but is possible after confirmation.
- Dialog totals always match the grid totals at the moment Save was clicked.
- Existing dialog validation (non-negative ints, decimal offering, Esc cancels) still works.

### C2. Bulk actions and keyboard marking
**Change:**
- Add toolbar buttons next to the search box:
  - **Mark all present** — sets `Status = Present` for the records in scope; does not change notes.
  - **Reset to absent** — sets `Status = Absent` for the records in scope.
- Scope = the currently filtered set (`VisibleRecords`: active members matching the search and zone filter). Button tooltip / confirmation shows the count and scope, e.g. `Set 23 filtered members to Present?` when a filter is active; when no filter is active the scope is the whole active roll and no confirmation is needed. If `_isSaving` or no service selected, ignore.
- Both actions mark `_hasUnsavedChanges = true`, refresh the grid, pagination and totals.
- Keyboard shortcuts on `MarkAttendance` (ignored when focus is in a text box or the visitors dialog):
  - `P` = Present, `A` = Absent, `E` = Excused for the selected grid row(s).
  - `Ctrl+S` = Save.
  - Optional: `Alt+P` etc. alternative, and a `Space` toggle Present/Absent on the selected row. Ensure shortcuts do not fire while typing in search/notes/theme or while the ComboBox dropdown is open.
- Add a small `hint` text under the grid describing the shortcuts.

**Acceptance criteria**
- "Mark all present" on a 300-member roll completes without visible lag (single refresh).
- Bulk actions respect the active search/zone filter and only touch filtered members.
- Shortcuts work on the selected row and do not interfere with text input.
- Dirty flag and leave-guard react to bulk changes.

### C3. Roll ordering, zone filter, richer search
**Change:**
- Sort the active roll by `LastName`, then `FirstName`, then `OtherNames` (case-insensitive). Apply before paging and totals.
- Add a **Zone** filter `ComboBox` ("All zones", each `Member.Zone` display name, "No zone"). Selecting filters `VisibleRecords`; totals on screen reflect the full roll (unchanged), and the pre-save review counts always reflect the full roll, not the filter.
- Include zone display name and `OtherNames` in search matching (name/phone/zone).
- Reset to page 1 when the filter/search changes.

**Acceptance criteria**
- Roll is alphabetical for new loads and reloads.
- Zone filter + search compose; clearing both returns the full roll.
- Totals and saved data are unaffected by the filter (all active members are still saved — same as today).

### C4. Date and service-type helpers
**Change:**
- Set `ServiceDatePicker.DisplayDateEnd = DateTime.Today`; on save/service call validate `date.Date <= DateTime.Today` (also enforced in `AttendanceService`). No future attendance.
- When the date is selected/changed and the service type is empty, pre-select the suggested type:
  - Sunday → `SundayService`
  - Wednesday → `WednesdayPrayer`
  - Thursday → `ThursdayBibleStudy`
  - other days → leave empty (so Special Event remains the user's explicit choice)
- If the user has already selected a type, never override it automatically.
- On Save, if the chosen type is one of the day-bound types (`SundayService`, `WednesdayPrayer`, `ThursdayBibleStudy`) and the date's weekday doesn't match, show a Yes/No confirmation: `16 Dec 2026 is a Wednesday. Save anyway as Sunday Service?` Proceed only on Yes. (Special Event is always allowed.)
- Keep the date default as today when opening the page.

**Acceptance criteria**
- Today's date cannot be moved into the future in the picker, and service logic rejects future dates.
- Choosing Wednesday 17 Dec 2026 with empty type auto-selects Wednesday Prayer; manually picking Sunday Service and saving shows the weekday warning.
- No existing reload/unsaved-changes prompts are bypassed by auto-selection (auto-selection during a guard rollback must not loop).

### C5. Save status caption and post-save state
**Change:**
- After a successful save, show `Last saved {local time} by {email}` (from B1 data) and refresh caption on reload of a different service.
- Disable Save and toolbar actions while loading/saving (A3).
- Confirm "Attendance saved successfully!" message remains (consider replacing with a non-blocking Snackbar in a later pass; not required).

**Acceptance criteria**
- Caption updates after save and after switching date/type (shows existing save info or "Not saved yet").
- No double prompts or stale totals after save + reload.

---

## Phase 3 — Report consistency and semantics

### Canonical attendance definitions (apply everywhere)

| Term | Definition |
|---|---|
| Members Present (`TotalPresent`) | Active-roll members with `Status == Present` on that service's attendance rows. Male + Female. |
| Children | Aggregate entered in the service-details dialog (children not individually marked in the roll). Never added into `TotalPresent`. |
| Visitors | Aggregate entered in the service-details dialog. Never added into `TotalPresent`. |
| Total Attendance (for display in reporting) | Members Present + Children + Visitors. Only ever shown as its own column/label, never stored in `TotalPresent`. |
| `TotalMembers` | Active members on the roll at save time. |
| Attendance % (per member) | `Present ÷ Eligible`, where `Eligible = services of the report scope held while the member was on the roll (on/after MembershipStartDate and before deactivation) − Excused`; members with `Eligible == 0` are omitted. |

### D1. Fix Service Type Report total
**Change:**
- `ReportsPage.xaml.cs` "Service Type Report" query:
  - `MalePresent = s.TotalMalePresent`
  - `FemalePresent = s.TotalFemalePresent`
  - `MembersPresent = s.TotalMalePresent + s.TotalFemalePresent`
  - `Children = s.Children`
  - `Visitors = s.Visitors`
  - `TotalAttendance = MembersPresent + Children + Visitors`
- Update `ReportGenerator.AddServiceTypeReportTable` columns/headers/data to match (`Members Present`, `Children`, `Visitors`, `Total Attendance`); keep date/service first.
- Excel export picks up the new grid columns automatically.
- Verify PDF column widths fit within the page.

**Acceptance criteria**
- Service Type Report no longer double-counts or hides children; `TotalAttendance` equals the sum of its parts; `Members Present` matches the Church Attendance Summary `TotalPresent` for the same service.

### D2. Rework Absentee Report
**Change (`ReportsPage.xaml.cs`, parameter UI + query; `ReportGenerator.AddAbsenteeReportTable`):**
- Parameters: Date range, Threshold % (default 50, 0–100), new optional **Service Type** selector (`All services` + each `ServiceType`). Update the dynamic parameter builder in `ReportTypeComboBox_SelectionChanged` accordingly.
- Scope services: `ChurchAttendanceSummaries` in the date range (and of the selected service type, if any). If none → info message, no rows.
- Members: only `IsActive == true` members (optionally, add a checkbox "Include inactive members", default off — decide at implementation; default off).
- For each active member, eligible services = services in scope with `SummaryDate >= MembershipStartDate.Date`.
- Pull attendance in range for those members (single query, e.g. grouped lookup `MemberId -> list of (ServiceDate, ServiceType, Status)`), then compute in memory:
  - `PresentCount` = eligible services where the member has `Status == Present`
  - `ExcusedCount` = eligible services where `Status == Excused` (or no row and member not present → not excused; only explicit Excused rows count)
  - `Eligible = eligibleServices − ExcusedCount`
  - Skip members with `Eligible <= 0`
  - `AttendancePercentage = PresentCount / Eligible * 100`
  - Include in output when `AttendancePercentage < Threshold`
- Output columns: `FullName`, `Present`, `Excused`, `EligibleServices`, `Attendance%` (rounded 1 dp), sorted by percentage ascending then name. Update PDF table and Excel automatically.
- Attendance rows are keyed per service; when the same date has multiple service types, match on `(ServiceDate, ServiceType)`.

**Acceptance criteria**
- Inactive members and members who joined after the range are excluded appropriately (new member's denominator only includes services after joining).
- Excused rows do not lower the percentage; a member with only Excused services is omitted.
- Service-type filter restricts both numerator and denominator.
- Row counts and percentages verified against a hand calculation for a small seeded dataset.

### D3. Dashboard consistency notes
- Dashboard "last Sunday" uses summary `TotalPresent` (members only) — now consistent with the canonical definition. Consider labelling the card "Members present" in a later UI polish pass.
- Dashboard absentee list (`Dashboard.xaml.cs:102-119`): keep its simple "no Present in 14 days" rule for now, but exclude members whose `MembershipStartDate` is in the future or who joined less than 14 days ago (already handled). Add a follow-up item to base it on "missed last N services" using the same eligible-services idea; optional in this phase.
- Dashboard total members/men/women currently count inactive members too; align to `IsActive` if the church wants that — flag for product decision, not part of attendance changes.

### D4. Remove stale offering total edge case (carried note)
- `ReportsPage` Offering Report still appends a "Period total" row when there are no services in range. Change to show only when there is at least one row (or show a zero total deliberately). Small, optional in this phase.

---

## Phase 4 — Sync hardening and conflict handling

### E1. UTC-safe sync timestamps
**Problem:** `LoadLastSyncTime` uses `DateTime.TryParse` without style/kind handling; all `*LastModified` values are written as UTC but may be compared against a local/unspecified parsed value.

**Change (`SyncService.cs`):**
- Load with `DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed)`; normalize to UTC (`parsed.Kind == Local ? parsed.ToUniversalTime() : DateTime.SpecifyKind(parsed, DateTimeKind.Utc)` if Unspecified).
- Always write UTC (`DateTime.UtcNow`, `"o"` format) for `LastSyncTime`; all `*LastModified` columns are UTC by convention.
- Add a short comment/constant documenting the convention.

**Acceptance criteria:** unit-level or manual check with a non-UTC local timezone (e.g. GMT): records modified just after a sync are still picked up on the next sync.

### E2. Sync conflict handling (pragmatic first pass)
**Problem:** Last-writer-wins per timestamp. With corrected timestamps, two devices editing the same record silently overwrite each other.

**Change:**
- Define a conflict as: a local row has unsynced local changes (`SyncStatus == false`, including rows created from another device's previous pull? no — only locally edited/new rows), and the online row exists with a strictly newer `LastModified` (or contains different values than the local base) at push/pull time.
- Policy in this pass:
  - Local unsynced rows are **never overwritten by pull**.
  - When push finds the online row newer than local, do not overwrite online either (currently it skips without changing the local sync flag, then pull would overwrite the local row — stop that). Instead record the conflict and leave both rows untouched.
  - Write a conflict record to a new optional `SyncConflict` local table (or at minimum log + include count in the sync progress message: `Sync completed with N conflicts — resolve manually`). Suggested table: `Id` (ULID), `EntityType` ("Attendance"/"Summary"), `EntityKey` (e.g. `MemberId|yyyy-MM-dd|ServiceType` or `SummaryDate|ServiceType`), `LocalLastModified`, `OnlineLastModified`, `DetectedAtUtc`, `Resolved` (bool). Local-only, no online mirror.
  - No conflict-resolution UI in this pass; conflicts are surfaced and can be resolved by re-saving on one device after the other syncs.
- Apply the same rule to `PushAttendances`/`PullAttendances` and the summary equivalents; member sync can follow later.

**Acceptance criteria**
- Simulated conflict (local unsynced edit at T1, online newer at T2): sync does not delete the local edit, logs a conflict, and reports it in the sync message.
- Non-conflicting flows (single device, multiple devices on different services) still sync normally.

### E3. Sync observability
- Replace `LogInformation(ex, ...)` on sync failures with `LogWarning`/`LogError`.
- Surface the count of failed rows in the sync progress/completion message so partial failures are visible instead of "Synchronization complete" when rows were skipped.

---

## Phase 5 — Structural improvements (separate releases)

### F1. `ServiceSession` model (supports multiple services per day, named events, locking)
**Goal:** today the only identity is `(ServiceDate, ServiceType)`, so a second Sunday service (evening) or two special events on the same day are impossible, and there is no lifecycle/lock state.

**Sketch:**
- New entity `ServiceSession`: `Id` (ULID string), `ServiceDate` (date), `ServiceType`, `Title` (nullable, for Special Event / custom name), `StartTime` (nullable `TimeSpan`), `Status` (`Open`/`Closed`), `Theme`, `Visitors`, `Children`, `OfferingAmount`, `RecordedByUserId`, `LastModifiedByUserId`, `CreatedAtUtc`, `LastModifiedUtc`, `SyncStatus`.
- `Attendance` gets nullable `ServiceSessionId` FK (cascade) and unique index `(ServiceSessionId, MemberId)`; existing unique index on `(MemberId, ServiceDate, ServiceType)` stays until data is migrated.
- `ChurchAttendanceSummary` stays as a derived/aggregate snapshot keyed by session Id (or keep composite key for compatibility until reports move over).
- Migration: create the table, backfill one session per existing summary/attendance `(date, type)` pair with deterministic dates/times, set `Attendance.ServiceSessionId` and summary link, then switch UI/reports to sessions in a second migration once all queries are moved.
- UI: "New service" / session picker on Attendance; "Completed" vs "Open" sessions; closed sessions are read-only until an admin re-opens them; multiple sessions on one day supported.
- Sync: add `ServiceSession` push/pull in dependency order (Members → Sessions → Attendances → Summaries).
- Reports updated to select by session and display Title if present.

**Why later:** high blast radius across UI, reports, dashboard, sync, and both migrations. Do as its own release with a written migration/rollback plan and a backup of the online DB first.

### F2. Visitor records
- New `Visitor` entity: `Id`, `ServiceSession` (or date + type until F1), `FullName`, `Phone`, `IsFirstTime`, `InvitedBy`, `Notes`, `FollowUpStatus`, `RecordedByUserId`, `LastModifiedUtc`, `SyncStatus`.
- Service-details dialog gains a small visitor list editor (add row, optional phone); summary `Visitors` count is derived from the list (or kept as a fallback for legacy rows).
- "Visitor and Newcomer Report" lists names/phones instead of only counts.
- Keep the aggregate `Visitors` field on the summary for sync compatibility/legacy.

### F3. Preserve member history on delete
- Today deleting a member cascades and permanently deletes their attendance. Prefer deactivation (`IsActive = false`) for anyone with attendance: in `Members.xaml.cs` `DeleteMember_Click`, block hard delete when attendance exists and prompt to deactivate instead. Optional soft-delete column if hard delete must remain.
- Dashboard and member counts then naturally exclude inactive members (decision for dashboard totals noted in D3).

### F4. UI polish backlog (optional, low priority)
- Non-blocking save snackbar instead of MessageBox.
- Attendance page: remember last-used service type per user, add Prev/Next service buttons.
- Export/print blank roll for manual recording.

---

## 4. Files likely to change

| File | Phases |
|---|---|
| `Views/Pages/Attendance/MarkAttendance.xaml(.cs)` | 0, 1, 2 |
| `Views/Pages/Attendance/VisitorsInputWindow.xaml(.cs)` | 2, (F2) |
| `Services/AttendanceService.cs` (new) | 1 |
| `Services/INavigationGuard.cs` (new or in `INavigationService.cs`) | 0 |
| `Services/INavigationService.cs` | 0 |
| `Views/MainWindow.xaml.cs` | 0 |
| `Services/SyncService.cs` | 0, 1, 4 |
| `Models/Attendance.cs`, `Models/ChurchAttendanceSummary.cs` | 1, (5) |
| `Data/AttendanceDbContext.cs`, `Data/OnlineAttendanceDbContext.cs` | 1, (5) |
| `Migrations/AttendanceDb/*`, `Migrations/*` | 1, (5) |
| `Views/Pages/Reports/ReportsPage.xaml.cs` | 1 (audit cols), 3 |
| `Views/Pages/Reports/ReportGenerator.cs` | 3 |
| `Views/Pages/Dashboard/Dashboard.xaml.cs` | 3 (optional) |
| `Views/Pages/Members/Members.xaml.cs` | (F3) |
| `AccraRoadAttendance.Tests/*` (new), `AccraRoadAttendance.sln`, `.github/workflows/ci.yml` | 1 |
| `README.md` | every phase |

---

## 5. Verification plan

### Automated (from Phase 1)
- Unit/integration tests listed in B3 running on SQLite in-memory.
- `dotnet build AccraRoadAttendance.sln -c Release --nologo` clean.
- `dotnet test AccraRoadAttendance.sln` green.

### Manual test matrix (run per release on Windows)

| # | Scenario | Expected |
|---|---|---|
| 1 | Open Attendance, pick Sunday Service on a past Sunday | All active members default to Absent, grid sorted alphabetically, Save enabled |
| 2 | Mark a few present, save | Visitors dialog shows counts; warning only when 0 present; signed-in user stored; summary and rows written; caption shows saved time/user |
| 3 | Re-open same date/type | Statuses/notes/theme/visitors/children/offering restored |
| 4 | Edit one member to Present and save (after a sync) | Confirmation prompt; only that row's `AttendanceLastModified` bumped and `AttendanceSyncStatus=false`; untouched rows unchanged; original `RecordedAt` preserved |
| 5 | Deactivate a member with attendance; re-save that service | Member not on roll; their historical row remains; report still shows it |
| 6 | Make edits and click Dashboard / Members / Reports / Logout / Exit / Alt+F4 | Unsaved prompt appears; No keeps everything; Yes discards and leaves |
| 7 | Double-click Save | One dialog, one transaction |
| 8 | Future date | Not selectable; service rejects |
| 9 | Wednesday date with empty type | Auto-selects Wednesday Prayer; picking Sunday Service + Save shows weekday warning |
| 10 | Search/zone filter + Mark all present | Only filtered members set to Present; totals and date/full roll saved as before |
| 11 | Sync from local to online after edits and adds | Online DB matches; local sync flags true; no errors in log |
| 12 | Sync conflict simulation | No silent overwrite; conflict count reported |
| 13 | Service Type Report vs Church Attendance Summary | Members Present matches TotalPresent; Total Attendance = Members + Children + Visitors |
| 14 | Absentee Report: inactive member, new member mid-range, Excused member, service-type filter | Inactive excluded; new member denominator starts at join date; Excused excluded from denominator; filter applies to both sides |
| 15 | Sign in as a second user and edit | `LastModifiedByUserId` changes, `RecordedByUserId` does not |

### Data migration checks (after Phase 1/5 migrations)
- Apply to a copy of a real local DB and verify row counts and that old rows read correctly (null audit fields).
- Migrate the online DB before testing sync with a new client.

---

## 6. Release / deployment checklist

1. For any migration phase, generate migrations for **both** contexts with the same name; do not edit applied migrations.
2. Back up the online database before applying new migrations; run `dotnet ef database update --context AttendanceDbContext` locally and ensure the release workflow's online migration step succeeds.
3. Bump `ApplicationRevision` in `ClickOnceProfile.pubxml` per README release process.
4. Update `README.md` sections: Attendance Management, Attendance Fields, Summary Fields, Reports (changed columns/absentee rules), Dashboard notes, Changelog.
5. Verify no secrets/connection strings are touched by the changes.
6. Smoke-test with a fresh LocalDB database (migrations from scratch) and an upgraded database.

---

## 7. Open decisions (defaults proposed — confirm or override)

| # | Decision | Proposed default |
|---|---|---|
| 1 | Audit identity storage | Store user ID only; resolve email via `AspNetUsers`; no FK; no name snapshot |
| 2 | Pre-save warning when 0 present | Warning banner in dialog + "Save anyway" confirmation; never a hard block |
| 3 | Bulk `Mark all present` scope | Filtered set when search/zone filter active, whole active roll otherwise |
| 4 | Service Type Report total | Replace `TotalPresent = Male + Female + Children` with `Members Present`, `Children`, `Visitors`, `Total Attendance` |
| 5 | Absentee Report scope | Active members only; per-member eligible services from join date; Excused excluded from denominator; optional service-type filter; output Present/Excused/Eligible/% |
| 6 | Sync conflicts | Keep local unsynced edits, skip overwrite, log/report conflicts; no resolution UI yet |
| 7 | Phase 5 timing | Defer `ServiceSession`, visitor records, soft delete to separate releases after Phases 0–3 are live |
| 8 | Should "Mark all present" exist at all? | Yes, as a convenience button only; default remains Absent |
| 9 | Dashboard member totals excluding inactive | Out of scope unless confirmed |

---

## 8. Suggested first implementation slice

**Slice 1 (no schema, no UX redesign): A1, A2, A3, A4, A5, A6 + build + manual scenarios 2, 4, 5, 6, 7, 11.**

**Slice 2: Phase 2 (C1–C5) + manual scenarios 1, 2, 8, 9, 10.**

**Slice 3: Phase 1 (B1–B3) + Phase 3 (D1–D4) + remaining manual scenarios.**

**Slice 4: Phase 4, then Phase 5 as separately planned releases.**
