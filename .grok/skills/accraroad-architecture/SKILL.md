---
name: accraroad-architecture
description: >
  Architecture rules for AccraRoadAttendance. Use when adding pages, services,
  navigation, dependency injection, windows, startup, or changing how the WPF
  app is structured for Visual Studio or the command line.
---

# Architecture

- Single WPF project targeting `net10.0-windows`. Nullable and implicit usings are enabled.
- Composition root is `App.xaml.cs` `BuildHost`. Register every new window, page, and service there.
- Configuration loads `appsettings.json`, then `appsettings.{Environment}.json`, then environment variables. The Visual Studio launch profile sets the environment to Development.
- Pages are transient `UserControl`s. `NavigationService` creates a DI scope per navigation and disposes the previous scope.
- Navigate with `INavigationService`. The implementation lives in `Services/INavigationService.cs`. There is no separate `NavigationService.cs`.
- A page that receives an object implements `IParameterReceiver`. `MemberDetails`, and any new details page, must do this.
- Top-level pages are opened from `MainWindow` navigation. Role checks for those pages are in `accraroad-security`.
- Keep the current code-behind style. Do not introduce a new MVVM framework unless asked.
- Keep each `.xaml` paired with its `.xaml.cs`, and keep `x:Class` equal to the code-behind class.
- Put reusable non-UI logic in `Services`, as `MemberImportService` does. Do not bury a second copy of the same rules in a window.
- UI database access uses the local context. Context and migration rules are in `accraroad-data`.
- New converters used by more than one page are registered in `App.xaml`.
- Startup order stays: logo splash, host and local migrate, splash sync screen, login, main window.
- `ShutdownMode` starts as explicit shutdown so the splash can close without exiting, then returns to close-on-last-window.
- Unhandled UI exceptions show a short message and are marked handled. Do not replace that with a stack-trace dialog.
