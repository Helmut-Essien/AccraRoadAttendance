# Accra Road Attendance

A Windows desktop application for managing church member records, attendance, and reports for the Church of Christ - Accra-Road Congregation. The app is built with WPF on .NET 10, stores data locally in SQL Server LocalDB through Entity Framework Core, and can synchronize with a second SQL Server database when an online connection string is configured.

## Table of Contents

- [Overview](#overview)
- [Key Features](#key-features)
- [Technology Stack](#technology-stack)
- [Project Structure](#project-structure)
- [Installation](#installation)
- [Configuration](#configuration)
- [Usage](#usage)
- [Database Schema](#database-schema)
- [Development](#development)
- [Troubleshooting](#troubleshooting)
- [Contributing](#contributing)
- [License](#license)
- [Support](#support)
- [Changelog](#changelog)

## Overview

**Accra Road Attendance** is a single-project WPF desktop application targeting `net10.0-windows`. It provides:

- A dashboard with membership totals, last Sunday attendance and offering, a six-Sunday attendance chart, and members absent for two weeks or more.
- Member registration, editing, details, activation/deactivation, photo storage, and Excel import.
- Attendance marking for four service types, with per-member status, notes, per-service visitor details (plus legacy visitor/children counts), offering, and service theme.
- Seven report types with on-screen preview, PDF output using the church letterhead, and Excel export.
- Role-based sign-in using ASP.NET Core Identity with `Admin` and `User` roles.
- Two-way synchronization between a local SQL Server database and an online SQL Server database.

Current implementation notes:

- The runtime database provider is SQL Server (`UseSqlServer`). The SQLite package is also used by the automated tests (in-memory SQLite), not by the running app.
- Google Drive photo synchronization exists as commented-out code and is not registered in dependency injection. Member photos are stored locally.
- Automated tests live in `AccraRoadAttendance.Tests` (xUnit) and cover the attendance and visitor services, audit/timestamp behaviour, the absentee report calculator, member import, user-role assignment safety, two-database sync (local + online SQLite), and WPF view loading/heading checks on an STA dispatcher.

## Key Features

### Dashboard

- Animated totals for all members, men, and women.
- Latest Sunday service figures: date, total present, men, women, and offering formatted in Ghanaian cedis (`en-GH`).
- Bar chart of attendance for the most recent six Sunday services.
- Absentee list for active members whose last present attendance was more than 14 days ago, or who have never been marked present and have been members for more than 14 days. New members within their first 14 days are excluded.
- **PDF** button on the **Absent 14+ days** card saves that list as a PDF on the church letterhead, with full name, phone number, zone, address (when recorded), and last attendance date.

### Member Management

- Member directory with status filter (`Active` by default, plus `Inactive` and `All`).
- Search by first name, last name, other names, full name, phone, email, or zone.
- Pagination sized from the available grid height; the toolbar actions wrap when the window is narrow.
- Add, edit, view details, delete, and activate/deactivate members. A member with attendance history cannot be hard-deleted: the app offers to deactivate them instead so historical attendance is preserved. Members without any attendance records can still be deleted (cascade removes nothing relevant).
- Member details view with PDF profile output.
- Excel template download and import with validation preview.
- Local profile photo storage under `%LocalAppData%\AccraRoadAttendance\ProfilePictures`.

### Attendance Management

- Service types: Sunday Service, Wednesday Prayer, Thursday Bible Study, and Special Event.
- Loads active members alphabetically for the selected date and service type; **every active member defaults to `Absent`** when no record exists. There is no "Unmarked" status.
- Per-member status values: `Present`, `Absent`, and `Excused`, plus optional notes (max 500 characters).
- Live totals for total present, male present, female present, absent, excused, visitors, and children. Totals cover the whole active roll regardless of search/zone filters.
- **Bulk actions:** `Mark all present` and `Reset to absent`. When a search or zone filter is active, they only affect the filtered members and ask for confirmation; with no filter they apply to the whole active roll.
- **Keyboard:** select one or more rows and press `P` (Present), `A` (Absent), or `E` (Excused); `Ctrl+S` saves a draft. Shortcuts are ignored while typing in a text box or combo box.
- **Filters and search:** search matches first, other, and last names, phone number, and zone; a zone filter (`All zones`, `No zone`, or a specific zone) can be combined with search. Pagination is sized to the available grid height.
- **Draft flow (local-only):** status, notes, and theme changes are auto-saved to the local `AttendanceDrafts` / `AttendanceDraftMembers` tables about 1.5 seconds after editing. **Save draft** (or `Ctrl+S`) saves immediately without requiring visitors, children, or offering. Reopening the same date and service type restores the draft automatically. Drafts are never pushed by sync.
- **Visitor details:** the **Visitors (N)** button on the attendance toolbar opens the visitor list for the selected service date and type (any date, any service type). **Add visitor** and **Edit** open a form matching the paper Visitors' Form: full name, residential address, Church of Christ membership (`Yes`/`No`), congregation name when a member, attendance of another church (`Yes`/`No`), other church name when applicable, purpose of coming (`To visit` / `To worship with us`), and contact. Only the conditional fields relevant to the visitor's answers are required; names and other text fields are trimmed and length-limited. Removing a visitor writes a syncable tombstone (`IsDeleted`) rather than deleting the row, so the removal propagates to the other database and the record is not resurrected by a later pull.
- **Visitor count:** once any visitor details exist for a service (including removed/tombstoned visitors), the attendance summary's `Visitors` count is derived from the active detailed records, and the finalise dialog shows a locked **Visitors (from details)** field. For older services with no visitor details, the legacy manual numeric visitor count is preserved.
- **Finalise flow:**
  1. The date must not be in the future. If a day-bound service type is chosen for the wrong weekday, the app asks for confirmation before saving (`Special Event` is always allowed).
  2. If attendance or a summary already exists for that date and service type, the app asks whether to update before opening the dialog.
  3. The **Save service details** dialog collects visitors, children, offering amount, and service theme. It shows a review of the roll (`N active members — x Present, y Absent, z Excused`). When **no member is marked Present**, the dialog shows a warning banner and the confirm button changes to `Save anyway`; saving is still possible but never silent.
  4. **Finalise & save** writes attendance rows, the matching `ChurchAttendanceSummary`, and audit fields in one database transaction, and deletes the local draft in the same transaction. Only changed rows are updated; unchanged rows keep their timestamps and sync flags. When detailed visitors exist, the summary's `Visitors` count uses their active count and ignores any stale manual value.
- Existing rows for members who are no longer active are **kept untouched** when a service is re-saved; historical attendance is never deleted by re-saving. Official reports read only finalised `Attendances` and `ChurchAttendanceSummaries`, so drafts never pollute them.
- Audit and sync fields: new rows store `RecordedByUserId`, `LastModifiedByUserId`, `RecordedAt`, and UTC `AttendanceLastModified`; edited rows update `LastModifiedByUserId` and `AttendanceLastModified`, reset `AttendanceSyncStatus` to `false`, and preserve `RecordedAt` and `RecordedByUserId`. The same audit fields and sync-reset behaviour apply to the summary (`SummaryLastModified`, `SummarySyncStatus`).
- The footer caption shows `Unsaved changes`, `Saving draft…`, `Draft saved <date/time> by <email>`, or `Last saved <date/time> by <email>` (resolved from the user ID; hidden if the account no longer exists).
- Save/finalise buttons and toolbar actions are disabled while loading, while no date/service type is selected, and during the transaction; rapid double-clicks open at most one dialog and save once.
- Switching date or service type auto-saves the current draft first. Navigating to another page, logging out, exiting, or closing the window (including Alt+F4) with unsaved edits shows **Save draft & continue / Discard changes / Stay**. `Stay` keeps the current page and edits.
- Opening the page preselects the service type suggested by today's weekday (Sunday → Sunday Service, Wednesday → Wednesday Prayer, Thursday → Thursday Bible Study); other days leave the type empty until the user chooses. Changing the date only auto-selects when the type is empty; a user-selected type is never overridden.
- Old attendance rows keep their original `RecordedAt`; records are never back-dated to page-load time.

### Reporting

Seven report types are available on the Reports page:

1. Individual Attendance
2. Church Attendance Summary
3. Service Type Report
4. Demographic Report
5. Offering Report
6. Visitor and Newcomer Report
7. Absentee Report

Report actions:

- **Generate report** displays the results in the report grid.
- **Print to PDF** saves the generated report as a PDF with church letterhead and footer using MigraDoc.
- **Export to Excel** writes the generated rows to `.xlsx` using ClosedXML. Text values that begin with `=`, `+`, `-`, `@`, tab, or carriage return are prefixed with an apostrophe to prevent formula injection.
- **Print letterhead** creates a PDF containing only the church letterhead.

Report-specific parameters:

- Individual Attendance requires a member and date range.
- Service Type Report also requires a service type.
- Absentee Report accepts an absent threshold percentage (default `50`, valid range `0`-`100`) and an optional service type filter (`All services` by default).
- Other reports use a start and end date. End date cannot be earlier than start date.

Report data definitions:

- **Members Present** = male present + female present from the summary (active-roll members marked `Present`). Children and visitors are **not** included.
- **Total Attendance** = Members Present + Children + Visitors. This is shown as its own column and is never stored in `TotalPresent`.
- **Church Attendance Summary** includes `RecordedByEmail` and `LastModifiedByEmail` columns (user IDs resolved from `AspNetUsers`; falls back to the raw ID if the account was deleted).
- **Service Type Report** columns: Date, Service, Males, Females, Members Present, Children, Visitors, Total Attendance. PDF and Excel export match these columns.
- **Offering Report** only appends the `Period total` row when there is at least one service in range.
- **Absentee Report** rules:
  - Scope = services in the date range (and selected service type) that have a `ChurchAttendanceSummary`.
  - Only active members are included; members with no eligible services are omitted.
  - A member is only eligible for services on or after their `MembershipStartDate`.
  - `Excused` services are removed from the denominator; `Present` rows count in the numerator.
  - Percentage = `Present ÷ (Eligible services − Excused) × 100`, rounded to one decimal place; a member is listed when the raw percentage is below the threshold.
  - Columns: Full Name, Present, Excused, Eligible Services, Attendance %. Sorted by percentage ascending, then name.
  - If there are no services in range, the app shows an information message and no rows.

### Data Synchronization

- Manual **Sync data** button in the main window, plus an automatic sync attempt during startup when the internet check succeeds.
- Synchronization runs `PushLocalChanges` before `PullOnlineChanges` for members, import issues, visitors, attendances, and attendance summaries.
- Changes are compared by UTC `LastModified` timestamps (`LastModified`, `AttendanceLastModified`, and `SummaryLastModified`). `LastSyncTime` is stored with `"o"` round-trip formatting and parsed with `DateTimeStyles.RoundtripKind`, normalized to UTC.
- Local attendance/summary/visitor rows are selected for push when `!SyncStatus` or `LastModified > LastSyncTime`. Pulling online members, import issues, visitors, attendances, and summaries only queries rows with `LastModified > LastSyncTime`. Pushing a row to the online DB marks the local row synced (`true`); pulling a row from the online DB stores it locally as synced (`true`) so it is not pushed back. Visitor tombstones (`IsDeleted`) sync like any other visitor change.
- Each sync phase prefetches the matching online/local rows once, stages the changed rows, and saves them in batches instead of issuing a lookup and save per row. Local sync-flag updates are also saved in one batch. If a batch save fails, the rows are retried individually so one bad row does not block the others.
- Pushing attendance/summary updates edits the single tracked online row with `CurrentValues.SetValues` (no duplicate tracking of the same key); clones are detached from navigation properties.
- **Conflict rule:** a local unsynced edit is never overwritten by pull. If the online row is newer than an unsynced local row, push leaves both rows untouched and pull skips the local row; the conflict is logged as a warning and counted once in the completion message (`Synchronization complete with N conflict(s) — local edits were kept`). Failed member/visitor/attendance/summary rows are logged with warnings and counted in the completion message (`N failed row(s)`). There is no conflict-resolution UI yet; resolve by re-saving on one device after the other syncs.
- The local `SyncMetadata` table stores the `LastSyncTime` key.
- Sync retries failed attempts up to three times with a 2-second delay between attempts and reports progress. If sync fails, the app continues with local data.
- Photos are not uploaded or downloaded by the active sync implementation.

### User Management

- Accessible only to users in the `Admin` role. The navigation item is hidden for other users, and the handler also checks the role.
- Deleting members from the Members page is restricted to users in the `Admin` role. The Delete action is hidden for other users, and the delete handler also checks the role.
- Create a user by searching for a member who does not already have an account, choosing a role, confirming the email, and setting a password.
- User accounts are linked to a member through the optional `MemberId` foreign key.
- Change a user's role or delete a user from the users grid. Role updates assign the replacement role before removing the old role(s) and roll back on failure, so a failed update never leaves an account without a role; the last administrator cannot be demoted or deleted.
- Seeded roles: `Admin` and `User`.

### User Experience

- Material Design styling with `Blue` primary and `Lime` secondary colors; light theme is the default.
- Dark/light toggle on the login window and main window. The selection is kept for the current session.
- Custom window chrome with minimize, maximize/restore, and close controls.
- Password visibility toggles and Enter-key navigation on the login form.
- Dialogs and destructive actions ask for confirmation (delete, deactivate, logout, exit, discarding unsaved attendance).
- Pages that hold unsaved work can veto navigation through `INavigationGuard`; the attendance page implements it, and `MainWindow` also checks it before logout, exit, and window close.

## Technology Stack

| Component | Technology |
|-----------|------------|
| Framework | .NET 10 (`net10.0-windows`) |
| UI | WPF (Windows Presentation Foundation) |
| Language | C# with nullable reference types and implicit usings enabled |
| Local database | SQL Server / SQL Server LocalDB |
| ORM | Entity Framework Core 10.0.16 |
| Authentication | ASP.NET Core Identity (`IdentityDbContext<User>`) |
| Hosting / DI | Microsoft.Extensions.Hosting 10.0.16 |
| UI styling | MaterialDesignThemes 5.2.1, MaterialDesignColors 5.2.1 |
| Icons | MahApps.Metro.IconPacks.Material 5.1.0 |
| Excel | ClosedXML 0.104.2 |
| PDF | PDFsharp-MigraDoc 6.1.1 |
| IDs | NUlid 1.7.3 |
| SVG | SharpVectors 1.8.4.2 |
| MVVM helpers | CommunityToolkit.Mvvm 8.4.0 |
| Google Drive | Google.Apis.Drive.v3 1.69.0 (referenced, not wired into the running app) |

## Project Structure

```text
AccraRoadAttendance/
|-- AccraRoadAttendance.sln
|-- README.md
|-- REVIEW_LOG.md
|-- ATTENDANCE_IMPROVEMENT_PLAN.md          # Phased attendance/sync/report plan and status
|-- .config/dotnet-tools.json               # Local dotnet-ef tool manifest (10.0.16)
|-- ClickOnceWeb/index.html                 # GitHub Pages install landing page
|-- Installer/                              # ClickOnce publish output folder
|-- .github/workflows/ci.yml                # Release compile on pull requests and master + xUnit tests on Windows
|-- .github/workflows/release.yml           # .NET 10 ClickOnce release to GitHub Pages
|-- AccraRoadAttendance.Tests/              # xUnit tests (SQLite in-memory)
|   |-- TestHost.cs                         # Real DbContext + Identity + AttendanceService test host
|   |-- AttendanceServiceTests.cs
|   |-- AbsenteeReportCalculatorTests.cs
|   |-- MemberImportStagingTests.cs
|   |-- MemberTests.cs
|   |-- UserRoleServiceTests.cs
|   |-- SyncServiceTests.cs                 # Two-database local/online SQLite sync tests
|   |-- WpfViewTests.cs                     # STA WPF view tests
|   `-- WpfTestSupport.cs
`-- AccraRoadAttendance/
    |-- AccraRoadAttendance.csproj
    |-- App.xaml / App.xaml.cs              # Theme resources, DI host, startup
    |-- appsettings.json                    # Base configuration
    |-- appsettings.Development.json        # Development overrides
    |-- AppImages/                          # Logos, icons, and UI images
    |-- Converters/                         # Value converters for XAML binding
    |-- Data/
    |   |-- AttendanceDbContext.cs          # Local database context
    |   |-- OnlineAttendanceDbContext.cs    # Online sync database context
    |   |-- DesignTimeDbContextFactory.cs
    |   `-- OnlineAttendanceDbContextFactory.cs
    |-- Migrations/
    |   |-- ...                             # OnlineAttendanceDbContext migrations
    |   `-- AttendanceDb/
    |       `-- ...                         # AttendanceDbContext migrations
    |-- Models/
    |   |-- Member.cs
    |   |-- Attendance.cs
    |   |-- ChurchAttendanceSummary.cs
    |   |-- Visitor.cs
    |   |-- User.cs
    |   `-- SyncMetadata.cs
    |-- Properties/
    |   |-- launchSettings.json             # Sets DOTNET_ENVIRONMENT=Development
    |   `-- PublishProfiles/
    |       |-- ClickOnceProfile.pubxml
    |       `-- ClickOnceProfile2.pubxml
    |-- Resources/
    |   |-- client_secret.enc
    |   |-- service_key.enc
    |   `-- encrypt.txt
    |-- Services/
    |   |-- AbsenteeReportCalculator.cs     # Pure absentee-report rules (tested)
    |   |-- AttendanceService.cs            # Load roll + transactional, audited save (tested)
    |   |-- CurrentUserService.cs           # Signed-in user session and role checks (singleton)
    |   |-- GoogleDriveService.cs           # Present but not registered/used
    |   |-- INavigationGuard.cs             # ConfirmLeave() hook for pages with unsaved work
    |   |-- INavigationService.cs           # Navigation interface, implementation, IParameterReceiver
    |   |-- MemberImportService.cs          # Excel template and import validation
    |   |-- SyncService.cs                  # Local/online database sync
    |   `-- UserRoleService.cs              # Safe single-role account updates
    `-- Views/
        |-- Login.xaml(.cs)
        |-- LogoSplashWindow.xaml(.cs)
        |-- SplashScreen.xaml(.cs)
        |-- MainWindow.xaml(.cs)
        `-- Pages/
            |-- Dashboard/Dashboard.xaml(.cs)
            |-- Attendance/
            |   |-- MarkAttendance.xaml(.cs)
            |   |-- VisitorsInputWindow.xaml(.cs)
            |   |-- VisitorRecordsWindow.xaml(.cs)
            |   `-- VisitorFormWindow.xaml(.cs)
            |-- Members/
            |   |-- Members.xaml(.cs)
            |   |-- AddMembers.xaml(.cs)
            |   |-- EditMembers.xaml(.cs)
            |   |-- MemberDetails.xaml(.cs)
            |   |-- ImportMembersWindow.xaml(.cs)
            |-- Reports/
            |   |-- ReportsPage.xaml(.cs)
            |   `-- ReportGenerator.cs
            `-- Users/UsersManagement.xaml(.cs)
```

### Key Directories Explained

#### `Views/`

All WPF windows and pages, organized by feature. `MainWindow` is the shell; pages are `UserControl`s loaded into its content area by `INavigationService`.

#### `Services/`

- `CurrentUserService` validates credentials through `UserManager<User>` and stores the current claims principal for the session. It is registered as a singleton so the signed-in user is shared by the login window, the main window, and per-navigation page scopes; it also exposes `GetUserId()` and `GetUserEmail()`.
- `AttendanceService` owns loading the alphabetical active-member roll (missing records default to `Absent`), per-service visitor CRUD with validation and soft-delete tombstones, and the save transaction: validation (date/type/amounts/lengths), dirty-aware row upserts, no deletion of historical rows, audit fields from `CurrentUserService`, summary totals (using active visitor details when present) and sync flags. `MarkAttendance` only collects UI input and shows results.
- `AbsenteeReportCalculator` is a pure, unit-tested implementation of the absentee-report rules (eligibility from membership start date, excused excluded from denominator, active-only by default).
- `SyncService` pushes local changes (members, import issues, visitors, attendances, summaries) to `OnlineAttendanceDbContext` and pulls online changes back into `AttendanceDbContext`. It compares UTC timestamps, marks pushed/pulled rows synced, and reports conflicts/failed rows in the completion message.
- `UserRoleService` applies role changes assign-before-remove with rollback and guards the last administrator account.
- `MemberImportService` creates the Excel template and validates import rows.
- `INavigationService.cs` contains `INavigationService`, the `NavigationService` implementation, and `IParameterReceiver`. Before disposing the current page scope it calls `INavigationGuard.ConfirmLeave()` when the current page implements the guard.
- `INavigationGuard` is implemented by `MarkAttendance` and checked by `NavigationService` and `MainWindow` (logout, exit, window close).
- `GoogleDriveService` is present in the codebase but not registered or called by the active code paths.

#### `Data/`

- `AttendanceDbContext` is the local runtime database context and also contains Identity tables.
- `OnlineAttendanceDbContext` mirrors the sync schema for the online database.
- Design-time factories read connection strings from `appsettings.json` (and environment-specific configuration where supported).

#### `Models/`

EF Core entities: `Member`, `Attendance`, `ChurchAttendanceSummary`, `Visitor`, `AttendanceDraft`/`AttendanceDraftMember` (local-only), `User` (extends `IdentityUser`), and `SyncMetadata`.

#### `Migrations/`

- `Migrations/` contains migrations for `OnlineAttendanceDbContext`.
- `Migrations/AttendanceDb/` contains migrations for `AttendanceDbContext`.

Startup applies local migrations automatically. Online migrations are not applied by application startup.

#### `Resources/` and `AppImages/`

- `AppImages/` holds logos and other packaged image assets. The sidebar uses a full-width light brand header carrying the transparent color logo (`CLogoc.png`); login and splash show `CLogoc.png` in light mode and the white transparent `CLogocWhite.png` in dark mode, so the logo sits seamlessly on its surrounding surface.
- `Resources/` holds encrypted Google Drive credential files and `encrypt.txt`. The active app does not use Google Drive photo sync.

#### `Properties/`

Contains `launchSettings.json` (sets `DOTNET_ENVIRONMENT=Development` for Visual Studio) and the ClickOnce publish profiles.

## Installation

### Prerequisites

- Windows 10 or later (Windows 11 recommended) to run the WPF app.
- .NET 10 SDK for development and building.
- .NET 10 Desktop Runtime for running published builds.
- SQL Server LocalDB (2019 Express LocalDB or later) or another SQL Server instance for the local database. LocalDB is installed with the Visual Studio .NET desktop workload.
- Visual Studio 2022 with the **.NET desktop development** workload, or the .NET CLI.
- Optional: a reachable SQL Server online database if you want synchronization.

### Setup

1. Clone the repository and open `AccraRoadAttendance.sln` in Visual Studio, or use the CLI from the repository root.

2. Restore packages:

   ```bash
   dotnet restore AccraRoadAttendance.sln
   ```

3. Configure connection strings in `AccraRoadAttendance/appsettings.json` (or use an environment-specific file or user secrets). The default local connection uses LocalDB:

   ```json
   {
     "ConnectionStrings": {
       "DefaultConnection": "Data Source=(LocalDB)\\MSSQLLocalDB;Initial Catalog=AttendanceDb;Integrated Security=True;Trusted_Connection=True;",
       "OnlineConnection": ""
     }
   }
   ```

   Set `OnlineConnection` to a valid SQL Server connection string only if you want online synchronization. Do not commit real credentials.

4. Build and run:

   ```bash
   dotnet build AccraRoadAttendance.sln -c Release --nologo
   dotnet run --project AccraRoadAttendance/AccraRoadAttendance.csproj
   ```

   In Visual Studio, press **F5** with the `AccraRoadAttendance` launch profile. The profile sets `DOTNET_ENVIRONMENT=Development`.

5. On startup the app applies local EF Core migrations automatically, creates the `Admin` and `User` roles if missing, and seeds a default administrator account if it does not exist.

### Default Credentials

| Field | Value |
|-------|-------|
| Email | `admin@example.com` |
| Password | `Admin@123` |

The seeded admin account is created only when no user with that email exists. Replace the default account with a dedicated administrator account from **Users** and keep the default credentials out of production use.

### Startup Sequence

1. `LogoSplashWindow` is shown immediately when the application starts.
2. The host is built and the local database is migrated and seeded in the background.
3. `LogoSplashWindow` fades out and `SplashScreen` appears.
4. `SplashScreen` pings `www.google.com`. If the ping succeeds, it runs `SyncService.SyncDataAsync` with progress messages; otherwise it continues in offline mode.
5. `Login` is shown. A successful sign-in opens `MainWindow` and closes the login window.

## Configuration

### Configuration Files and Precedence

`App.xaml.cs` builds the host with this configuration order (later sources override earlier ones):

1. `appsettings.json`
2. `appsettings.{Environment}.json` (optional)
3. User secrets (only when the environment is `Development`)
4. Environment variables

The Visual Studio launch profile sets `DOTNET_ENVIRONMENT=Development`, so `appsettings.Development.json` overrides the base file during local development, and user secrets override both JSON files. The project has a user-secrets ID in `AccraRoadAttendance.csproj`; prefer user secrets or environment variables for sensitive values. User secrets are not loaded when running without the Development environment (for example, launching the built `.exe` directly); use `ConnectionStrings__OnlineConnection` in that case. Local `dotnet ef` commands for `OnlineAttendanceDbContext` also read user secrets via `OnlineAttendanceDbContextFactory`.

`appsettings.json`, `appsettings.Development.json`, and `Properties/launchSettings.json` are copied to the output directory but are marked `ExcludeFromClickOnce` in the project file.

### Connection Strings

| Key | Purpose |
|-----|---------|
| `ConnectionStrings:DefaultConnection` | Local SQL Server database used by `AttendanceDbContext` and Identity. Defaults to LocalDB database `AttendanceDb`. |
| `ConnectionStrings:OnlineConnection` | Online SQL Server database used by `OnlineAttendanceDbContext` for sync. Empty in the base `appsettings.json`, so sync requires configuration. |

### Google Drive and Photo Storage

- Member photos are copied to `%LocalAppData%\AccraRoadAttendance\ProfilePictures` when a photo is selected in the add or edit member form. The local path is stored in `Member.PicturePath`.
- `GoogleDriveService` and the Google Drive API package remain in the repository, but the service is commented out in `App.xaml.cs` and its upload/download calls are commented out in `SyncService.cs`.
- The encrypted Drive credential resources under `Resources/` are still embedded in the project, but they are not used by the active code path.

## Usage

### Signing In

1. Start the app and wait for the splash screen to finish any sync attempt.
2. Enter your email and password on the login window. Use the eye icon to show or hide the password.
3. Press **Enter** or click **Sign in**. A successful login opens the main window.
4. Use the theme icon on the login or main window to switch between light and dark colors.
5. Use **Logout** in the main window to return to the login window after confirming. **Exit** closes the application after confirmation.

### Main Window and Navigation

The main window provides navigation for:

- **Dashboard** - membership and attendance overview.
- **Attendance** - mark and save attendance.
- **Reports** - generate, print, and export reports.
- **Members** - member directory and related actions.
- **Users** - visible and usable only for `Admin` users.
- **Sync data** - manually runs the same sync process as the splash screen, showing progress in a dialog.
- Theme toggle, **Logout**, and **Exit**.

### Dashboard

The dashboard loads:

- Total members, men, and women.
- The most recent `SundayService` summary: date, total, male present, female present, and offering in Ghanaian cedis.
- Attendance bars for the latest six `SundayService` summaries.
- Active members absent for more than 14 days, with a link to open member details.

### Members

1. Open **Members**. The directory lists active members by default.
2. Change the status filter to **Inactive** or **All** to see other members.
3. Search by name, phone, email, or zone.
4. Use the toolbar to:
   - **Add New Member** - opens the member form.
   - **Import from Excel** - opens the import preview dialog.
   - **Download template** - saves `MemberImportTemplate.xlsx`.
5. Use the row actions to edit, view details, delete, or activate/deactivate a member. Delete is available only to users in the `Admin` role.

#### Member Form Rules

Required fields currently match the `Members` database NOT NULL user fields: first name, last name, gender, and marital status. All other fields are optional (nullable in the database), including phone number, date of birth, occupation type, education level, nationality, address, next of kin details, spouse details, baptism date/place, and family member details.

Validation rules that apply when a value is entered:

- Email is optional, must look like an email address, max 50 characters, and must be unique when present.
- Phone numbers are optional; when entered they must be 10 digits and unique.
- Optional mother, father, spouse, next of kin, and family member contacts must be 10 digits when provided.
- A baptism date, when entered, must be a past date. It can be a full date or month/year only (for example `03/2010`), stored as the first day of that month.
- New members receive a ULID string ID on creation. Edits update `LastModified` and set `SyncStatus` to `false`.
- The previous stricter required-field and conditional rules are saved in `.grok/skills/accraroad-domain/SKILL.md` under "Deferred required-field rules" so they can be restored later.

#### Excel Import

The member import workflow uses ClosedXML:

- **Download template** creates a workbook with a `Members` sheet containing 35 columns and an `Instructions` sheet.
- Required columns: `First Name`, `Last Name`, `Gender`, `Marital Status`. Every other column is optional, including `Phone Number`, `Date of Birth`, `Nationality`, `Address`, `Occupation`, `Education Level`, `Next of Kin Name`, `Next of Kin Contact`, spouse details, and baptism/family details.
- Phone fields are formatted as text. Imported phone numbers are normalized: a leading `233` prefix on a 12-digit number becomes `0...`, and 9-digit numbers are prefixed with `0`. Phone and contact numbers, when entered, must end up as 10 digits; a blank phone number is stored as `null`.
- Blank `Is Active` defaults to active; blank boolean fields default to false. Placeholder cells such as `-` or `N/A` are treated as blank, so nullable fields (for example `Baptism Date` and contact fields) are stored as `null` and are not flagged by format checks. Boolean database columns are not nullable, so blank/placeholder Yes-No cells use their defaults (`No`, except blank `Is Active` = active).
- Dates accept Excel date values (including short date formatted cells) or short date text such as `15/03/1990`, `3/15/1990`, `15/03/90`, or `15.03.1990`. Baptism Date also accepts month/year only, such as `03/2010`, `2010-03`, or `March 2010`.
- The preview shows every non-empty row as `Ready`, `Error`, or `Existing`. Ready rows are added to Members; rows with issues are saved to **Import issues**; rows already saved as members are skipped. The dialog rechecks phone/email duplicates against the database immediately before saving.
- On **Import issues**, rows can be resolved individually, discarded, or cleared all at once. **Download template** exports all pending issues as a `Members` workbook with the same template columns, red-highlights the cells that need fixing, and includes a hidden `Import Issue ID` column that links the re-uploaded file back to the original pending issues.

### Marking Attendance

1. Open **Attendance**. Today's date is selected, and the service type is preselected when today is Sunday, Wednesday, or Thursday (otherwise choose a service type).
2. Select a service date (future dates are not selectable) and a service type. Selecting both loads all active members sorted by last name, first name, and other names. **Every member without a saved record is `Absent`.**
3. Set each member's status to `Present`, `Absent`, or `Excused`, and optionally add notes. You can also:
   - Use **Mark all present** / **Reset to absent** (toolbar). With a search or zone filter active, only the filtered members change and a confirmation shows the count; with no filter, the whole active roll changes.
   - Select one or more rows and press `P`, `A`, or `E`.
4. Optionally filter the list with the search box (names, phone, zone) and the **Zone** filter. Pagination and the grid update; the on-screen totals and the saved roll always cover the whole active roll.
5. Marks are auto-saved to a local draft. Use **Save draft** (or `Ctrl+S`) to save immediately; no visitors, children, or offering are needed. Leaving the page with unsaved edits offers **Save draft & continue**, **Discard changes**, or **Stay**.
6. When ready, click **Finalise & save**. If records or a summary already exist for that date and service type, confirm whether to update them first.
7. The **Save service details** dialog opens with visitors, children, offering amount, and service theme prefilled from the saved summary or draft (the theme is prefilled from the theme box). Review the roll summary at the top:
   - Normal: `Roll: N active members — x Present, y Absent, z Excused`; button says `Save attendance`.
   - If **no member is Present**: an amber warning states the roll will be saved with 0 Present and shows the Absent/Excused counts; the button changes to `Save anyway`. Saving is still allowed.
8. On confirm, the app validates and writes attendance rows plus the `ChurchAttendanceSummary` in one transaction (controls disabled while saving, no double save) and deletes the local draft. Only rows whose status or notes changed are updated; new rows are inserted; existing rows for inactive or absent-from-the-roll members are left intact.
9. After finalising, the page reloads from the database, shows `Last saved <date/time> by <email>` (or `Last saved <date/time>` if the user account no longer exists), and shows the success message.

Notes:

- Members default to `Absent` until changed — this is intentional and is not configurable. Use the dialog review and toolbar counts to catch incomplete rolls before finalising.
- Choosing a day-bound service type (Sunday Service, Wednesday Prayer, Thursday Bible Study) for a date that falls on another weekday shows a Yes/No confirmation before finalising. `Special Event` has no weekday restriction.
- Changing the date or service type saves the current draft automatically, then loads the new roll (restoring its draft if one exists).
- Reopening the page and selecting the same date and service type restores the unfinished draft automatically.
- The app tracks changes to statuses, notes, the service theme, and bulk/keyboard changes.
- The draft load/save/finalise logic lives in `Services/AttendanceService.cs` (tested); the page code-behind only handles UI state. Drafts stay on the local computer only.

### Reports

1. Open **Reports** and choose a report type.
2. Fill in the parameters shown for that report and click **Generate report**.
3. Review the results in the grid.
4. Use **Print to PDF** to save a formatted PDF with letterhead and footer, **Export to Excel** to save an `.xlsx` file, or **Print letterhead** to save a letterhead-only PDF.

### Users (Admin Only)

1. Sign in with an `Admin` account and open **Users**.
2. Search for a member who does not already have a user account and select them from the list.
3. Choose a role (`Admin` or `User`), set a password, and confirm or edit the email shown for the member.
4. Click **Create user**.
5. In the users grid, change a user's role with **Update role** or delete a user with **Delete** after confirmation.

Notes:

- User management is restricted to `Admin` in both the navigation visibility and the click handler.
- The seeded admin user has no linked member record.

### Theme and UI Behavior

- The app starts with the Material Design light theme using Blue and Lime accents.
- The theme toggle on the login and main windows switches between light and dark for the current session; the choice is not persisted across restarts.
- The main window uses custom chrome with drag, double-click maximize/restore, and confirmation before exit or logout.

## Database Schema

### Core Tables

| Table | Key and Notes |
|-------|---------------|
| `AspNetUsers` | ASP.NET Core Identity users. `User` adds nullable `MemberId`, a one-to-one link to `Members`; email is required and unique by Identity configuration. |
| `AspNetRoles`, `AspNetUserRoles`, `AspNetUserClaims`, `AspNetUserLogins`, `AspNetUserTokens`, `AspNetRoleClaims` | Standard Identity tables explicitly renamed in both contexts. Seeded roles are `Admin` and `User`. |
| `Members` | String primary key (`Id`) initialized as a ULID. Unique filtered indexes on `Email` and `PhoneNumber` where non-null. One-to-many attendance navigation with cascade delete. |
| `Attendances` | String primary key (`Id`). Unique composite index on `(MemberId, ServiceDate, ServiceType)`, index on `ServiceDate`, and index on `(ServiceDate, ServiceType)`. Foreign key to `Members` with cascade delete. Local context also configures a `NEWID()` default for `Id`. |
| `ChurchAttendanceSummaries` | Composite primary key `(SummaryDate, ServiceType)`. Stores totals, visitors, children, offering (`decimal(18,2)`), service theme, and sync fields. Indexed on `SummaryDate` and `ServiceType`. |
| `SyncMetadata` | Key/value table with primary key `Key` and required `Value`. Stores `LastSyncTime` as a round-trip (`"o"`) datetime string. |
| `AttendanceDrafts` | Local-only draft header. String primary key (`Id`), unique index on `(ServiceDate, ServiceType)`, nullable theme/visitors/children/offering, UTC timestamps, and audit user IDs. Never synced. |
| `AttendanceDraftMembers` | Local-only draft rows. Composite primary key `(DraftId, MemberId)`, cascade delete from `AttendanceDrafts`, status and notes (max 500 characters). |
| `Visitors` | Per-service visitor details. String primary key (`Id`, ULID), `ServiceDate` (date), `ServiceType`, form fields, `IsDeleted` tombstone, sync fields (`LastModified`, `SyncStatus`), UTC `RecordedAt`, and audit user IDs. Indexed on `(ServiceDate, ServiceType)`. Synced in both directions. |

### Member Fields

`Member` includes:

- Identity and status: `Id`, `FirstName`, `LastName`, `OtherNames`, `PhoneNumber`, `Email`, `Sex`, `PicturePath`, `MembershipStartDate`, `IsActive`, `DateOfBirth`.
- Background: `Nationality`, `educationalLevel`, `Address`, `Location`, `Hometown`, `maritalStatus`, `SpouseName`, `SpouseContact`, `occupationType`, `OccupationDescription`.
- Church and family: `IsBaptized`, `PlaceOfBaptism`, `BaptismDate`, `HasFamilyMemberInChurch`, `FamilyMemberName`, `FamilyMemberContact`, `MemberRole`, `Skills`, `PreviousCongregation`, `zone`, `MotherName`, `MotherContact`, `FatherName`, `FatherContact`, `NextOfKinName`, `NextOfKinContact`.
- Sync: `LastModified` (UTC timestamp) and `SyncStatus` (boolean).
- Computed, not stored: `FullName` and `AgeGroup` (Child through 12, Teen through 19, YoungAdult through 35, Adult through 55, Senior above 55).

### Attendance Fields

- `Id`, `MemberId` (nullable foreign key), `ServiceDate` (date), `ServiceType`, `RecordedAt` (UTC; first recorded time, preserved on edits), `Status`, `Notes` (max 500 characters), `AttendanceLastModified` (UTC), `AttendanceSyncStatus`, `RecordedByUserId` (max 450, nullable, no FK), `LastModifiedByUserId` (max 450, nullable, no FK).

### Summary Fields

- `SummaryDate` (date), `ServiceType`, `TotalPresent`, `TotalMalePresent`, `TotalFemalePresent`, `TotalMembers` (active members on the roll at save time), `Visitors`, `Children`, `OfferingAmount`, `ServiceTheme` (max 500 characters), `SummaryLastModified` (UTC), `SummarySyncStatus`, `RecordedByUserId` (max 450, nullable, no FK), `LastModifiedByUserId` (max 450, nullable, no FK). When the service has any `Visitors` rows, `Visitors` reflects the active (non-deleted) visitor detail count; otherwise the legacy manual count is kept.

### Visitor Fields

- `Id` (ULID), `ServiceDate` (date), `ServiceType`, `FullName` (required, max 200), `ResidentialAddress` (max 500), `IsChurchMember`, `CongregationName` (max 200, required when a Church of Christ member), `AttendsOtherChurch` (nullable bool, required when not a member), `OtherChurchName` (max 200, required when attending another church), `Purpose` (`ToVisit` / `ToWorship`), `Contact` (max 100), `RecordedAt` (UTC, preserved on edits), `LastModified` (UTC), `SyncStatus`, `IsDeleted`, `RecordedByUserId` (max 450, nullable, no FK), `LastModifiedByUserId` (max 450, nullable, no FK).

### Enumerations

| Enum | Values |
|------|--------|
| `Member.Gender` | `Male`, `Female` |
| `Member.MaritalStatus` | `Married`, `Single`, `Widowed`, `Divorced` |
| `Member.OccupationType` | `SelfEmployed` ("Self Employed"), `SalaryWorker` ("Employed"), `Student`, `Unemployed`, `Apprentice`, `Retired` |
| `Member.EducationalLevel` | `NoFormalEducation` ("No Formal Education"), `PrimarySchool`, `SecondarySchool`, `Tertiary`, `PostGraduate` ("Post Graduate") |
| `Member.Zone` | `GalileaZone` ("Galilea Zone"), `IronCityZone` ("Iron City Zone"), `AmanfromZone` ("Amanfrom Zone"), `BrigadeZone` ("Brigade Zone"), `TopTownZone` ("Top Town Zone") |
| `ServiceType` | `SundayService` ("Sunday Service"), `WednesdayPrayer` ("Wednesday Prayer"), `ThursdayBibleStudy` ("Thursday Bible Study"), `SpecialEvent` ("Special Event") |
| `AttendanceStatus` | `Present`, `Absent`, `Excused` |
| `VisitorPurpose` | `ToVisit` ("To visit"), `ToWorship` ("To worship with us") |

Storage notes:

- `Member.Sex`, `Attendance.ServiceType`, `Attendance.Status`, `ChurchAttendanceSummary.ServiceType`, `Visitor.ServiceType`, and `Visitor.Purpose` are configured with EF Core string conversions.
- `MaritalStatus`, `OccupationType`, `EducationalLevel`, and `Zone` use EF Core's default enum-to-integer storage.
- `Zone` is nullable on `Member`.

### Migrations

The repository maintains separate migration sets:

- `AccraRoadAttendance/Migrations/` for `OnlineAttendanceDbContext` (latest migration: `AddServiceVisitors`; no draft tables).
- `AccraRoadAttendance/Migrations/AttendanceDb/` for `AttendanceDbContext` (latest migration: `AddServiceVisitors`).

`AddServiceVisitors` adds the `Visitors` table (with `IX_Visitors_ServiceDate_ServiceType`) to both the local and online databases. `AddAttendanceDrafts` adds the local-only `AttendanceDrafts` and `AttendanceDraftMembers` tables to the local database. Drafts are not part of the online schema and are not synced. `AddAttendanceAuditFields` adds nullable `RecordedByUserId` and `LastModifiedByUserId` (`nvarchar(450)`) to `Attendances` and `ChurchAttendanceSummaries` in both contexts. Existing rows keep `NULL` for these columns. `AddMemberImportStaging` adds the `MemberImportStaging` table to both contexts. The online database must be migrated before clients running the new build sync visitors, attendance, or import issues; the `AddServiceVisitors` online migration has been applied to the Development online database.

## Development

### Prerequisites

- Windows with Visual Studio 2022 and the **.NET desktop development** workload, or the .NET 10 SDK.
- SQL Server LocalDB or another SQL Server instance for `DefaultConnection`.
- Optional SQL Server database for `OnlineConnection` if testing sync.

### Build and Run

```bash
dotnet restore AccraRoadAttendance.sln
dotnet build AccraRoadAttendance.sln -c Release --nologo
dotnet run --project AccraRoadAttendance/AccraRoadAttendance.csproj
```

In Visual Studio, open `AccraRoadAttendance.sln`, select the `AccraRoadAttendance` startup profile, and press **F5**.

There is no lint script or benchmark harness in the repository. Automated xUnit tests live in `AccraRoadAttendance.Tests` (`dotnet test AccraRoadAttendance.Tests/AccraRoadAttendance.Tests.csproj -c Release`). A successful build is not a substitute for manually exercising the affected screens on Windows.

### Architecture Notes

- `App.xaml.cs` is the composition root. `BuildHost` registers `AttendanceDbContext`, `OnlineAttendanceDbContext`, Identity services, `CurrentUserService`, `SyncService`, `INavigationService`, windows, and pages.
- `AttendanceDbContext` and `OnlineAttendanceDbContext` both derive from `IdentityDbContext<User>`.
- Pages are registered as transient services. `NavigationService` creates a DI scope per navigation, resolves the page from that scope, and disposes the previous scope.
- Pages that accept navigation parameters implement `IParameterReceiver`.
- Most UI logic lives in code-behind event handlers; several classes implement `INotifyPropertyChanged` directly.
- Startup applies `AttendanceDbContext` migrations and seeds roles/admin, but does not migrate the online database.

### Database Migrations

Add a migration for both contexts whenever a model change affects both the local and online schemas. Run commands from the `AccraRoadAttendance` project directory, or use the Package Manager Console with `AccraRoadAttendance` as the default project.

Package Manager Console:

```powershell
Add-Migration <MigrationName> -Context AttendanceDbContext -OutputDir Migrations/AttendanceDb
Add-Migration <MigrationName> -Context OnlineAttendanceDbContext -OutputDir Migrations
Update-Database -Context AttendanceDbContext
```

.NET CLI:

```bash
cd AccraRoadAttendance
dotnet ef migrations add <MigrationName> --context AttendanceDbContext --output-dir Migrations/AttendanceDb
dotnet ef migrations add <MigrationName> --context OnlineAttendanceDbContext --output-dir Migrations
dotnet ef database update --context AttendanceDbContext
```

Do not edit migrations that have already been applied. Add a new migration and update the matching snapshot. Applying online migrations requires a valid `OnlineConnection`; startup does not apply them automatically.

### Security and Configuration Notes

- Do not commit real connection strings, passwords, API keys, or certificates to `appsettings.json` or `appsettings.Development.json`. Use user secrets or environment variables for local development.
- Excel export guards against formula injection. Member import validates required fields, lengths, phone formats, date formats, and duplicates.
- Authentication and role checks run through ASP.NET Core Identity and `CurrentUserService`; user management is admin-only.
- Review `Resources/` and configuration files before distributing builds to ensure no real credentials are included.

### Publishing

The project includes ClickOnce publish profiles under `AccraRoadAttendance/Properties/PublishProfiles/`:

- `ClickOnceProfile.pubxml` is framework-dependent (`SelfContained=False`, `PublishSingleFile=False`), publishes to `Installer/`, and uses `https://helmut-essien.github.io/AccraRoadAttendance/` as its install/publish URL.
- `ClickOnceWeb/index.html` is the GitHub Pages landing page. After publish, copy it into `Installer/index.html` so the site root offers `setup.exe` and the ClickOnce launch link.
- Its bootstrapper includes .NET Desktop Runtime 10.0 (x64) and SQL Server 2019 Express LocalDB.
- CI is `.github/workflows/ci.yml` on pull requests and pushes to `master`: Release compile on Ubuntu plus xUnit tests on Windows.
- Production deploy is `.github/workflows/release.yml` on push to `master` and on **workflow_dispatch**. Bump `ApplicationRevision` in `ClickOnceProfile.pubxml` (for example `54` → `55` → ClickOnce `1.0.0.55`) before merging. The job builds with .NET 10, migrates the online database, publishes ClickOnce, and deploys GitHub Pages. Set **Settings -> Pages -> Source** to **GitHub Actions**.
- `appsettings.json` in git has LocalDB and an empty `OnlineConnection`. The release workflow injects `PRODUCTION_CONNECTION_STRING` into `OnlineConnection` on the runner before ClickOnce publish so church PCs can sync. That value is on the public Pages site. `appsettings.Development.json` and `launchSettings.json` set `CopyToPublishDirectory=Never`.

Use Visual Studio's **Publish** experience for a local folder publish. Production is a merge to `master` after bumping `ApplicationRevision`, or **Actions → Release ClickOnce → Run workflow**.

## Troubleshooting

### The app fails during startup with a database error

- Verify SQL Server LocalDB is installed: `sqllocaldb info` should list `MSSQLLocalDB`.
- Check `ConnectionStrings:DefaultConnection` in the active configuration file.
- Startup runs `Database.MigrateAsync()`; SQL Server must be reachable and the configured account must be allowed to create or update the database.
- Check `appsettings.{Environment}.json` and environment variables for overrides.

### Cannot sign in

- Confirm the database initialized successfully; startup seeds `admin@example.com` / `Admin@123` only if that account is missing.
- Check for extra whitespace in the email; the login handler trims the email before `LoginAsync`.
- Ensure the user has a role assigned if role-restricted screens are expected to appear.

### Synchronization fails or stalls

- Confirm `ConnectionStrings:OnlineConnection` is set to a reachable SQL Server database.
- The startup sync runs only if the ICMP ping to `www.google.com` succeeds. A failed ping puts the app into offline mode even if the online database is reachable.
- Sync retries three times and then continues with local data; use **Sync data** in the main window to retry manually.
- Online migrations are not applied at startup. Apply them to the online database before syncing a new schema.

### Excel import reports errors

- Download a fresh template and keep the required header row and column names.
- Ensure the required columns (`First Name`, `Last Name`, `Gender`, `Marital Status`) are present and any phone or contact numbers entered are 10 digits after normalization.
- Check for duplicate phone numbers or emails already in the database or repeated within the sheet.
- Use valid dates such as `15/03/1990` and allowed enum values from the template's `Instructions` sheet.
- Only `Ready` rows are imported. Fix error rows and choose the file again to refresh the preview.

### PDF or Excel export fails

- Make sure the destination file is not open in another program.
- Choose a folder where the current user has write permission.
- For reports, generate the report before clicking **Print to PDF** or **Export to Excel**.

### Theme or UI issues

- The theme toggle applies for the current session only; restarting returns to the default light theme.
- If controls look clipped at a small window size, resize or maximize the window; toolbars wrap and pagination sizes itself to the available grid height.

### Member photos do not sync

- This is expected in the current implementation. Google Drive photo sync is disabled and member photos are stored only on the local machine.

## Contributing

1. Create a branch for your change.
2. Keep changes consistent with the existing code-behind, DI, and XAML style.
3. Do not commit secrets, credentials, or personal member data.
4. If you change the data model, add migrations for both `AttendanceDbContext` and `OnlineAttendanceDbContext` and update the snapshots.
5. Build in Release and verify there are no warnings or errors:

   ```bash
   dotnet build AccraRoadAttendance.sln -c Release --nologo
   ```

6. Exercise the changed screens manually on Windows, including validation, empty states, and related screens that read the same data.
7. Update this README when behavior, configuration, or schema changes.

Run the automated tests for service/calculator changes and describe the manual verification you performed in your pull request.

## License

No `LICENSE` file is included in this repository. The application is maintained for the Church of Christ - Accra-Road Congregation. Contact the congregation for permission before redistributing or reusing the code.

## Support

- **GitHub Issues**: [Helmut-Essien/AccraRoadAttendance issues](https://github.com/Helmut-Essien/AccraRoadAttendance/issues)
- **Church of Christ - Accra-Road Congregation**
  - Location: Y0582, SONATA ST, Amanfro (behind JD Restaurant), Kasoa, Ghana
  - Digital Address: GS-0686-7830
  - P.O. Box: WU 554, Kasoa
  - Phone: 0244265642 / 0244161872
  - Email: archurchofchrist@gmail.com

## Changelog

No formal release history is maintained in the repository. Recent implementation changes reflected in this README include:

- Dashboard **Absent 14+ days** PDF download: saves the on-screen list to a letterhead PDF with name, phone number, zone, address (when recorded), and last attendance date.
- Per-service visitor details (`Visitor` model, `AddServiceVisitors` migrations for local and online contexts): paper Visitors' Form capture with validation, visitor manager/form windows on the attendance page, tombstone-based removal, summary visitor counts derived from active details (legacy manual counts preserved when no details exist), and visitor push/pull/conflict sync coverage.
- Attendance rewrite (default `Absent` preserved): pre-save roll review with 0-present warning/`Save anyway`, bulk actions and keyboard marking, zone filter and richer search, alphabetical roll, save status/audit byline, unsaved-change guard on navigation/logout/exit, and no deletion of historical rows.
- `AttendanceService` extraction with `RecordedByUserId`/`LastModifiedByUserId` audit fields (both contexts migrated via `AddAttendanceAuditFields`), plus 13 xUnit tests and a CI test job.
- Sync hardening: UTC-safe timestamps, pushed/pulled rows marked synced, conflict rule keeps local unsynced edits and reports conflict/failed-row counts.
- Reports: consistent `Members Present` / `Total Attendance` definitions, service-type filter and corrected absentee rules, and offering period-total edge case.
- Member deletion blocked when attendance history exists, with an offer to deactivate instead.
- Member Excel template download and import preview with validation and duplicate rechecks.
- Report Excel export with formula-injection protection.
- Attendance unsaved-change tracking for status edits and service theme edits.
- Member status toggle rollback on failed saves.
- Members toolbar wrapping for narrow windows.
- Dashboard absentee cutoff updated to 14 days with new-member handling.
- Local photo storage in `%LocalAppData%\AccraRoadAttendance\ProfilePictures`; Google Drive photo sync disabled.

---

**The Pillar and Foundation of the Truth** - 1 Timothy 3:15

**Last Updated:** January 2027
