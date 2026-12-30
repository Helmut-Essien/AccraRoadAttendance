---
name: accraroad-windows
description: >
  Windows and Visual Studio rules for AccraRoadAttendance. Use when the repo
  is opened in Visual Studio, or when building, running, debugging, migrating,
  or publishing the WPF app on Windows.
---

# Windows and Visual Studio

- Develop and run this app on Windows with Visual Studio and the .NET desktop workload. The target is `net10.0-windows`, Any CPU, WPF.
- Open `AccraRoadAttendance.sln`. Restore NuGet packages before the first build.
- F5 uses the `AccraRoadAttendance` launch profile. Environment and config loading are in `accraroad-architecture`.
- Running the app needs SQL Server LocalDB, or another SQL Server named by the active connection string. Startup migration rules are in `accraroad-data`.
- Church and staff PCs need the .NET 10 Desktop Runtime and LocalDB. ClickOnce is framework-dependent, not self-contained.
- Design-time EF and migration commands are in `accraroad-data`.
- Publish profiles are `Properties/PublishProfiles/ClickOnceProfile.pubxml` and `ClickOnceProfile2.pubxml`. Both target `net10.0-windows` and publish to `Installer\`.
- Do not publish, sign, or change the install URL unless asked.
- Compile-only CI is `.github/workflows/ci.yml`. Production publish is `.github/workflows/release.yml` on `master` (and `workflow_dispatch`). Bump `ApplicationRevision` in `ClickOnceProfile.pubxml` before each deploy. Pages, versioning, and release rules are in `accraroad-release-deploy`.
- The GitHub Pages install page is `ClickOnceWeb/index.html`. Copy it into `Installer/index.html` after publish.
- README still describes .NET 8 and some features the code does not have. Prefer the project file and these skills over the README.
