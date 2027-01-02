---
name: accraroad-verify
description: >
  Build and verification rules for AccraRoadAttendance. Use when building,
  running, testing, publishing, or finishing a code change on Windows,
  Visual Studio, or Linux.
---

# Verify

Detect the current OS before choosing a verification path.

## Every change

- Build with `dotnet build AccraRoadAttendance.sln -c Release --nologo` from the repo root, or Rebuild Solution in Visual Studio.
- A finished change leaves the Release build at 0 warnings and 0 errors.
- Keep `EnableWindowsTargeting` so the project can still compile on Linux.
- Run the xUnit tests with `dotnet test AccraRoadAttendance.Tests/AccraRoadAttendance.Tests.csproj -c Release --nologo`. Do not invent a lint or benchmark command; the repo has no lint script or benchmark harness.
- A successful compile is not proof that a screen works.

## Windows

- Run the app with F5 or `dotnet run --project AccraRoadAttendance/AccraRoadAttendance.csproj`.
- After a UI change, exercise the changed screen the way staff would: open it, use the main action, and check the related pages that read the same data.
- Check empty, validation, and error states touched by the change.
- If layout or theme changed, check the minimum window size and both light and dark mode.
- If a database change was made, confirm the app starts and the local migration applies.
- ClickOnce publish is a Windows step, and only when asked. Publish rules are in `accraroad-windows`.

## Linux

- Compile only. WPF, LocalDB, F5, and ClickOnce are not available.
- After a UI or data change, say the screens and database were not exercised.
- Do not use Wine as proof that the app runs.
