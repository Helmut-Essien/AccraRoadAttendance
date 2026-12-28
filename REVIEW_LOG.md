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
