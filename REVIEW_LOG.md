# Review log

## Iteration 1 — working-tree slice on RuntimeUpgrade

Snapshot before fixes:

```
 M AccraRoadAttendance/App.xaml
 M AccraRoadAttendance/Data/AttendanceDbContext.cs
 M AccraRoadAttendance/Data/OnlineAttendanceDbContext.cs
 M AccraRoadAttendance/Models/Member.cs
 M AccraRoadAttendance/Views/Pages/Attendance/MarkAttendance.xaml
 M AccraRoadAttendance/Views/Pages/Attendance/MarkAttendance.xaml.cs
 M AccraRoadAttendance/Views/Pages/Dashboard/Dashboard.xaml
 M AccraRoadAttendance/Views/Pages/Dashboard/Dashboard.xaml.cs
 M AccraRoadAttendance/Views/Pages/Members/AddMembers.xaml.cs
 M AccraRoadAttendance/Views/Pages/Members/EditMembers.xaml.cs
 M AccraRoadAttendance/Views/Pages/Members/Members.xaml
 M AccraRoadAttendance/Views/Pages/Members/Members.xaml.cs
 M AccraRoadAttendance/Views/Pages/Reports/ReportGenerator.cs
 M AccraRoadAttendance/Views/Pages/Reports/ReportsPage.xaml
 M AccraRoadAttendance/Views/Pages/Reports/ReportsPage.xaml.cs
?? AccraRoadAttendance/Converters/BooleanToActiveStatusConverter.cs
?? AccraRoadAttendance/Services/MemberImportService.cs
?? AccraRoadAttendance/Views/Pages/Members/ImportMembersWindow.xaml
?? AccraRoadAttendance/Views/Pages/Members/ImportMembersWindow.xaml.cs
```

```
 AccraRoadAttendance/App.xaml                       |   1 +
 AccraRoadAttendance/Data/AttendanceDbContext.cs    |   4 +-
 AccraRoadAttendance/Data/OnlineAttendanceDbContext.cs |   4 +-
 AccraRoadAttendance/Models/Member.cs               |   5 +-
 AccraRoadAttendance/Views/Pages/Attendance/MarkAttendance.xaml |  33 +++-
 AccraRoadAttendance/Views/Pages/Attendance/MarkAttendance.xaml.cs | 200 ++++++++++++++++-----
 AccraRoadAttendance/Views/Pages/Dashboard/Dashboard.xaml |   2 +-
 AccraRoadAttendance/Views/Pages/Dashboard/Dashboard.xaml.cs |  13 +-
 AccraRoadAttendance/Views/Pages/Members/AddMembers.xaml.cs |  11 ++
 AccraRoadAttendance/Views/Pages/Members/EditMembers.xaml.cs |  13 +-
 AccraRoadAttendance/Views/Pages/Members/Members.xaml |  97 +++++++---
 AccraRoadAttendance/Views/Pages/Members/Members.xaml.cs | 149 ++++++++++++---
 AccraRoadAttendance/Views/Pages/Reports/ReportGenerator.cs |  29 +--
 AccraRoadAttendance/Views/Pages/Reports/ReportsPage.xaml |   7 +
 AccraRoadAttendance/Views/Pages/Reports/ReportsPage.xaml.cs |  94 +++++++++-
 15 files changed, 539 insertions(+), 123 deletions(-)
```

### Discovery

- Repo root: `/home/helmut/Documents/My Projects/AccraRoadAttendance`
- Branch: `RuntimeUpgrade`
- Build command defined by README: `dotnet build -c Release`
- No test project, no lint script, no benchmark harness
- Runtime: Linux, WPF UI cannot run, SQL Server LocalDB not available here
- Commit authorization: granted by the review prompt

### Gate state

| Gate | State | Evidence |
| --- | --- | --- |
| Build | PASS | `dotnet build AccraRoadAttendance.sln -c Release --nologo` → Build succeeded, 0 warnings, 0 errors |
| Lint | N/A | Repo defines no lint command. `dotnet format` is not a project gate and was not used as one |
| Test | N/A | `dotnet test AccraRoadAttendance.sln --nologo` exited 0 after restore and ran no tests. Glob found no test project |
| Performance | N/A | Classification C. Member import and report export are not a stated hot path, and no harness exists |

### Pass ledger

| Pass | State | Tools | Findings | Dismissals |
| --- | --- | --- | --- | --- |
| 1 Bugs | done | git diff, Read | status rebind dirty flag; theme save dirty flag; failed status toggle | date reload guards |
| 2 Edges | done | Read, snapshot grep | import length overflow; invalid rows reserving phones; duplicate check only at preview | filtered unique indexes already in snapshot |
| 3 Security | done | Read | Excel formula injection on report export | import reads a user-chosen xlsx path |
| 4 Senior | done | csproj, sln, workflows | no tests for import | no migration needed for filter already in snapshot |
| 5 UI | done | MainWindow.xaml, Members.xaml | toolbar overlap at MinWidth 960 | WPF click-through blocked on Linux |

### Findings

Fixed:

- `MarkAttendance.xaml.cs:547` — status ComboBox rebinding set `_hasUnsavedChanges` because paging rebuilds the grid. Ignored when `RemovedItems.Count == 0`.
- `MarkAttendance.xaml:67` and `MarkAttendance.xaml.cs:515` — theme edits did not mark unsaved changes. Save now writes the theme before clearing the flag (`MarkAttendance.xaml.cs:817`).
- `Members.xaml.cs:501` — failed activate/deactivate left `IsActive` flipped. Previous values are restored.
- `MemberImportService.cs:273` — import now checks column max lengths from the EF snapshot.
- `MemberImportService.cs:362` — only valid rows reserve a phone or email in the sheet.
- `ImportMembersWindow.xaml.cs:95` — import rechecks phones and emails immediately before save.
- `ReportsPage.xaml.cs:644` — Excel export prefixes values that start with `=`, `+`, `-`, `@`, tab, or CR.
- `Members.xaml:34` — action buttons and filters share a WrapPanel so they can wrap instead of overlapping.

Dismissed:

- Unique email/phone filters: snapshot already has `.HasFilter("[Email] IS NOT NULL")` at `AttendanceDbContextModelSnapshot.cs:278`.
- Age calculation uses full birthday at `Member.cs:228`.
- Dashboard absentees require 14 days on the roll at `Dashboard.xaml.cs:116`.

Open / residual:

- WPF screens were not clicked through on Linux.
- No automated tests cover import, attendance reload, or reports.
- Offering report still adds a period-total row when the range has no services. P3.
- Saving attendance still removes records for members who are no longer on the active list (`MarkAttendance.xaml.cs:744`). This remove path was already present before the slice.

Out of scope:

- Default admin credentials, secrets in source, and role checks were not part of this slice.

### Teardown

- No `.cursor/ralph/` directory was created.
- No temporary review files were left except this log.
- Commit `2c0ffc6` contains the slice. `REVIEW_LOG.md` is left untracked because it is a review record, not product code.

### Residual notes

Status: COMPLETE WITH NOTES. Build passed. Lint and test are N/A. UI runtime verification is blocked on Linux.

---

## Iteration 2 — working-tree slice on RuntimeUpgrade (Windows)

Snapshot before review:

```
 M AccraRoadAttendance/Views/Pages/Attendance/MarkAttendance.xaml
 M AccraRoadAttendance/Views/Pages/Attendance/MarkAttendance.xaml.cs
 M AccraRoadAttendance/appsettings.Development.json
?? .grok/skills/accraroad-release-deploy/
```

```
 AccraRoadAttendance/Views/Pages/Attendance/MarkAttendance.xaml    | 2 --
 AccraRoadAttendance/Views/Pages/Attendance/MarkAttendance.xaml.cs | 6 ++++++
 AccraRoadAttendance/appsettings.Development.json                  | 2 +-
 3 files changed, 7 insertions(+), 3 deletions(-)
```

Branch `RuntimeUpgrade`, HEAD `7c35c55`. No staged changes.

### Discovery

- Repo root: `C:\Users\helmu\Documents\My projects\AccraRoadAttendance`
- `git` is not on PATH; used bundled `C:\Users\helmu\AppData\Local\grok\git\2.55.0.windows.5\cmd\git.exe`
- Build command defined by README: `dotnet build AccraRoadAttendance.sln -c Release --nologo`
- No test project, lint script, or benchmark harness (`README.md:519`). Only project is `AccraRoadAttendance.csproj` (`net10.0-windows`); .NET SDK `11.0.101` is installed.
- Runtime: Windows. WPF app not launched (would touch LocalDB/remote DB); UI verified statically only.
- Slice touches `AccraRoadAttendance` only: `MarkAttendance.xaml`, `MarkAttendance.xaml.cs`, `appsettings.Development.json`; untracked `.grok/skills/accraroad-release-deploy/SKILL.md` is documentation, not part of the code fix.
- Commit authorization: granted by prompt, blocked by open P0.

### Gate state

| Gate | State | Evidence |
| --- | --- | --- |
| Build | PASS | `dotnet build AccraRoadAttendance.sln -c Release --nologo` → `Build succeeded. 0 Warning(s) 0 Error(s)` |
| Lint | N/A | No lint command/config defined; `README.md:519` "There is no test project, lint script, or benchmark harness in the repository." No `.editorconfig`/`Directory.Build.props` found |
| Test | N/A | `dotnet test AccraRoadAttendance.sln --nologo` exited 0 and ran no tests; only `AccraRoadAttendance.csproj` exists |
| Performance | N/A | Classification C: removed XAML attribute, two O(1) null guards, one config string. No harness exists (`README.md:519`) |

### Pass ledger

| Pass | State | Tools | Findings | Dismissals |
| --- | --- | --- | --- | --- |
| 1 Bugs | done | git diff, Read | none | async reload reentrancy is pre-existing/out of slice |
| 2 Edges | done | Read, build, hash compare | none | JSON comments parse; guards cover startup init |
| 3 Security | done | git diff, git log -S, grep, Read | P0 active remote DB credential in tracked config; P2 `TrustServerCertificate=True` | secret already in prior commits (still needs rotation) |
| 4 Senior | done | csproj, README, build output check | P0 copied into build output; no tests | no dependency/API change |
| 5 UI | done (static) | Read XAML + handlers | none | initial date still Today via code-behind |

### Findings

Open:

- **P0 — `AccraRoadAttendance/appsettings.Development.json:15`** — `"OnlineConnection": "Server=db35342.public.databaseasp.net; Database=db35342; User Id=db35342; Password=[REDACTED]; Encrypt=True; TrustServerCertificate=True; MultipleActiveResultSets=True;"` (password redacted in this log). The working-tree diff uncomments a live remote SQL Server connection string with plaintext credentials. `App.xaml.cs:81-83` reads `OnlineConnection` and registers `OnlineAttendanceDbContext` with it; it overrides `"OnlineConnection": ""` at `appsettings.json:15`. The Release build copies it to `AccraRoadAttendance/bin/Release/net10.0-windows/appsettings.Development.json` (hash matched source: SHA256 prefix `4AF4E453669C`, 697 bytes). `git log -S` shows the credential already in commits `446c5c9` and `d4d69f7` and in HEAD as a comment, so rotation is required as well as removal. P0 → pause; not changed or committed. Human action: revert/uncomment the line, rotate the DB password, move the connection string to environment/user secrets (`ConnectionStrings__OnlineConnection`), review DB access rules, purge from history if appropriate.
- **P2 — `AccraRoadAttendance/appsettings.Development.json:15`** — `TrustServerCertificate=True` in the same connection string disables TLS certificate validation for a remote database. Fold into the same remediation.
- **Out of scope note** — `AccraRoadAttendance/Resources/encrypt.txt:5,7` contains a hardcoded openssl passphrase in a pre-existing tracked file not modified by this slice (not reproduced here); recommend rotation/removal.
- **Out of scope note** — `AccraRoadAttendance/Views/Pages/Attendance/MarkAttendance.xaml.cs:444` `if (!_isPageLoaded || _isLoadingAttendance) return;` can drop a selection change that happens while the second half of `LoadAttendanceAsync` is in flight; pre-existing code, not modified by this slice.
- **Out of scope note** — `.github/workflows/Deploy to gh-pages.yml:65` injects `secrets.PRODUCTION_CONNECTION_STRING` into `appsettings.json` at deploy time. Pre-existing deployment risk, untouched.

Fixed: none (no authorized in-slice code changes were needed; the P0 blocks autonomous fix/commit).

Dismissed:

- Startup null-reference risk in `ServiceTypeComboBox_SelectionChanged` / `ServiceDatePicker_SelectedDateChanged`: `MarkAttendance.xaml:46-50` no longer sets `SelectedDate` in XAML; guards added at `MarkAttendance.xaml.cs:493-494` and `504-505`; constructor still sets Today at `MarkAttendance.xaml.cs:41` (`ServiceDatePicker.SelectedDate = DateTime.Today;`) after `InitializeComponent()`. Build passed; runtime UI not exercised.
- JSON comments at `appsettings.Development.json:14` do not break the build; .NET JSON configuration permits comments.
- Untracked `.grok/skills/accraroad-release-deploy/SKILL.md` scanned for credentials (`db35342`, `Password=`): none found; documentation only, not committed.

### Teardown

- No temp/sentinel files created; no `.cursor/ralph/` directory created.
- Pre-existing untracked `.grok/skills/accraroad-release-deploy/` left untouched.
- Only `REVIEW_LOG.md` was modified by this review (plus ignored `bin/`/`obj/` artifacts refreshed by the build gate).

### Residual notes

Status: PAUSED. Build PASS; lint/test/perf N/A. Commit withheld because an open P0 (and P2) remains in the working tree. Human decision needed on the `OnlineConnection` configuration and credential rotation.

### Follow-up — commit request

User requested `commit` after the report. The live-credential P0 at `appsettings.Development.json:15` was not committed. The commit is scoped to the `MarkAttendance` startup guard fix and this review log only. `appsettings.Development.json` stays modified in the working tree, and `.grok/skills/accraroad-release-deploy/` stays untracked.

## Iteration 3 — working-tree slice on RuntimeUpgrade (.NET 10 ClickOnce release)

Snapshot before review:

```
 D ".github/workflows/Deploy to gh-pages.yml"
 D .github/workflows/TestDeploy
 D .github/workflows/jekyll-gh-pages.yml
 D .github/workflows/main.yml
 M .grok/skills/accraroad-attendance/SKILL.md
 M .grok/skills/accraroad-release-deploy/SKILL.md
 M .grok/skills/accraroad-windows/SKILL.md
 M AccraRoadAttendance/AccraRoadAttendance.csproj
 M README.md
?? .github/workflows/release.yml
?? ClickOnceWeb/
```

```
 .github/workflows/Deploy to gh-pages.yml       | 115 -----------
 .github/workflows/TestDeploy                   |  40 ----
 .github/workflows/jekyll-gh-pages.yml          |  51 -----
 .github/workflows/main.yml                     |  28 ---
 .grok/skills/accraroad-attendance/SKILL.md     |   1 +
 .grok/skills/accraroad-release-deploy/SKILL.md | 257 +++++++++----------------
 .grok/skills/accraroad-windows/SKILL.md        |   3 +-
 AccraRoadAttendance/AccraRoadAttendance.csproj |   1 -
 README.md                                      |   9 +-
 9 files changed, 97 insertions(+), 408 deletions(-)
```

Branch `RuntimeUpgrade`. Commit authorization granted by this prompt.

### Discovery

- Repo root: `C:\Users\helmu\Documents\My projects\AccraRoadAttendance`
- Build command: `dotnet build AccraRoadAttendance.sln -c Release --nologo` (`accraroad-verify`, `README.md:515`)
- Lint/test/benchmark: none (`README.md:521`)
- Slice: GitHub Actions ClickOnce release, landing page, csproj ClickOnce include, skills/README
- Runtime: Windows. ClickOnce publish and GitHub Pages deploy not run. Live Pages probed with Invoke-WebRequest.
- No DB/browser credentials used in this run.

### Gate state

| Gate | State | Evidence |
| --- | --- | --- |
| Build | PASS | `dotnet build AccraRoadAttendance.sln -c Release --nologo` → `Build succeeded. 0 Warning(s) 0 Error(s)` |
| Lint | N/A | `README.md:521` "There is no test project, lint script, or benchmark harness in the repository." |
| Test | N/A | `Get-ChildItem -Recurse -Filter "*Test*.csproj"` returned empty. Skill forbids inventing a test command. |
| Performance | N/A | Classification C. Workflow YAML and static HTML are not an app hot path. No harness (`README.md:521`). |

### Pass ledger

| Pass | State | Tools | Findings | Dismissals |
| --- | --- | --- | --- | --- |
| 1 Bugs | done | Read release.yml, Invoke-WebRequest live manifest, `[version]` compares | P1 404/unparsed live treated as 0.0.0.0 | MSBuild version override fail-closed by validate step |
| 2 Edges | done | version compares; HEAD/GET probes; v3 action.yml | invalid `include-hidden-files` on upload-pages-artifact@v3 | HEAD setup.exe 200; v3 Windows tar includes `.nojekyll` |
| 3 Security | done | grep workflows/ClickOnceWeb; csproj; appsettings.json | none in slice | secret only in env for `dotnet ef`; Development.json still excluded |
| 4 Senior | done | Read skill, workflow, Pages action.yml | no PR CI | Actions Pages does not need `.nojekyll` |
| 5 UI | done | Read ClickOnceWeb/index.html | P3 missing :focus-visible | lang, viewport, relative setup.exe / .application links |

### Findings

Fixed:

- **P1 — `.github/workflows/release.yml:55-80`** — `$live = "0.0.0.0"` plus a 200 body that failed `assemblyIdentity` left live at 0.0.0.0. `[version]"1.0.0.0" -le [version]"1.0.0.54"` is True, so a 404 after switching Pages to GitHub Actions would have allowed `v1.0.0` (`1.0.0.0`) and existing 1.0.0.54 clients would not update. Live GET of `AccraRoadAttendance.application` is 200, `parsed=1.0.0.54`. Guard now parses the live version, fails on a non-manifest 200, and uses floor `1.0.0.54` on 404.

Dismissed:

- Secret interpolation: `release.yml:97` sets `PRODUCTION_CONNECTION_STRING: ${{ secrets.PRODUCTION_CONNECTION_STRING }}` and passes `"$env:PRODUCTION_CONNECTION_STRING"` to `dotnet ef`. No rewrite of `appsettings.json`. Payload scan throws if the secret appears (`release.yml:219-227`).
- `appsettings.Development.json` remains `ExcludeFromClickOnce` (`AccraRoadAttendance.csproj:44`). Base `appsettings.json` is included (`csproj:46-48`).
- `include-hidden-files` on `upload-pages-artifact@v3`: v3 `action.yml` has no such input (only `name`, `path`, `retention-days`). Adding it would fail the deploy. v3 Windows tar excludes `.git`/`.github` only, so `.nojekyll` is packed. Input not added.
- Live `HEAD` of `setup.exe` returned 200; `index.html` currently 404 until the first `release.yml` deploy.
- ClickOnce `ApplicationVersion` CLI override is fail-closed: `release.yml:176-178` throws if the published manifest version does not equal `EXPECTED_VERSION`.

Open:

- **P3 — `ClickOnceWeb/index.html:53-69`** — `a.button` has no `:focus-visible` style. Keyboard focus is the browser default only.
- **P3 — no pull-request build workflow.** `release.yml` deploys only on a published release / dispatch. Compile-on-PR is absent. Same as the old pipeline (deployed on `master`, no PR build).
- **P2 — `release.yml:104`** — `--connection "$env:PRODUCTION_CONNECTION_STRING"` breaks if the secret contains a double quote. Recorded only.

Out of scope:

- Live `1.0.0.54` payload still serves `appsettings.json.deploy` with a non-empty `OnlineConnection` password. Rotate that credential before the first `release.yml` deploy. Not in this working tree.
- ClickOnce publish itself was not run (Windows MSBuild publish is a release step, not the build gate).

### Teardown

- No `.cursor/ralph/` directory. No `accraroad*` temp files.
- No stash/reset.

### Residual notes

Status: COMPLETE WITH NOTES. Build PASS. Lint/test/perf N/A per repo. P1 closed. First production tag must be `v1.0.55` or higher. Set Pages source to GitHub Actions before that release. Rotate the previously published database password.

## Iteration 4 - working-tree slice on RuntimeUpgrade (attendance improvement plan)

Snapshot before review: 22 modified, 10 untracked (`.config/`, `ATTENDANCE_IMPROVEMENT_PLAN.md`, `AccraRoadAttendance.Tests/`, both `AddAttendanceAuditFields` migrations + designers, `AbsenteeReportCalculator.cs`, `AttendanceService.cs`, `INavigationGuard.cs`). Branch `RuntimeUpgrade`. Commit authorized by the prompt.

### Pass ledger

| Pass | Done | Inspected | Key result |
| --- | --- | --- | --- |
| 1 Bugs | done | `AttendanceService`, `MarkAttendance` (xaml/cs), `VisitorsInputWindow` (xaml/cs), `SyncService`, `ReportsPage`/`ReportGenerator`, `Members`, both DbContexts + migrations, tests | 5 functional defects found and fixed (see Findings) |
| 2 Edges | done | load-failure path, duplicate/missing roll entries, notes/theme limits, NaN/Infinity report threshold, partial sync failure watermark, DI scopes, unique index | all closed; regression test added for missing active members |
| 3 Security | done | audit columns/`CurrentUserService`, EF usage, migrations, strings in dialogs/reports | no auth or injection regressions in slice; `CurrentUserService` singleton only resolves scoped `UserManager` inside a `CreateScope()` |
| 4 Senior | done | transaction/audit semantics, UTC timestamps, idempotent upsert, navigation guard, DI lifetimes, migration parity | no P0/P1; `SaveChangesAsync` is one transaction per roll; both contexts have matching audit columns/migrations |
| 5 UI | done | dialog defaults/focus/validation, warning wording, MaxLength, stale report grid, dialog close behavior | warning wording and redundant `Close()` after `DialogResult` fixed; theme/notes limits enforced before dialogs close |

### Findings

Fixed:

- **P1 - `MarkAttendance.xaml.cs` `SaveAttendance_Click`** - `_isSaving` was set only after the `await HasExistingRecordsAsync(...)` and the visitors dialog, so a rapid second click / Ctrl+S could open a second dialog or concurrent save. Guard is now set before the first await and reset in `finally`.
- **P1 - `MarkAttendance.xaml.cs` `LoadAttendanceAsync`** - a failed reload left the previous service's `attendanceRecords` and `_loadedDate` in place while the pickers showed the new date/type, and `SaveAttendanceButton` stayed enabled, allowing the old roll to be saved under the new service. Load now clears records/totals/theme/loaded markers on failure, and `UpdateActionAvailability` requires the loaded date+service to match the current pickers.
- **P1 - `SyncService.cs`** - `SaveLastSyncTime(DateTime.UtcNow)` ran even when push/pull had failed rows, so an old remote row that failed to pull would be permanently skipped by the next sync watermark. Watermark now advances only when `_failedRowCount == 0`; failed local rows are still retried via their sync-status flag.
- **P1 - `AttendanceService.cs` `SaveAsync`** - active members missing from the submitted entries (e.g. added while the roll page was open) were omitted entirely, producing incomplete rolls. They are now inserted as `Absent` in the same transaction and counted in totals.
- **P2 - `ReportsPage.xaml.cs`** - changing report type/parameters left the previous report's `ItemsSource` in the grid, so Print/Export could run a different report over stale rows; grid is cleared on report-type change. Non-finite thresholds (`NaN`/`Infinity`) passed `double.TryParse` and range checks, now rejected with `double.IsFinite`.
- **P2 - `VisitorsInputWindow.xaml.cs` / `.xaml`** - zero-present warning claimed all members would be saved Absent even when some were Excused; now reports Absent/Excused counts. Redundant `Close()` after `DialogResult = ...` removed from Save/Cancel/Escape handlers (setting `DialogResult` closes a dialog; a second `Close()` could throw inside the save handler's `catch` and show a spurious validation error). Theme text boxes in `MarkAttendance` and `VisitorsInputWindow` now `MaxLength=500` matching `AttendanceService.MaxThemeLength`.
- **Test - `AttendanceServiceTests`** - added `Save_InsertsAbsentRowsForActiveMembersMissingFromEntries` covering the missing-member fix and audit fields/summary totals (12 -> 13 tests).

Dismissed:

- `CurrentUserService` is a singleton depending on root `IServiceProvider`; it creates its own scope for `UserManager<User>` per login, so no captive scoped service. Read-only claim caches lock correctly.
- Duplicate `Attendance` rows cannot violate `AbsenteeReportCalculator` counts: `(MemberId, ServiceDate, ServiceType)` has a unique index in `AttendanceDbContext` and `OnlineAttendanceDbContext`, and the calculator reads persisted rows.
- Both `AddAttendanceAuditFields` migrations and model snapshots match their DbContexts (Online vs AttendanceDb namespaces); no drift found.
- `Members` deactivation reload captures the member name before/independently of rebinding the list; no null-reference path found.
- `ReportGenerator` accepts dynamic rows for existing report types; the changed report code only supplies the already-expected shapes.

Open:

- None blocking. P3: no automated UI/WPF tests; UI flows verified by inspection and unit tests only (SQLite in-memory, no LocalDB/SQL Server runtime test).

### Gates

| Gate | Result | Evidence |
| --- | --- | --- |
| Build | PASS | `dotnet build AccraRoadAttendance.sln -c Release --nologo`: 0 warnings, 0 errors |
| Lint | N/A | no `.editorconfig`, ruleset, analyzers, or lint script in repo |
| Test | PASS | `dotnet test AccraRoadAttendance.Tests\AccraRoadAttendance.Tests.csproj -c Release --no-build --nologo`: 13 passed, 0 failed, 0 skipped |
| Perf | C | no hot-path change beyond existing per-roll LINQ/dictionary loops; no benchmark harness in repo |

### Teardown

- No `.cursor/ralph/` directory. No temp `.orig`/`.tmp`/`.bak` files outside `bin`/`obj`.
- No stash/reset.

### Residual notes

Status: COMPLETE. Phases 0-4 of the attendance improvement plan implemented; Phase 5 deferred per plan. Default remains Absent. Migrations generated but not applied to local/online databases; migrate the online database before shipping new clients. UI was not launched interactively (no WPF runtime harness).
## Iteration 5 - RALPH review of commit 7af6428 on RuntimeUpgrade

Snapshot before review: clean working tree at `7af6428` (`RuntimeUpgrade`, one commit ahead of `origin/RuntimeUpgrade` / `6b278f8`). Slice reviewed: `git diff origin/RuntimeUpgrade..HEAD` (36 files, +4488/-731). Commit authorized by the prompt.

### Pass ledger

| Pass | Done | Inspected | Key result |
| --- | --- | --- | --- |
| 1 Bugs | done | `AttendanceService`, `MarkAttendance` (xaml/cs), `VisitorsInputWindow` (xaml/cs), `SyncService`, `ReportsPage`/`ReportGenerator`, `Members`, both DbContexts + migrations/designers/snapshots, tests | 2 UI correctness defects found and fixed (theme typing trim, stale report grid); no P0/P1 |
| 2 Edges | done | theme typing/empty/save path, failed report generation, missing active members roll, partial sync failure watermark, duplicate attendance upsert, migration parity | all closed; watermark still advances only when `_failedRowCount == 0` |
| 3 Security | done | audit columns/`CurrentUserService`, EF usage, migrations, dialog/report strings | no auth or injection regressions; `CurrentUserService` resolves scoped `UserManager` in its own scope |
| 4 Senior | done | transaction/audit semantics, UTC timestamps, idempotent upsert, navigation guard, DI lifetimes, conflict handling scope | no P0/P1; conflict handling matches plan E2 scope; both contexts/migrations in parity |
| 5 UI | done | visitors dialog defaults/focus/validation/warnings/MaxLength, report grid lifecycle, stale-grid handling on generate | zero-present warning and MaxLength fixes confirmed; theme spaces and stale grid fixed |

### Findings

Fixed:

- **P2 - `VisitorsInputWindow.xaml.cs` `ServiceTheme`** - the setter trimmed on every `PropertyChanged` update, while `ThemeTextBox` binds with `UpdateSourceTrigger=PropertyChanged`. Typing a space between words was immediately stripped, making multi-word themes impossible to enter. The setter now stores `value ?? string.Empty`, and `SaveButton_Click` trims before saving; `AttendanceService` normalization still trims and enforces `MaxThemeLength`.
- **P2 - `ReportsPage.xaml.cs` `GenerateReport_Click`** - any validation failure (missing date, bad range, missing member/service type, invalid threshold) returned early leaving the previous report's rows in `ReportDataGrid`, so Print/Export could still run over stale rows. The grid is now cleared at the start of every generate attempt.

Dismissed:

- `ReportGenerator` PDF Church Attendance Summary table omits audit columns: plan B1 scopes audit emails to the report grid and Excel export; PDF table is intentionally unchanged in this pass.
- `SyncService` member pull keeps the online row's `SyncStatus` and has no local-edit conflict prompt: plan E2 explicitly scopes conflict handling to `PushAttendances`/`PullAttendances` and summaries; member sync can follow later. Push still compares `LastModified` and re-evaluates rows, so no data loss path found.
- `SyncService.SyncDataAsync` has pre-existing redundant `Task.Delay` calls on success/retry paths (unchanged by this commit); cosmetic latency only, not introduced here.
- Existing 13 xUnit tests cover the service/calculator paths on SQLite in-memory; WPF UI and SQL Server/LocalDB are not exercised at runtime.

Open:

- None blocking. P3: no automated WPF UI tests; UI fixes verified by inspection and build only.

### Gates

| Gate | Result | Evidence |
| --- | --- | --- |
| Build | PASS | `dotnet build AccraRoadAttendance.sln -c Release --nologo`: 0 warnings, 0 errors |
| Lint | N/A | no `.editorconfig`, ruleset, analyzers, or lint script in repo |
| Test | PASS | `dotnet test AccraRoadAttendance.Tests\AccraRoadAttendance.Tests.csproj -c Release --no-build --nologo`: 13 passed, 0 failed, 0 skipped |
| Perf | C | no hot-path change in this review; no benchmark harness in repo |

### Teardown

- No `.cursor/ralph/` directory. No temp `.orig`/`.tmp`/`.bak` files outside `bin`/`obj`.
- No stash/reset.

### Residual notes

Status: COMPLETE. Build and test gates PASS; no open P0/P1. Default for active members remains Absent. Phases 0-4 remain implemented; Phase 5 stays deferred per plan. Migrations are generated but not applied to local/online databases; migrate the online database before shipping new clients.
## Iteration 6 - RALPH review of unpushed commits 7af6428 and c22d803 on RuntimeUpgrade

Snapshot before review: clean working tree at `c22d803`; unpushed range `origin/RuntimeUpgrade..HEAD` = `7af6428` + `c22d803` (36 files, +4544/-733). Branch `RuntimeUpgrade`. Commit authorized by the prompt.

### Pass ledger

| Pass | Done | Inspected | Key result |
| --- | --- | --- | --- |
| 1 Bugs | done | Full unpushed diff: `AttendanceService`, `MarkAttendance`.xaml/.cs, `VisitorsInputWindow`, `SyncService`, `ReportsPage`/`ReportGenerator`, `AbsenteeReportCalculator`, `Members`, `MainWindow`/navigation guard, both DbContexts + migrations/designers/snapshots, tests, docs | 3 low/medium issues fixed (member pull sync flag, inputs enabled during load, inaccurate docs); no P0/P1 |
| 2 Edges | done | theme typing/save, failed report generation, stale grid, missing active members, partial sync failure watermark, member pull flag, migration model drift | `dotnet ef migrations has-pending-model-changes` clean for both `AttendanceDbContext` and `OnlineAttendanceDbContext`; all edge paths closed |
| 3 Security | done | audit columns/`CurrentUserService`, EF queries, migrations, report/Excel export escaping, dialog strings | no auth or injection regressions; audit IDs are nullable strings without FK as designed |
| 4 Senior | done | transaction/audit semantics, UTC timestamps, idempotent upsert, conflict rule scope, DI lifetimes, migration parity, PDF column widths | no P0/P1; Service Type PDF total width 17.4cm fits A4 with 1cm margins |
| 5 UI | done | dialog defaults/focus/validation/warnings/MaxLength, grid/pagination/totals, loading/saving control states, report grid lifecycle, README wording | previous theme-trim and stale-grid fixes confirmed; controls now disable during loading so typed input is not overwritten; docs corrected |

### Findings

Fixed:

- **P2 - `SyncService.cs` `PullMembers`** - pulled online members were saved locally with the online row's `SyncStatus` (typically `false`, since `PushMembers` copies the local unsynced flag before marking the local copy synced). Those rows were then re-scanned/selected for push on every future sync even though nothing changed locally. The detached online copy is now marked `SyncStatus = true` before insert/attach, matching attendance/summary pull behaviour; the per-row catch also clears the local change tracker so a failed member does not leave tracked state for later rows.
- **P2 - `MarkAttendance.xaml.cs` `UpdateActionAvailability`** - theme, search, and zone controls were only disabled during save, not during an in-flight load. A slow load could overwrite theme text the user typed while waiting, and zone changes during load were ignored by the event guard. These inputs now use the same `interactionEnabled` (`!_isLoadingAttendance && !_isSaving`) flag as the service pickers.
- **P3 - `README.md` / `ATTENDANCE_IMPROVEMENT_PLAN.md`** - corrected two behaviour descriptions (zero-present warning now says 0 Present with Absent/Excused counts; removed the nonexistent `Saving...` label claim) and updated the stale test count from 12 to 13 in both documents.

Dismissed:

- Member-pull conflict handling (local unsynced member overwritten by newer online member) remains out of scope per plan E2 ("member sync can follow later"); attendance/summary conflict rule is intact and verified.
- `SyncService.SyncDataAsync` redundant `Task.Delay` calls are pre-existing and unchanged.
- PDF Church Attendance Summary still omits audit columns by design per plan B1 (audit emails are grid/Excel only).
- WPF UI and SQL Server/LocalDB are not exercised at runtime; UI changes verified by inspection and Build. Tests use SQLite in-memory.

Open:

- None blocking. P3: no automated WPF UI tests.

### Gates

| Gate | Result | Evidence |
| --- | --- | --- |
| Build | PASS | `dotnet build AccraRoadAttendance.sln -c Release --nologo`: 0 warnings, 0 errors |
| Lint | N/A | no `.editorconfig`, ruleset, analyzers, or lint script in repo |
| Test | PASS | `dotnet test AccraRoadAttendance.Tests\AccraRoadAttendance.Tests.csproj -c Release --no-build --nologo`: 13 passed, 0 failed, 0 skipped |
| Perf | C | no hot-path regression; member push scan reduced for pulled rows; no benchmark harness in repo |

Additional verification: `dotnet ef migrations has-pending-model-changes --context AttendanceDbContext` and `--context OnlineAttendanceDbContext` both reported "No changes have been made to the model since the last migration."

### Teardown

- No `.cursor/ralph/` directory. No temp `.orig`/`.tmp`/`.bak` files outside `bin`/`obj`.
- No stash/reset.

### Residual notes

Status: COMPLETE. Build and test gates PASS; no open P0/P1. Default for active members remains Absent. Phases 0-4 remain implemented; Phase 5 stays deferred per plan. Migrations are generated (model drift clean) but not applied to local/online databases; migrate the online database before shipping new clients.
## Iteration 7 - RALPH review of unpushed commits 7af6428, c22d803 and fda4638 on RuntimeUpgrade

Snapshot before review: clean working tree at `fda4638`; unpushed range `origin/RuntimeUpgrade..HEAD` = `7af6428` + `c22d803` + `fda4638` (36 files, +4602/-733 before this iteration's fixes). Branch `RuntimeUpgrade`. Commit authorized by the prompt.

### Pass ledger

| Pass | Done | Inspected | Key result |
| --- | --- | --- | --- |
| 1 Bugs | done | Full unpushed diff: `SyncService`, `AttendanceService`, `MarkAttendance`.xaml/.cs, `VisitorsInputWindow`, `AbsenteeReportCalculator`, `ReportsPage`/`ReportGenerator`, `Members`, `MainWindow`/navigation guard, both DbContexts + migrations/designers/snapshots, tests, docs | 2 sync edge-case defects fixed (local PK on natural-key pull; member-push tracker cleanup); no P0/P1 |
| 2 Edges | done | natural-key matched rows with different local/online Ids, failed member push followed by later rows, theme typing/save, failed report generation, missing active members, partial sync failure watermark, migration drift | `dotnet ef migrations has-pending-model-changes` clean for both contexts against the Release assembly; edge paths closed |
| 3 Security | done | audit columns/`CurrentUserService`, EF queries/change tracking, migrations, report/Excel export escaping, dialog strings | no auth or injection regressions; no new data exposure |
| 4 Senior | done | transaction/audit semantics, UTC timestamps, idempotent upsert, conflict rule scope, retry/watermark behaviour, DI lifetimes, migration parity | no P0/P1; both contexts/migrations in parity; conflict handling matches plan E2 scope |
| 5 UI | done | dialog defaults/focus/validation/warnings/MaxLength, grid/pagination/totals, loading/saving control states, report grid lifecycle, README/CI/verify docs | previous fixes confirmed; stale "no test project"/"compile-only CI" documentation corrected |

### Findings

Fixed:

- **P2 - `SyncService.cs` `PullAttendances`** - an online row matched to a local row by natural key `(MemberId, ServiceDate, ServiceType)` can have a different `Id` than the local row. When the synced local row was older and the tracked lookup missed, the update branch set `values.Id = onlineAttendance.Id`, attached, and marked it Modified, so the UPDATE targeted a primary key that does not exist locally (concurrency exception every sync, blocking the watermark from advancing). The update now always keeps `localAttendance.Id`, preserving the existing local primary key while applying the online values.
- **P2 - `SyncService.cs` `PushMembers`** - the per-member catch did not clear the online change tracker, unlike attendance/summary push/pull paths. A failed added or attached member stayed tracked and was retried on every later member's `SaveChanges()`, cascading failures across the rest of the member push. The catch now calls `_onlineContext.ChangeTracker.Clear()`.
- **P3 - `README.md` / `.grok/skills/accraroad-verify/SKILL.md`** - removed remaining stale claims that the repo has no test project / no automated test suite / compile-only CI, and pointed the verification guide at the `AccraRoadAttendance.Tests` xUnit command.

Dismissed:

- Member-pull conflict handling (local unsynced member overwritten by newer online member) remains out of scope per plan E2 ("member sync can follow later"); attendance/summary conflict rule is intact.
- PDF Church Attendance Summary omits audit columns by design per plan B1 (audit emails are in grid and Excel export only).
- `SyncService.SyncDataAsync` redundant pre-existing `Task.Delay` calls are unchanged; latency only.
- WPF UI, SQL Server/LocalDB, and two-database sync runtime flows are not exercised by the SQLite in-memory unit tests; fixed sync paths verified by inspection and Release build.

Open:

- None blocking. P3: no automated WPF UI or sync integration tests.

### Gates

| Gate | Result | Evidence |
| --- | --- | --- |
| Build | PASS | `dotnet build AccraRoadAttendance.sln -c Release --nologo`: 0 warnings, 0 errors |
| Lint | N/A | no `.editorconfig`, ruleset, analyzers, or lint script in repo |
| Test | PASS | `dotnet test AccraRoadAttendance.Tests\AccraRoadAttendance.Tests.csproj -c Release --no-build --nologo`: 13 passed, 0 failed, 0 skipped |
| Perf | C | no hot-path regression; local tracked lookup and per-row tracker clear unchanged in cost; no benchmark harness in repo |

Additional verification: `dotnet ef migrations has-pending-model-changes --configuration Release --no-build` for both `AttendanceDbContext` and `OnlineAttendanceDbContext` reported "No changes have been made to the model since the last migration."

### Teardown

- No `.cursor/ralph/` directory. No temp `.orig`/`.tmp`/`.bak` files outside `bin`/`obj`.
- No stash/reset.

### Residual notes

Status: COMPLETE. Build and test gates PASS; no open P0/P1. Default for active members remains Absent. Phases 0-4 remain implemented; Phase 5 stays deferred per plan. Migrations are generated (model drift clean) but not applied to local/online databases; migrate the online database before shipping new clients.

## Iteration 8 - RALPH review of unpushed commits 7af6428..52fed9a on RuntimeUpgrade

Snapshot before review:

```
On branch RuntimeUpgrade
Your branch is ahead of 'origin/RuntimeUpgrade' by 4 commits.
nothing to commit, working tree clean
```

```
origin/RuntimeUpgrade..HEAD
52fed9a Fix sync natural-key pull and member push tracker cleanup after RALPH review
fda4638 Fix sync member flag and loading input state after RALPH review
c22d803 Fix visitors theme trimming and stale report grid after RALPH review
7af6428 Implement attendance improvement plan with default-Absent roll and review fixes
37 files changed, 4660 insertions(+), 737 deletions(-)
```

### Discovery

- Repo root: `C:\Users\helmu\Documents\My projects\AccraRoadAttendance`
- Branch: `RuntimeUpgrade` at `52fed9a`, ahead of `origin/RuntimeUpgrade` by 4 commits
- Slice: unpushed range `origin/RuntimeUpgrade..HEAD`
- Projects: `AccraRoadAttendance`, `AccraRoadAttendance.Tests`
- Build: `dotnet build AccraRoadAttendance.sln -c Release --nologo`
- Test: `dotnet test AccraRoadAttendance.Tests/AccraRoadAttendance.Tests.csproj -c Release --nologo`
- Lint/benchmark: none defined (`accraroad-verify`)
- Runtime: Windows. LocalDB not exercised. WPF screens not launched.
- Commit authorization: granted by this prompt

### Pass ledger

| Pass | State | Tools | Findings | Dismissals |
| --- | --- | --- | --- | --- |
| 1 Bugs | done | git diff/show, Read AttendanceService/SyncService/MarkAttendance/MainWindow/INavigationService | P2 nav highlight after cancelled leave | previous P1s already in 52fed9a (natural-key PK, member-push tracker) |
| 2 Edges | done | Read tests, SaveAsync missing-member loop, LoadAttendanceAsync failure path, HasExistingRecords | none blocking | deactivated members skipped; load failure clears roll |
| 3 Security | done | grep Password/OnlineConnection; Read ReportsPage.ToExcelText, CurrentUserService, migrations | none in slice | Excel prefix at ReportsPage.xaml.cs:767; OnlineConnection empty in tracked json |
| 4 Senior | done | csproj, migrations, ClickOnceProfile.pubxml, ci.yml, build | classification B, no harness | audit columns/migrations in parity; CI test job on windows-latest |
| 5 UI | done | Read MarkAttendance.xaml, VisitorsInputWindow.xaml, MainWindow.Navigate | P2 sidebar Tag vs actual page | dialog IsDefault/IsCancel/Owner/MaxLength confirmed |

### Findings

Fixed:

- **P2 - `MainWindow.xaml.cs:135` / `INavigationService.cs:37`** - `NavigateTo` returned void after `INavigationGuard.ConfirmLeave()` cancelled leave, and `MainWindow.Navigate` still called `SetActiveNav`. Sidebar Tag pointed at the destination while Mark Attendance stayed on screen. `NavigateTo` now returns bool; `SetActiveNav` runs only on success.

Dismissed:

- Natural-key pull PK overwrite and member-push tracker cleanup: already fixed in `52fed9a` (`SyncService.cs:610` keeps `localAttendance.Id`; `PushMembers` catch at `SyncService.cs:319` clears the online tracker).
- Member-pull conflict handling remains out of scope per plan E2.
- PDF Church Attendance Summary omits audit columns by design (grid/Excel only). `ToExcelText` prefixes `= + - @` tab CR (`ReportsPage.xaml.cs:767-768`).
- `CurrentUserService` is a singleton and resolves `UserManager` inside `CreateScope()` (`CurrentUserService.cs:42-43`).
- Duplicate-phone `MessageBox.Show` in `PullMembers` (`SyncService.cs:532`) dates to `446c5c9`, not introduced here. Out of scope.
- Unique `(MemberId, ServiceDate, ServiceType)` index still backs absentee counts.

Open:

- **P2 Medium - `ReportsPage.xaml.cs:666-688`** - Print uses the current date pickers with whatever is already in `ReportDataGrid`. Changing dates after Generate without regenerating can print a mismatched range. Recorded only.
- **P3** - no automated WPF or two-database sync tests.
- **P3** - `PullMembers` still loads every online member (`SyncService.cs:477-479`).
- **P3** - absentee `FullName` concatenates `FirstName OtherNames LastName` (`ReportsPage.xaml.cs:634`), which leaves a double space when OtherNames is empty.

### Gates

| Gate | State | Evidence |
| --- | --- | --- |
| Build | PASS | `dotnet build AccraRoadAttendance.sln -c Release --nologo` → `Build succeeded. 0 Warning(s) 0 Error(s)` |
| Lint | N/A | `accraroad-verify`: no lint script or benchmark harness |
| Test | PASS | `dotnet test AccraRoadAttendance.Tests/AccraRoadAttendance.Tests.csproj -c Release --nologo` → Passed 13, failed 0, skipped 0 |
| Performance | N/A | Classification B (roll load/save, reports, full member pull). No benchmark harness in repo |

### Teardown

- No `.cursor/ralph/` directory. No sentinel files created.
- No stash/reset.

### Residual notes

Status: COMPLETE WITH NOTES. Build and test PASS; no open P0/P1. Sidebar nav highlight now stays on Mark Attendance when leave is cancelled. WPF screens were not clicked through. Migrations are generated but not applied to local/online databases.

## Iteration 9 - RALPH review of unpushed commits 7af6428..609f65e on RuntimeUpgrade

Snapshot before review:

```
On branch RuntimeUpgrade
Your branch is ahead of 'origin/RuntimeUpgrade' by 5 commits.
nothing to commit, working tree clean
```

```
609f65e Fix sidebar nav highlight after cancelled attendance leave
52fed9a Fix sync natural-key pull and member push tracker cleanup after RALPH review
fda4638 Fix sync member flag and loading input state after RALPH review
c22d803 Fix visitors theme trimming and stale report grid after RALPH review
7af6428 Implement attendance improvement plan with default-Absent roll and review fixes
37 files changed, 4758 insertions(+), 751 deletions(-)
```

### Discovery

- Repo root: `C:\Users\helmu\Documents\My projects\AccraRoadAttendance`
- Branch: `RuntimeUpgrade` at `609f65e`, ahead of `origin/RuntimeUpgrade` by 5
- Slice: unpushed range `origin/RuntimeUpgrade..HEAD`
- Build: `dotnet build AccraRoadAttendance.sln -c Release --nologo`
- Test: `dotnet test AccraRoadAttendance.Tests/AccraRoadAttendance.Tests.csproj -c Release --nologo`
- Lint/benchmark: none (`accraroad-verify`)
- Commit authorization: granted by this prompt

### Pass ledger

| Pass | State | Tools | Findings | Dismissals |
| --- | --- | --- | --- | --- |
| 1 Bugs | done | git status/log/diff, Read ReportsPage PrintToPdf/GenerateReport, MainWindow.Navigate, INavigationService, AttendanceService | P2 Medium print uses live pickers (open from iter 8) | nav highlight already fixed in 609f65e |
| 2 Edges | done | Read GenerateReport early-return/clear path, absentee empty list | print snapshot also covers failed generate | load-failure and missing-member paths unchanged |
| 3 Security | done | grep Password= in cs/json/yml/pubxml; Read ToExcelText | none in slice | no Password= in those globs; Excel prefix still at ToExcelText |
| 4 Senior | done | build, test, Read ReportGenerator PDF tables | this fix is class C; slice overall B, no harness | PDF summary still omits audit columns by design |
| 5 UI | done | Read ReportsPage print/export/type-change | print headers now match generated grid | dialog defaults from iter 8 still in place |

### Findings

Fixed:

- **P2 Medium - `ReportsPage.xaml.cs:682`** (was 666-688 in iter 8) - Print read `_startDatePicker`/`_endDatePicker` live while the grid kept the last generated rows, so changing dates after Generate printed a mismatched range. Generate now snapshots type + start + end; Print uses that snapshot; type change and failed generate clear it.

Dismissed:

- Sidebar `SetActiveNav` after cancelled leave: already fixed (`MainWindow.xaml.cs:135`, `INavigationService.cs:37`).
- Member-pull conflict handling remains out of scope per plan E2.
- PDF Church Attendance Summary omits audit emails by design.
- `ToExcelText` still prefixes formula-like values.

Open:

- **P3** - no automated WPF or two-database sync tests.
- **P3** - `PullMembers` loads every online member (`SyncService.cs:477-479`).
- **P3** - absentee `FullName` can contain a double space when OtherNames is empty (`ReportsPage.xaml.cs:634` area; concatenation unchanged).

### Gates

| Gate | State | Evidence |
| --- | --- | --- |
| Build | PASS | `dotnet build AccraRoadAttendance.sln -c Release --nologo` → 0 Warning(s) 0 Error(s) |
| Lint | N/A | no lint script |
| Test | PASS | `dotnet test ... -c Release --nologo` → 13 passed, 0 failed |
| Performance | N/A | This change stores three fields (C). Slice overall B; no harness |

### Teardown

- No `.cursor/ralph/` directory. Scratch commit message removed after commit.
- No stash/reset.

### Residual notes

Status: COMPLETE WITH NOTES. Build and test PASS; no open P0/P1. Print/PDF range now matches the generated grid. WPF screens were not clicked through. Migrations are generated but not applied to local/online databases.

## Iteration 10 - RALPH review of unpushed commits 7af6428..e8bd356 on RuntimeUpgrade

Snapshot before review:

```
On branch RuntimeUpgrade
Your branch is ahead of 'origin/RuntimeUpgrade' by 6 commits.
nothing to commit, working tree clean
```

```
e8bd356 Fix report PDF dates to match the generated grid
609f65e Fix sidebar nav highlight after cancelled attendance leave
52fed9a Fix sync natural-key pull and member push tracker cleanup after RALPH review
fda4638 Fix sync member flag and loading input state after RALPH review
c22d803 Fix visitors theme trimming and stale report grid after RALPH review
7af6428 Implement attendance improvement plan with default-Absent roll and review fixes
37 files changed, 4856 insertions(+), 767 deletions(-)
```

### Discovery

- Repo root: `C:\Users\helmu\Documents\My projects\AccraRoadAttendance`
- Branch: `RuntimeUpgrade` at `e8bd356`, ahead of `origin/RuntimeUpgrade` by 6
- Slice: unpushed range `origin/RuntimeUpgrade..HEAD`
- Build: `dotnet build AccraRoadAttendance.sln -c Release --nologo`
- Test: `dotnet test AccraRoadAttendance.Tests/AccraRoadAttendance.Tests.csproj -c Release --nologo`
- Lint/benchmark: none (`accraroad-verify`)
- Commit authorization: granted by this prompt
- No product code change this iteration

### Pass ledger

| Pass | State | Tools | Findings | Dismissals |
| --- | --- | --- | --- | --- |
| 1 Bugs | done | git status/log/diff, Read ReportsPage generate/print, PullAttendances, MainWindow.Navigate | no new P0/P1/P2 | snapshot at ReportsPage.xaml.cs:672-674 matches grid; nav bool at MainWindow.xaml.cs:135 |
| 2 Edges | done | Read unique index, PullAttendances SingleOrDefault, empty absentee break | none new | IX_Attendances_MemberId_ServiceDate_ServiceType is unique with MemberId filter (snapshot line 77-79), so Id-or-natural-key cannot match two rows |
| 3 Security | done | Read ToExcelText path, PullMembers full scan | no new secrets | Excel prefix unchanged; no Password= added in this pass |
| 4 Senior | done | csproj (no TreatWarningsAsErrors), build 0 warnings, test | classification B, no harness | audit migrations unchanged; CI test command unchanged |
| 5 UI | done | Read PrintToPdf snapshot guard and Navigate SetActiveNav | none new | print refuses when snapshot or grid is missing (ReportsPage.xaml.cs:685-691) |

### Findings

Fixed: none. No new in-scope defect met the autonomy bar.

Dismissed:

- Print/date mismatch: closed in `e8bd356`. Print uses `_generatedStartDate` / `_generatedEndDate` / `_generatedReportType` (`ReportsPage.xaml.cs:685-712`).
- Sidebar highlight: closed in `609f65e` (`MainWindow.xaml.cs:135`).
- `PullAttendances` `SingleOrDefault` on Id OR natural key cannot return two rows while `IX_Attendances_MemberId_ServiceDate_ServiceType` is unique (`AttendanceDbContextModelSnapshot.cs:77-79`).
- Member-pull conflict handling remains out of scope per plan E2.

Open (same items as iterations 8 and 9, still unresolved — stop further loops on these):

- **P3** — no automated WPF or two-database sync tests.
- **P3** — `PullMembers` loads every online member (`SyncService.cs:477-479`).
- **P3** — absentee name concatenation leaves a double space when OtherNames is empty (`ReportsPage.xaml.cs:645`).

### Gates

| Gate | State | Evidence |
| --- | --- | --- |
| Build | PASS | `dotnet build AccraRoadAttendance.sln -c Release --nologo` → 0 Warning(s) 0 Error(s) |
| Lint | N/A | no lint script |
| Test | PASS | `dotnet test ... -c Release --no-build --nologo` → 13 passed, 0 failed |
| Performance | N/A | Slice class B (roll, reports, full member pull). No harness |

### Teardown

- No `.cursor/ralph/` directory. No scratch files left.
- No stash/reset. No product files modified.

### Residual notes

Status: COMPLETE WITH NOTES. Loop stopped on the repeated P3s (seen in iterations 8, 9, and 10). Build and test PASS. No open P0/P1. WPF screens were not clicked through. Migrations are generated but not applied to local/online databases.

## Iteration 11 - RALPH balanced review of the UI working tree on RuntimeUpgrade

Snapshot before review (`git status --porcelain` and `git diff --stat`):

```
 M AccraRoadAttendance/App.xaml
 M AccraRoadAttendance/App.xaml.cs
 M AccraRoadAttendance/Converters/BooleanToIconConverter.cs
 M AccraRoadAttendance/Models/Member.cs
 M AccraRoadAttendance/Services/SyncService.cs
 M AccraRoadAttendance/Views/Login.xaml
 M AccraRoadAttendance/Views/Login.xaml.cs
 M AccraRoadAttendance/Views/LogoSplashWindow.xaml
 M AccraRoadAttendance/Views/MainWindow.xaml
 M AccraRoadAttendance/Views/MainWindow.xaml.cs
 M AccraRoadAttendance/Views/Pages/Attendance/MarkAttendance.xaml
 M AccraRoadAttendance/Views/Pages/Attendance/MarkAttendance.xaml.cs
 M AccraRoadAttendance/Views/Pages/Attendance/VisitorsInputWindow.xaml
 M AccraRoadAttendance/Views/Pages/Attendance/VisitorsInputWindow.xaml.cs
 M AccraRoadAttendance/Views/Pages/Dashboard/Dashboard.xaml
 M AccraRoadAttendance/Views/Pages/Dashboard/Dashboard.xaml.cs
 M AccraRoadAttendance/Views/Pages/Members/AddMembers.xaml
 M AccraRoadAttendance/Views/Pages/Members/AddMembers.xaml.cs
 M AccraRoadAttendance/Views/Pages/Members/EditMembers.xaml
 M AccraRoadAttendance/Views/Pages/Members/EditMembers.xaml.cs
 M AccraRoadAttendance/Views/Pages/Members/ImportMembersWindow.xaml
 M AccraRoadAttendance/Views/Pages/Members/ImportMembersWindow.xaml.cs
 M AccraRoadAttendance/Views/Pages/Members/MemberDetails.xaml
 M AccraRoadAttendance/Views/Pages/Members/MemberDetails.xaml.cs
 M AccraRoadAttendance/Views/Pages/Members/Members.xaml
 M AccraRoadAttendance/Views/Pages/Members/Members.xaml.cs
 M AccraRoadAttendance/Views/Pages/Reports/ReportsPage.xaml
 M AccraRoadAttendance/Views/Pages/Reports/ReportsPage.xaml.cs
 M AccraRoadAttendance/Views/Pages/Users/UsersManagement.xaml
 M AccraRoadAttendance/Views/Pages/Users/UsersManagement.xaml.cs
 M AccraRoadAttendance/Views/SplashScreen.xaml
 M AccraRoadAttendance/Views/SplashScreen.xaml.cs
?? AccraRoadAttendance/Controls/
?? AccraRoadAttendance/Converters/AvatarColorIndexToBrushConverter.cs
?? AccraRoadAttendance/Converters/StringToVisibilityConverter.cs
?? AccraRoadAttendance/Services/AppSettingsStore.cs
?? AccraRoadAttendance/Services/DialogService.cs
?? AccraRoadAttendance/Services/ThemeService.cs
?? AccraRoadAttendance/Themes/
?? AccraRoadAttendance/Views/Dev/
?? AccraRoadAttendance/Views/Dialogs/
?? UI_UX_IMPLEMENTATION_PLAN.md
```

```
32 files changed, 5755 insertions(+), 5772 deletions(-)
```

Branch `RuntimeUpgrade`, up to date with `origin/RuntimeUpgrade`, HEAD `dfcb055`.

### Discovery

- Repo root: `C:\Users\helmu\Documents\My projects\AccraRoadAttendance`
- Slice: uncommitted UI theme and screen restyle, plus sync content-match and member avatar fields
- Build: `dotnet build AccraRoadAttendance.sln -c Release --nologo`
- Test: `dotnet test AccraRoadAttendance.Tests/AccraRoadAttendance.Tests.csproj -c Release --nologo`
- Lint and benchmark: none (`accraroad-verify`)
- Runtime: Windows. LocalDB was not required for the gallery smoke check. No browser (WPF).
- Commit authorization: granted by this prompt

### Pass ledger

| Pass | State | Tools | Findings | Dismissals |
| --- | --- | --- | --- | --- |
| 1 Bugs | done | Read new services, git diff App/Sync/Member, Read MarkAttendance, ThemeGallery.xaml | gallery preview ctor loaded a roll with null services | sync content-match fields cover Attendance and ChurchAttendanceSummary; ChangeTracker.Clear in that branch does not drop a pending online save |
| 2 Edges | done | Read VisitorsInputWindow save/Escape, WPF Window.DialogResult and Button.OnClick source | Escape could set DialogResult after the cancel button already closed the dialog | blank visitors/children parse as 0; negative values fail IDataErrorInfo |
| 3 Security | done | Read security skill, grep ex.Message and IsInRole | attendance dialogs and the empty state showed ex.Message; user mutations had no handler role check | resource scan found no missing app keys; duplicate-phone sync no longer puts the phone in a MessageBox |
| 4 Senior | done | Read performance skill, build, test | classification B for dashboard/sync reads; no harness, so perf gate N/A | Excel export still prefixes formula-like cells (`ReportsPage.xaml.cs` ToExcelText) |
| 5 UI | done | StaticResource key cross-check (144 defined, unresolved names are MaterialDesign only), gallery process smoke | Alt+F4 skipped the exit confirmation the close button already shows | icon-only password and theme buttons set AutomationProperties.Name in the code-behind |

### Findings

Fixed:

- **P1** MarkAttendance gallery constructor (`MarkAttendance.xaml.cs:84-95`). `ThemeGallery.xaml` constructs `<pages:MarkAttendance />`, which uses the parameterless constructor. Setting `SelectedValue` raised `SelectionChanged` and called `LoadRollAsync` on a null `AttendanceService`. Selection is now applied while `_isLoadingAttendance` is true, and load/save/leave return when services are null (`:477`, `:698`, `:794`, `:1061`). Evidence: `--ui-gallery` stayed alive 6 seconds and `%LocalAppData%\AccraRoadAttendance\crash.log` length stayed 19804.
- **P2** Raw exception text on attendance (`MarkAttendance.xaml.cs:745`, `:1130`, `:1201`). The new empty state assigned `_loadError = ex.Message`, and the save dialogs showed `ex.Message`. Staff now get a short message. `Debug.WriteLine` keeps the detail off screen.
- **P2** Escape on the save dialog (`VisitorsInputWindow.xaml.cs:260-269`). The cancel button is `IsCancel="True"` (`VisitorsInputWindow.xaml` around the save footer) and `Window_KeyDown` also set `DialogResult`. WPF `Window.DialogResult` throws `InvalidOperationException` when set after `_showingAsDialog` is false (dotnet/wpf Window.cs setter). The handler now marks Escape handled and sets `DialogResult` only while it is still null.
- **P2** User administration handlers (`UsersManagement.xaml.cs:61-75`, called at `:199`, `:310`, `:404`, and load at `:75`). `MainWindow` hid the nav button, and the security skill requires `IsInRole("Admin")` in the handler. Create, role change, delete, and load now check the session.
- **P2** Exit confirmation (`MainWindow.xaml.cs:79-99`). The Exit button already confirms. Alt+F4 only checked unsaved attendance. Closing now asks the same question unless Exit or Sign out already set `_allowClose`.

Dismissed:

- `BooleanToIconConverter` now returns Eye for true (`BooleanToIconConverter.cs`). Nothing references it; password icons are set in `Login.xaml.cs` and `UsersManagement.xaml.cs`.
- App StaticResource names resolve. A scan of `*.xaml` found 144 `x:Key` values. The only unresolved `{StaticResource}` names are MaterialDesign theme keys supplied by `BundledTheme`.
- Sync "already matches" (`SyncService.cs` `AttendanceContentMatches` / `SummaryContentMatches`) compares the data fields on `Attendance` and `ChurchAttendanceSummary`. Timestamps and sync flags stay with the caller. Previous loop iterations already `SaveChanges` before the next row, so `ChangeTracker.Clear` does not drop an unsaved online insert.
- Report Excel uses the generated snapshot when it is set, and `ClearGeneratedReport` clears the grid and the snapshot together (`ReportsPage.xaml.cs`). `ToExcelText` still prefixes `=`, `+`, `-`, `@`, tab, and CR.
- `DialogService.ConfirmAsync` calls `ShowDialog` before returning a completed task, so `GetResult` on the UI thread does not wait on a posted continuation.

Open:

- **P3** No automated WPF or two-database sync tests. Repeated from iterations 8-10.
- **P3** `PullMembers` still loads every online member (`SyncService.cs:510-512`). Repeated.
- **P3** `Member.FullName` is `$"{FirstName} {OtherNames} {LastName}".Trim()` (`Member.cs`). An empty OtherNames leaves a double space. The slice did not change that expression. Repeated.
- **P3** `SaveRole_Click` removes every role, then adds the new one (`UsersManagement.xaml.cs:352`). If the add fails, the account can be left with no role. Present on HEAD before this slice (`git show HEAD` had the same `RemoveFromRolesAsync` then `AddToRoleAsync`). Not introduced here.
- **P3** `MarkAttendance` preview constructor still writes `att-layout.txt` when `ATT_DEBUG_LAYOUT=1` (`MarkAttendance.xaml.cs:80`). Env-gated diagnostic.
- **P3** Several new date strings use `d MMM yyyy` rather than `dd/MM/yyyy` (dashboard and attendance captions). Offering on the attendance page is still a `₵` prefix with invariant `N2`; the dashboard uses `en-GH`.

Out of scope:

- `EditMembers.xaml.cs` `LogInformation` calls pass the picture path or member id as the message template. The diff only reindented the existing calls.
- `UI_UX_IMPLEMENTATION_PLAN.md` still says "Proposed (not started)". Left untracked so the commit does not record that status.

### Gates

| Gate | State | Evidence |
| --- | --- | --- |
| Build | PASS | `dotnet build AccraRoadAttendance.sln -c Release --nologo` → 0 Warning(s), 0 Error(s), after the fixes |
| Lint | N/A | repo defines no lint script |
| Test | PASS | `dotnet test AccraRoadAttendance.Tests/AccraRoadAttendance.Tests.csproj -c Release --nologo --no-build` → Passed 13, Failed 0 |
| Performance | N/A | Classification B (dashboard absentee query and full member pull). No benchmark harness |

### Teardown

- No `.cursor/ralph/` directory was created. No sentinel files.
- Scratch commit message, if written under Temp, is removed after the commit.
- `UI_UX_IMPLEMENTATION_PLAN.md` remains untracked on purpose. No stash or reset.

### Residual notes

Status: COMPLETE WITH NOTES. Mandatory gates PASS. No open P0 or P1. The gallery process started and did not append to `crash.log`. Individual screens were not clicked through, and LocalDB was not exercised in this iteration.

## Iteration 12 - RALPH balanced review of unpushed commit a3b5bcb on RuntimeUpgrade

Snapshot before review:

```
a3b5bcb Restyle the app with shared theme tokens and close review defects.
dfcb055 Record RALPH iteration 10 on the unpushed attendance slice
?? UI_UX_IMPLEMENTATION_PLAN.md
```

Branch `RuntimeUpgrade` at `a3b5bcb`, ahead of `origin/RuntimeUpgrade` by 1. Slice: 55 files changed, 8762 insertions(+), 5776 deletions(-).

### Discovery

- Repo root: `C:\Users\helmu\Documents\My projects\AccraRoadAttendance`
- Slice: single unpushed commit `a3b5bcb` (theme restyle, dialogs, converters, sync content-match, screen rewrites)
- Build: `dotnet build AccraRoadAttendance.sln -c Release --nologo`
- Test: `dotnet test AccraRoadAttendance.Tests/AccraRoadAttendance.Tests.csproj -c Release --nologo`
- Lint and benchmark: none defined in repo (`accraroad-verify`)
- Runtime: Windows, .NET SDK 11.0.101; `--ui-gallery` process smoke
- Commit authorization: granted by this prompt
- Pre-existing `UI_UX_IMPLEMENTATION_PLAN.md` left untracked and untouched

### Pass ledger

| Pass | State | Tools | Findings | Dismissals |
| --- | --- | --- | --- | --- |
| 1 Bugs | done | git show a3b5bcb, Read MarkAttendance/SyncService/MainWindow/ThemeService/ReportsPage | stale theme/status in `LoadAttendanceAsync` early return (`MarkAttendance.xaml.cs:707-722`) | Sync `ChangeTracker.Clear` follows per-row `SaveChanges` (`SyncService.cs:350-470`); exit/logout set `_allowClose` before closing (`MainWindow.xaml.cs:230-300`) |
| 2 Edges | done | Read LoadAttendanceAsync catch vs early return, VisitorsInputWindow validation, Dashboard rows, pagination | same early-return gap: catch branch resets `ServiceThemeTextBox`, `_cleanSaveStatusText`, and calls `UpdateSaveStatusIndicator` (`:741-747`), early return did not | blank/negative visitor counts guarded by `IDataErrorInfo`; page clamping keeps `CurrentPage` valid; "1 day ago" for `days == 0` is wording only (P4) |
| 3 Security | done | grep `IsInRole`, `ex.Message`, `MessageBox.Show`, crash handler, Excel export helpers | none new | user mutations check `IsInRole("Admin")` (`UsersManagement.xaml.cs:61-75`); dialogs show generic errors; crash log stays in `%LocalAppData%`; `ToExcelText` still prefixes formula starters |
| 4 Senior | done | csproj, build, test, performance skill, token key parity check | classification B, no harness | 0 warnings build; 13/13 tests; 46 matching token keys in Light/Dark, all referenced via `DynamicResource` |
| 5 UI | done | XAML static checks (hex colors, FontSize, AutomationProperties), `--ui-gallery` process smoke | none new beyond fixed finding | no hex colors in `Views/*.xaml`; gallery alive after 5s, title "Theme gallery - design system check", `crash.log` stayed 19804 bytes |

### Findings

Fixed:

- **P2** Stale theme and save status after clearing the service pickers (`MarkAttendance.xaml.cs:707-722`). The `a3b5bcb` early return cleared `attendanceRecords` and counters but left `ServiceThemeTextBox.Text` and `_cleanSaveStatusText` from the previous service, and did not refresh `SaveStatusText`. The catch branch already reset all three (`:741-747`). The early return now clears `ServiceThemeTextBox`, resets `_cleanSaveStatusText` to `"Not saved yet"`, and calls `UpdateSaveStatusIndicator()`. Evidence: `git show a3b5bcb` hunk; `dotnet build` 0 warnings/0 errors after fix; `dotnet test --no-build` 13 passed. Commit `d60e664`.

Dismissed:

- `Dashboard.xaml.cs` `AbsentMemberRow` renders `"1 day ago"` when `days <= 1` including `0` (attended today). Cosmetic wording only; P4, recorded not fixed.
- `UsersManagement.xaml.cs` `SaveRole_Click` removes existing roles before adding the new one (`:352` area). Same code existed on `dfcb055`; P3 pre-existing, not introduced by this slice.
- `SyncService.cs` "already matches" branch clears the change tracker. Every push row already calls `SaveChanges` then `ChangeTracker.Clear` before advancing, so no pending online change is lost.
- `ThemeService.cs` token dictionary swap. The merged dictionary with a source name starting `Tokens.` is replaced in place; Light and Dark both define the same 46 keys and only `DynamicResource` is used for app tokens.
- `ReportsPage.xaml.cs` export and print. Export uses the generated snapshot and `ToExcelText`; print refuses when the snapshot or grid is missing.

Open (repeated P3s, unchanged):

- **P3** No automated WPF or two-database sync tests.
- **P3** `PullMembers` loads every online member.
- **P3** `Member.FullName` leaves a double space when `OtherNames` is empty.
- **P3** `SaveRole_Click` remove-then-add ordering.
- **P3** `MarkAttendance` preview constructor writes `att-layout.txt` when `ATT_DEBUG_LAYOUT=1`.
- **P4** Dashboard "1 day ago" wording for `days == 0`.

Out of scope:

- Pre-existing untracked `UI_UX_IMPLEMENTATION_PLAN.md` left untouched.

### Gates

| Gate | State | Evidence |
| --- | --- | --- |
| Build | PASS | `dotnet build AccraRoadAttendance.sln -c Release --nologo` -> 0 Warning(s), 0 Error(s), after the fix |
| Lint | N/A | repo defines no lint script |
| Test | PASS | `dotnet test AccraRoadAttendance.Tests/AccraRoadAttendance.Tests.csproj -c Release --no-build --nologo` -> Passed 13, Failed 0 |
| Performance | N/A | Classification B (dashboard absentee correlated subquery, MarkAttendance full roll load, full member pull on sync). No benchmark harness |

### Teardown

- Removed temp diff extracts under `C:\Users\helmu\AppData\Local\Temp\opencode\ralph\`.
- No `.cursor/ralph/` directory or sentinel files created.
- `UI_UX_IMPLEMENTATION_PLAN.md` remains untracked on purpose. No stash or reset.

### Residual notes

Status: COMPLETE WITH NOTES. Mandatory gates PASS. No open P0 or P1. Fix committed as `d60e664` on `RuntimeUpgrade`, followed by a log commit. Individual screens were not clicked through and LocalDB was not exercised; the gallery process stayed alive and did not append to `crash.log`.

## Iteration 13 - RALPH balanced review of the uncommitted import/draft/visitor slice on RuntimeUpgrade

Snapshot before review (`git status --porcelain` / `git diff --stat`, bundled git `C:\Users\helmu\AppData\Local\grok\git\2.55.0.windows.5\cmd\git.exe` because `git` is not on PATH):

```
On branch RuntimeUpgrade
Your branch is ahead of 'origin/RuntimeUpgrade' by 3 commits.
40 files changed, 4534 insertions(+), 1253 deletions(-)
plus untracked tests, migrations, visitor/import windows, models, and two plan markdown files.
HEAD 469fcd3
```

### Discovery

- Repo root: `C:\Users\helmu\Documents\My projects\AccraRoadAttendance`
- Branch: `RuntimeUpgrade`
- Slice: working tree (import staging, local attendance drafts, service visitors, sync, splash skip, role-update service, dashboard absentee PDF)
- Projects: `AccraRoadAttendance`, `AccraRoadAttendance.Tests`
- Build: `dotnet build AccraRoadAttendance.sln -c Release --nologo` (README.md:595). SDK `11.0.101`
- Test: `dotnet test AccraRoadAttendance.Tests/AccraRoadAttendance.Tests.csproj -c Release --nologo`
- Lint/benchmark: none (`README.md:601`)
- Runtime: Windows. LocalDB and the WPF screens were not launched. No browser.
- Commit authorization: granted by this prompt

### Pass ledger

| Pass | State | Tools | Findings | Dismissals |
| --- | --- | --- | --- | --- |
| 1 Bugs | done | Read AttendanceService, SyncService, MemberImportStagingService, MarkAttendance, VisitorRecordsWindow | P1 context race; P2 failed import leaves Added rows; P2 failed visitor load zeros the count | staging pull is newest-LastModified-wins per IMPORT plan lines 189-191 |
| 2 Edges | done | Read SaveDraft/SaveVisitor/ValidateRecord, tests | same three defects cover the overlap and failure paths | blank phone is intentional (`MemberImportStagingTests.cs:97`) |
| 3 Security | done | grep Password=/OnlineConnection/ex.Message; Read appsettings.json:15 | P1 dark-theme pack URI not a Resource | OnlineConnection is `""`; dialogs do not show ex.Message |
| 4 Senior | done | csproj, ef has-pending-model-changes, build, test | classification B, no harness | both contexts report no model drift |
| 5 UI | done | Read new windows; grep AutomationProperties in Attendance and Members xaml | none new | close/resolve/discard icon buttons set AutomationProperties.Name |

### Findings

Fixed:

- **P1 - `AttendanceService.cs:117` / `MarkAttendance.xaml.cs:687`** - draft auto-save calls `SaveDraftAsync` on a thread-pool thread while the UI thread can still call `LoadRollAsync` / `GetVisitorsAsync` on the same scoped `DbContext` (date pickers stayed enabled during `_isSavingDraft`, and `ShowDialog` pumps the dispatcher so the auto-save timer can fire beside the visitor list). Reads now take `_writeGate`. Pickers disable while a draft save is in flight (`MarkAttendance.xaml.cs:927`). The save continuation does not paint draft status onto a different loaded service. The visitor dialog stops the auto-save timer until it returns.
- **P2 - `MemberImportStagingService.cs:141`** - a failed `SaveChanges` detached new members but left new staging rows `Added` on the Members page context. The retry path inserts those rows again. New staging rows are detached with the members and pending rows.
- **P2 - `VisitorRecordsWindow.xaml.cs:61` / `MarkAttendance.xaml.cs:1400`** - a failed visitor load left `HasVisitorRecords` true and `ActiveVisitorCount` at 0, so closing the window replaced the on-screen count with 0 and could draft-save that 0. The count is applied only after `VisitorsLoaded`.
- **P1 - `AccraRoadAttendance.csproj:62`** - `Tokens.Dark.xaml:89` references `CLogocWhite.png`, which was untracked and not a WPF Resource. Dark theme load would fail to resolve the pack URI. The file is now a `Resource`. Build succeeded after the include.

Dismissed:

- Import phone is optional when blank. `ValidateRecord_AllowsBlankPhoneAndRelaxedConditionalFields` (`MemberImportStagingTests.cs:97`) and `Member.PhoneNumber` is nullable (`Member.cs:61`). The untracked plan still says phone is required; that document was not committed.
- `PullImportStaging` overwrites a local row when the online `LastModified` is newer, including an unsynced local edit. The import plan (lines 189-191) specifies newest-`LastModified`-wins. Visitors keep the unsynced local row (`SyncService.cs` `PullVisitors`). Not changed.
- `PushImportStaging` copies local `SyncStatus` (false) onto the online row. Pull sets `SyncStatus = true` on the local copy and selects by `LastModified`, not online `SyncStatus`. P3 consistency only.
- Absent-14 PDF columns sum to 19.0cm, matching the existing footer table (`ReportGenerator.cs` `footTable` 14cm+5cm) inside the 1cm page margins.
- `MainWindow` `StructureToPtr(..., true)` writes a blittable `MinMaxInfo`. No nested native allocations. Not changed.
- Excel issues template writes xlsx string cells, not CSV. Formula prefixing would be re-imported as part of the name. Not changed.
- `Member.FullName` already skips empty parts (`Member.cs:25-29`). The old double-space note does not apply to this expression.

Open:

- **P3** - no two-database SQL Server sync test and no clicked-through WPF pass. SQLite sync tests and WPF view-load tests ran (89 passed).
- **P3** - `PullImportStaging` does not keep an older unsynced local edit the way visitors do. Designed last-write-wins. Repeated as a residual, not a new defect to keep fixing.
- **P3** - online `SyncStatus` on pushed import issues stays false.
- Migrations are generated (`dotnet ef migrations has-pending-model-changes` clean for both contexts) but not applied to local/online databases. Apply the online `AddMemberImportStaging` and `AddServiceVisitors` migrations before users sync.

Out of scope / not committed:

- `UI_UX_IMPLEMENTATION_PLAN.md` left untracked, same as iteration 12.
- `IMPORT_STAGING_IMPLEMENTATION_PLAN.md` left untracked because its required-phone section contradicts the tested blank-phone rule.

### Gates

| Gate | State | Evidence |
| --- | --- | --- |
| Build | PASS | `dotnet build AccraRoadAttendance.sln -c Release --nologo` → 0 Warning(s), 0 Error(s), after the fixes |
| Lint | N/A | `README.md:601` no lint script. No `.editorconfig` |
| Test | PASS | `dotnet test AccraRoadAttendance.Tests\AccraRoadAttendance.Tests.csproj -c Release --no-build --nologo` → Passed 89, Failed 0, Skipped 0 |
| Performance | N/A | Classification B (roll load, full member pull, import save). No benchmark harness (`README.md:601`) |

Additional: `dotnet ef migrations has-pending-model-changes --configuration Release --no-build` for `AttendanceDbContext` and `OnlineAttendanceDbContext` both reported "No changes have been made to the model since the last migration."

### Teardown

- No `.cursor/ralph/` directory. No sentinel or temp review files created.
- No stash or reset. `IMPORT_STAGING_IMPLEMENTATION_PLAN.md` and `UI_UX_IMPLEMENTATION_PLAN.md` remain untracked on purpose.

### Residual notes

Status: COMPLETE WITH NOTES. Mandatory gates PASS. No open P0 or P1. Product commit `f67de75`. WPF screens were not clicked through. LocalDB was not exercised. Apply the new online migrations before syncing import issues or visitors.

## Iteration 14 - RALPH balanced review of origin/RuntimeUpgrade..HEAD (4 commits) on RuntimeUpgrade

Snapshot before review (`git status --porcelain`, bundled git `C:\Users\helmu\AppData\Local\grok\git\2.55.0.windows.5\cmd\git.exe` because `git` is not on PATH):

```
## RuntimeUpgrade...origin/RuntimeUpgrade [ahead 4]
 M REVIEW_LOG.md
?? IMPORT_STAGING_IMPLEMENTATION_PLAN.md
?? UI_UX_IMPLEMENTATION_PLAN.md
```

Branch `RuntimeUpgrade` ahead of `origin/RuntimeUpgrade` by 4 commits: `f67de75`, `469fcd3`, `d60e664`, `a3b5bcb`. Range diff: 101 files changed, 23204 insertions(+), 6764 deletions(-). Pre-fix build was already up to date (0 warnings, 0 errors); baseline tests 89 passed.

### Discovery

- Repo root: `C:\Users\helmu\Documents\My projects\AccraRoadAttendance`
- Branch: `RuntimeUpgrade`
- Slice: full unpushed range (theme tokens/dialogs, attendance drafts, member import staging, service visitors, sync changes, reports/dashboard)
- Projects: `AccraRoadAttendance`, `AccraRoadAttendance.Tests`
- Build: `dotnet build AccraRoadAttendance.sln -c Release --nologo` (`README.md:595`), SDK `11.0.101`
- Test: `dotnet test AccraRoadAttendance.Tests\AccraRoadAttendance.Tests.csproj -c Release --no-build --nologo`
- Lint/benchmark: none (`README.md:601`)
- Runtime: Windows. LocalDB and the WPF screens were not clicked through. No browser. Scratch diff files under `$env:TEMP` were used for reading and removed in teardown.

### Pass ledger

| Pass | State | Tools | Findings | Dismissals |
| --- | --- | --- | --- | --- |
| 1 Bugs | done | Read AttendanceService, SyncService, MemberImportService, MemberImportStagingService, MarkAttendance, Visitor windows, Members, Dashboard, UsersManagement, Login, SplashScreen, MainWindow, App, ReportGenerator | P2 offering locale mismatch `VisitorsInputWindow.xaml.cs:115`; P3 clear-filters state `Members.xaml.cs:275`; P3 unauthenticated MainWindow close `MainWindow.xaml.cs:208` | visitor sync conflict loop `SyncService.cs:328`/`:813`; import plan phone rule `MemberImportStagingTests.cs:97` |
| 2 Edges | done | PowerShell de-DE `decimal.Parse` probe; Read VisitorsInputWindow/Xaml, WpfViewTests | P2 confirmed: de-DE parses prefilled `120.5` as `1205` | empty/all-deleted visitors and failed visitor load covered by existing tests; draft consume atomic |
| 3 Security | done | Read App.xaml.cs dialogs, UsersManagement, MemberImportService, SyncService; grep Password/ex.Message | none new | error dialogs show generic text; admin checks at `UsersManagement.xaml.cs:64`; no SQL concatenation added |
| 4 Senior | done | ef has-pending-model-changes both contexts; Read migrations; build/test | classification B, no harness; no model drift | `StructureToPtr(..., true)` blittable (`MainWindow.xaml.cs:122`); xlsx string cells (`MemberImportService.cs:309-313`); PDF widths 19cm (`ReportGenerator.cs:709-713`) |
| 5 UI | done | Read theme/dialog XAML, VisitorsInputWindow, Members; WPF view tests | same P2 (round-trip), P3 `Members.xaml.cs:275`, P3 `MainWindow.xaml.cs:208` | Theme tokens light/dark 49 keys each matched (`Compare-Object`); close/resolve icon buttons have AutomationProperties.Name |

### Findings

Fixed (product commit `9337966`):

- **P2 - `VisitorsInputWindow.xaml.cs:115`** - `var formatted = value.ToString("0.##", CultureInfo.InvariantCulture);` formatted the pre-filled offering with `InvariantCulture`, while validation and `SaveButton_Click` parse with `CurrentCulture` (`VisitorsInputWindow.xaml.cs:207`: `decimal.TryParse(text.Trim(), NumberStyles.Currency, CultureInfo.CurrentCulture, ...)` and `VisitorsInputWindow.xaml.cs:265`). Runtime evidence with PowerShell 5 on `de-DE`: `120.5 => 1205`, `120.50 => 12050`, `120,50 => 120.50`. Saving attendance prefilled with 120.50 would persist 1205 (or 12050). The setter now formats with `CultureInfo.CurrentCulture`, and the initial `_offeringText` is `"0"` (`VisitorsInputWindow.xaml.cs:19`). Regression test `WpfViewTests.cs:159` (`VisitorsInputWindow_PrefilledOfferingRoundTripsUnderCommaDecimalCulture`) sets de-DE, assigns `OfferingAmount = 120.50m`, and asserts `OfferingText == "120,5"`, no validation error, and parse back to 120.50.

Dismissed / carried residuals:

- Import phone is still optional when blank (`MemberImportStagingTests.cs:97`; `Member.cs:61` `public string? PhoneNumber { get; set; }`). The untracked plan's required-phone rule was not committed.
- `PullImportStaging` keeps newest-`LastModified`-wins (`SyncService.cs:733`: `if (localRow != null && localRow.LastModified >= onlineRow.LastModified) continue;`), per the import plan lines 189-191. `PullVisitors` keeps the unsynced local visitor and logs a conflict (`SyncService.cs:813-817`).
- `PushImportStaging` pushes `SyncStatus = false` online (`SyncService.cs:270-286`), P3 consistency only; pull selects by `LastModified`, not online `SyncStatus`.
- Absent-14 PDF column widths sum to 19.0cm (`ReportGenerator.cs:709-713`), matching existing 1cm-margin letterhead layout. Style only.
- `MainWindow.StructureToPtr(mmi, lParam, true)` (`MainWindow.xaml.cs:122`) writes a blittable struct; no nested native allocations.
- Excel issues template writes string cells (`MemberImportService.cs:309-313`); formula prefixing would be re-imported as part of the name.
- `Member.FullName` trims empty parts via `string.Join` (`Member.cs:25-29`); no double-space defect.
- `PullMembers` overwrites newer online over local unsynced member without conflict handling (`SyncService.cs:655-669`); previously documented out of scope per import plan E2.

Open:

- **P3 - `Members.xaml.cs:275`** - `var filtered = !string.IsNullOrWhiteSpace(_searchQuery) || _statusFilter != "Active" || sourceMembers.Count > 0;` is always true inside the non-empty-directory branch, so "Clear filters" is shown even with no active filter, and the all-inactive empty state uses the "No members match your search" copy. UI-only; recorded, not changed.
- **P3 - `MainWindow.xaml.cs:208`** - unauthenticated `OnLoaded` does `login.Show(); Close();` while `_allowClose` is false, so `MainWindow_Closing` would show the exit confirmation and cancelling would leave an empty main window. Not reachable in the normal flow (`SplashScreen.xaml.cs:141-146`, `Login.xaml.cs:134-136`); defensive path only.
- **P3 - `SyncService.cs:328` / `SyncService.cs:813`** - a local unsynced visitor older than the online row is skipped by push and kept by pull with `LogConflict`; the conflict repeats on every sync and local data is never marked synced. Local edits are preserved; recorded as residual.
- **P3** - no two-database SQL Server sync test and no clicked-through WPF pass in this iteration (SQLite sync tests and WPF view tests ran).
- Migrations `AddMemberImportStaging` / `AddAttendanceDrafts` / `AddServiceVisitors` are generated and drift-free but not applied to local/online databases; apply the new online migrations before syncing.
- `VisitorRecordsWindow.xaml.cs:171` offers removing a visitor "removed online on the next sync"; no online delete confirmation needed.

Out of scope / not committed:

- `UI_UX_IMPLEMENTATION_PLAN.md` left untracked, same as iterations 12-13.
- `IMPORT_STAGING_IMPLEMENTATION_PLAN.md` left untracked (required-phone section contradicts tested blank-phone rule).

### Gates

| Gate | State | Evidence |
| --- | --- | --- |
| Build | PASS | `dotnet build AccraRoadAttendance.sln -c Release --nologo` → `Build succeeded.` `0 Warning(s)` `0 Error(s)` `Time Elapsed 00:00:02.95` |
| Lint | N/A | `README.md:601` no lint script; no `.editorconfig` |
| Test | PASS | `dotnet test AccraRoadAttendance.Tests\AccraRoadAttendance.Tests.csproj -c Release --no-build --nologo` → `Passed! - Failed: 0, Passed: 90, Skipped: 0, Total: 90, Duration: 3 s` |
| Performance | N/A | Classification B (dashboard absentee query, full member scan/pull). No benchmark harness (`README.md:601`) |

Additional: `dotnet ef migrations has-pending-model-changes --project AccraRoadAttendance --configuration Release --no-build --context AttendanceDbContext` and `--context OnlineAttendanceDbContext` both output `No changes have been made to the model since the last migration.`

### Teardown

- Removed scratch diff files `$env:TEMP\ralph_diff1.txt`, `ralph_diff2.txt`, `ralph_diff3.txt`, `ralph_ma.txt`, `ralph_members.txt`, `ralph_reportgen.txt`.
- No `.cursor/ralph/` directory or sentinel files were created.
- No stash or reset. `IMPORT_STAGING_IMPLEMENTATION_PLAN.md` and `UI_UX_IMPLEMENTATION_PLAN.md` remain untracked on purpose.
- Final `git status --porcelain` after the log commit: only the two untracked plan files.

### Residual notes

Status: COMPLETE WITH NOTES. Mandatory gates PASS. No open P0 or P1. Product fix committed as `9337966` on `RuntimeUpgrade`, followed by a log commit. WPF screens were not clicked through and LocalDB was not exercised; offering locale behavior tested in WPF view test under de-DE. Apply the new online migrations before syncing import issues or visitors.