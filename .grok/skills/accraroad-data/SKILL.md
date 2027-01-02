---
name: accraroad-data
description: >
  Data and EF Core rules for AccraRoadAttendance. Use when changing the
  database model, migrations, SQL Server queries, LocalDB, member or
  attendance persistence, or local versus online database contexts.
---

# Data

- Runtime database is SQL Server. Local default is LocalDB `AttendanceDb`. Use `UseSqlServer`. The SQLite package is referenced and unused; do not switch providers.
- `AttendanceDbContext` is local. `OnlineAttendanceDbContext` is the sync copy. A model change that exists in both databases needs a migration in both places.
- Local migrations live in `Migrations/AttendanceDb`. Online migrations live in `Migrations`.
- Do not edit an applied migration. Add a new migration and update the matching snapshot.
- On Windows, add migrations with the EF tools against the correct context. Do not run `database drop` or `EnsureDeleted` unless asked.
- Startup applies local migrations. It does not migrate the online database.
- Design-time factories read the same connection strings as the app. Do not hardcode a second connection string in a factory.
- Member and attendance ids are ULID strings generated in the model.
- Attendance is unique per member, service date, and service type.
- `ChurchAttendanceSummary` key is summary date plus service type.
- Member `Email` and `PhoneNumber` unique indexes use `HasFilter` so nulls are allowed more than once.
- Save a blank member email as null.
- Respect snapshot max lengths when writing new save paths. A value longer than the column must be rejected before `SaveChanges`.
- Enum properties configured with string conversion must stay strings: member sex, attendance service type and status, summary service type.
- Writes that should sync set `LastModified` and `SyncStatus = false` on members, and the matching last-modified and sync flag on attendance and summaries.
- `MemberImportStaging` stores unresolved Excel import rows and exists in both `AttendanceDbContext` and `OnlineAttendanceDbContext` with matching local (`Migrations/AttendanceDb`) and online (`Migrations`) migrations. It is synced by `SyncService.PushImportStaging`/`PullImportStaging` alongside members.
- Staging rows use `Status` (Pending/Resolved/Discarded), `LastModified`, and `SyncStatus`. Resolve/discard update the status instead of deleting so online copies do not resurrect the row on the next pull; update writes set `LastModified` and `SyncStatus = false`.
- Deleting a member cascades to attendance. Confirm before delete, and do not add a second hard-delete path.
- Identity tables stay on the local context. Users and roles are not part of the member sync.
