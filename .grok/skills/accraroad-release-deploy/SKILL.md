---
name: accraroad-release-deploy
description: >
  Release and ClickOnce deployment rules for AccraRoadAttendance. Use when
  changing GitHub Actions workflows, publishing a GitHub Release, deploying the
  ClickOnce site to GitHub Pages, managing ClickOnce versions and updates,
  prerequisites, or deployed configuration and secrets.
---

# Release and ClickOnce Deployment

## Outcome

A published, non-prerelease GitHub Release is the only production deploy trigger.

- GitHub Pages hosts the ClickOnce site at the stable URL
  `https://helmut-essien.github.io/AccraRoadAttendance/`.
- Installed clients keep updating from that same URL through ClickOnce; the app
  has no custom updater code.
- New users install through `setup.exe`, which installs missing prerequisites.
- The workflow migrates the online database, builds and validates the app, then
  deploys the site.
- No production database credential is written into the published ClickOnce
  payload.

GitHub Releases are the trigger, not the ClickOnce host. ClickOnce needs a
directory tree (`<name>.application` plus `Application Files/...`); GitHub
Release assets are flat files with tag-specific URLs and redirects, so they
cannot serve as `UpdateUrl`/`InstallUrl`.

## Audit baseline (current state)

- `.github/workflows/Deploy to gh-pages.yml` triggers on push to `master` and
  `workflow_dispatch`.
- It uses .NET 8 (`setup-dotnet` and `dotnet-ef 8.*`) while the project targets
  `net10.0-windows` with EF Core 10.0.16.
- It rewrites `AccraRoadAttendance/appsettings.json` with the production
  `OnlineConnection` secret before building. Never carry that step forward.
- It runs `dotnet ef database update --context OnlineAttendanceDbContext ...`
  against production with `--connection <secret>`.
- It publishes with `msbuild /t:Publish /p:PublishProfile=ClickOnceProfile ...
  /p:Revision=<run_number>`. ClickOnce does not use `Revision`; it uses
  `ApplicationVersion` and `ApplicationRevision`.
- It invokes `msbuild` with no project path, adds `.nojekyll`/`.gitattributes`,
  prints `Test-Path` results without failing, and force-pushes
  `AccraRoadAttendance/Installer` to `gh-pages` via `peaceiris/actions-gh-pages`.
- Other workflows are stale or conflicting: `main.yml` uses a placeholder
  project path, `jekyll-gh-pages.yml` deploys a Jekyll site on the `Publish`
  branch, and `TestDeploy` is ignored because it has no `.yml` extension.
- `ClickOnceProfile.pubxml`: `ApplicationVersion=1.0.0.*`,
  `ApplicationRevision=54`, `IsRevisionIncremented=True`, framework-dependent
  (`SelfContained=False`), `InstallUrl`/`PublishUrl` set to the Pages URL,
  no `UpdateUrl` (falls back to `InstallUrl`), `UpdateEnabled=True`,
  `UpdateMode=Foreground`, `UpdateRequired=False`, unsigned manifests
  (`SignManifests=False`), bootstrapper includes
  `.NET Desktop Runtime 10.0 (x64)` and `SQL Server 2019 Express LocalDB`.
- `appsettings.json` (`DefaultConnection` = local LocalDB `AttendanceDb`,
  `OnlineConnection` = empty) is loaded by `App.xaml.cs` with
  `AddJsonFile("appsettings.json")` (not optional), then
  `appsettings.{Environment}.json` (optional), then environment variables.
  In the csproj, both `appsettings.json` and `appsettings.Development.json` are
  marked `ExcludeFromClickOnce=true`. Verify what the published payload
  actually contains before shipping.

## Target decisions

### One pipeline, one trigger

- Replace `Deploy to gh-pages.yml` with a single release workflow, for example
  `.github/workflows/release.yml`.
- Triggers: `release: types: [published]` and `workflow_dispatch` with a
  required release-tag input. Do not deploy on pushes to `master` or feature
  branches, and do not deploy pull requests.
- Skip/fail prereleases so the production channel only receives final releases.
- Add a concurrency group for `github-pages` with `cancel-in-progress: false`.
- Delete or disable `main.yml`, `jekyll-gh-pages.yml`, and `TestDeploy` so no
  other workflow can touch the Pages site.

### Versioning

- Use release tags in one strict format, for example `vMAJOR.MINOR.PATCH`
  (`v1.0.55`).
- Map tag `vMAJOR.MINOR.PATCH` to the four-part ClickOnce version
  `MAJOR.MINOR.PATCH.0`, for example `v1.0.55` -> `1.0.55.0`.
- Override the profile at build time:
  `/p:ApplicationVersion=1.0.55.0 /p:ApplicationRevision=0`.
  Do not use `/p:Revision=...`; do not rely on `IsRevisionIncremented` (that
  updates the profile in Visual Studio, not in CI).
- Before deploying, read the live deployment manifest
  `AccraRoadAttendance.application` from the Pages URL (or the actual root
  manifest name once confirmed) and compare versions. Fail the workflow if the
  target version is less than or equal to the live version. Treat a missing
  first manifest as `0.0.0.0`.
- Validate after publish that the generated root `.application` has exactly the
  expected version. If MSBuild formats the version differently, fix the
  property combination and keep the assertion; never deploy an unexpected
  version.
- Existing installs already carry `1.0.0.54` (from the profile revision).
  The first release through the new scheme must compare higher than whatever is
  actually live; do not reuse a version that was ever deployed.
- Version is decided before the release is created. Never move or reuse a tag
  that already deployed. If a build fails, create the next higher version.

### Pages hosting

Use the official GitHub Pages Actions flow as the default; it avoids pushing a
branch and avoids token-permission guesses:

```yaml
permissions:
  contents: read
  pages: write
  id-token: write
```

- Job environment: `name: github-pages`, `url: ${{ steps.deployment.outputs.page_url }}`.
- Steps: `actions/configure-pages@v5`,
  `actions/upload-pages-artifact@v3` with `path: AccraRoadAttendance/Installer`,
  then `actions/deploy-pages@v4` with `id: deployment`.
- Repository setting: **Settings -> Pages -> Build and deployment -> Source =
  GitHub Actions**. Confirm the optional `github-pages` environment exists and
  is allowed to deploy from the release tag.
- The site URL must stay `https://helmut-essien.github.io/AccraRoadAttendance/`
  to match `InstallUrl`/`PublishUrl`.
- Do not also run a branch-pusher deploy. If `peaceiris/actions-gh-pages` must
  be kept instead, choose it exclusively: set Pages source to the `gh-pages`
  branch, grant `contents: write`, keep `.nojekyll`, and still remove the other
  Pages workflows. Never mix both approaches.
- After deploy, request the live deployment manifest with retries (Pages can
  take a short time to propagate) and assert the live version equals the target
  version and `Application Files/...` for that version is reachable.

### Deployed configuration and secrets

Required secret: `PRODUCTION_CONNECTION_STRING`, used only by the online EF
migration step. Pass it through an environment variable in the workflow step
and via `--connection "$env:PRODUCTION_CONNECTION_STRING"`; never echo it,
never interpolate it into scripts or logs, and fail early if it is empty.

Do not rewrite `appsettings.json` in CI and do not ship a production connection
string in the ClickOnce payload. The site is public; any file published there
can be downloaded by anyone.

Client configuration must be resolved before enabling releases:

1. Confirm whether the installed app starts without `appsettings.json`. The app
   currently loads it as non-optional from the current directory, while the
   csproj excludes it from ClickOnce. Either include a sanitized base
   `appsettings.json` in the ClickOnce payload (LocalDB `DefaultConnection`,
   empty `OnlineConnection`, no secrets; keep `appsettings.Development.json`
   excluded) or make the base file optional in code with safe defaults.
2. Never ship `appsettings.Development.json`, `.pfx` files, publish profiles, or
   any file containing `OnlineConnection` credentials.
3. For church PCs that need online sync, supply the online connection through a
   per-machine/user environment variable `ConnectionStrings__OnlineConnection`
   (environment variables override JSON because `AddEnvironmentVariables` is
   last), or load an optional external config from a stable location such as
   `%ProgramData%`/`%LocalAppData%` outside the versioned ClickOnce cache.
   Confirm the chosen approach survives ClickOnce updates and works on a clean
   install. Direct online DB credentials on client machines are still
   extractable; treat that as an interim step, use a least-privilege database
   login, and plan a server-side API if stronger protection is needed.
4. Do not turn on Google Drive photo sync, do not add signing certificates, and
   do not put secrets in the skill, README, workflow, or responses. Rotate any
   credential that was previously committed or exposed. Follow
   `accraroad-security`.

## Workflow specification

Reference shape; adapt names/details only after checking the current repo.

```yaml
name: Release ClickOnce

on:
  release:
    types: [published]
  workflow_dispatch:
    inputs:
      tag:
        description: "Release tag to deploy (for example v1.0.55)"
        required: true
        type: string

permissions:
  contents: read
  pages: write
  id-token: write

concurrency:
  group: github-pages
  cancel-in-progress: false

jobs:
  release:
    if: github.event_name == 'workflow_dispatch' || !github.event.release.prerelease
    runs-on: windows-latest
    environment:
      name: github-pages
      url: ${{ steps.deployment.outputs.page_url }}
    steps:
      - uses: actions/checkout@v4
        with:
          ref: ${{ github.event_name == 'release' && github.event.release.tag_name || inputs.tag }}
          fetch-depth: 1

      - uses: actions/setup-dotnet@v4
        with:
          dotnet-version: "10.0.x"

      - uses: microsoft/setup-msbuild@v2

      # Resolve tag -> version (regex ^v(\d+)\.(\d+)\.(\d+)$, version M.m.p.0),
      # compare with live manifest, and expose outputs.
      - name: Resolve and guard version
        id: version
        shell: pwsh
        run: |
          # Validate the tag, build the four-part version, fetch the live
          # manifest, and throw if target <= live. Write outputs for later steps.

      - name: Restore
        run: dotnet restore AccraRoadAttendance.sln

      - name: Build
        run: dotnet build AccraRoadAttendance.sln -c Release --no-restore --nologo

      - name: Install dotnet-ef
        run: dotnet tool install --global dotnet-ef --version 10.0.16

      - name: Migrate online database
        shell: pwsh
        env:
          PRODUCTION_CONNECTION_STRING: ${{ secrets.PRODUCTION_CONNECTION_STRING }}
        run: |
          if ([string]::IsNullOrWhiteSpace($env:PRODUCTION_CONNECTION_STRING)) {
            throw "Missing PRODUCTION_CONNECTION_STRING secret."
          }
          dotnet ef database update --context OnlineAttendanceDbContext `
            --connection "$env:PRODUCTION_CONNECTION_STRING" `
            --project AccraRoadAttendance/AccraRoadAttendance.csproj `
            --startup-project AccraRoadAttendance/AccraRoadAttendance.csproj `
            -- --environment Production

      - name: Publish ClickOnce
        shell: pwsh
        run: |
          Remove-Item -Recurse -Force "AccraRoadAttendance\Installer" -ErrorAction SilentlyContinue
          msbuild "AccraRoadAttendance\AccraRoadAttendance.csproj" `
            /t:Publish `
            /p:Configuration=Release `
            /p:PublishProfile=ClickOnceProfile `
            /p:ApplicationVersion=${{ steps.version.outputs.version }} `
            /p:ApplicationRevision=0

      - name: Validate publish output
        shell: pwsh
        env:
          PRODUCTION_CONNECTION_STRING: ${{ secrets.PRODUCTION_CONNECTION_STRING }}
          EXPECTED_VERSION: ${{ steps.version.outputs.version }}
        run: |
          # Fail (throw) unless Index.html, setup.exe, one root *.application,
          # Application Files/<name>_<version>/ and the expected manifest
          # version/deploymentProvider URL all exist.
          # Fail if the secret value appears in any published file, scanning
          # without printing the value or matching lines.

      - uses: actions/configure-pages@v5
      - uses: actions/upload-pages-artifact@v3
        with:
          path: AccraRoadAttendance/Installer
      - id: deployment
        uses: actions/deploy-pages@v4

      - name: Verify live deployment
        shell: pwsh
        run: |
          # Retry GET of the live deployment manifest and assert its version
          # equals EXPECTED_VERSION. Fail the job if it does not converge.
```

Sequencing and safety rules:

- Restore and build must pass before the production migration; a broken commit
  must not change production.
- The migration step migrates only `OnlineAttendanceDbContext`; the app applies
  local `AttendanceDbContext` migrations on each client at startup.
- Keep online migrations backward compatible with the currently deployed
  client. Users may keep running the old version until they accept the update.
  Prefer additive/expand-contract changes and do not use destructive migrations
  in the same release that requires the new client.
- If migration succeeds but publish/deploy fails, fix forward with a new higher
  version. Do not roll back the database by hand.
- The publish folder must be empty before publishing and must be the only thing
  uploaded as the Pages artifact.
- Delete the old `Validate Output Structure` pattern that only prints `True`;
  every assertion must throw on failure.
- Do not run production migrations on pull requests, forks, or untrusted
  events.
- `dotnet-ef` must match the EF Core tooling line in the csproj (`10.0.16`
  today; use `10.*` only if the exact tool version is unavailable).

## ClickOnce profile rules

- Keep `InstallUrl` and `PublishUrl` at
  `https://helmut-essien.github.io/AccraRoadAttendance/`. Existing installs
  have this URL baked in; changing it breaks update continuity and forces a
  reinstall.
- Keep `ProductName` (`Church Of Christ Attendance System`), `PublisherName`
  (`HelmutCode`), `PublishProtocol=ClickOnce`, `SelfContained=False`,
  `PublishSingleFile=False`, `MapFileExtensions=True`, and framework-dependent
  output.
- Keep `UpdateEnabled=True`, `UpdateMode=Foreground`, `UpdateRequired=False`.
  Foreground checks the manifest from `InstallUrl` (no separate `UpdateUrl` is
  set) before the UI starts and prompts when a newer version exists; the user
  may decline because updates are not required. `UpdateUrl` may be set
  explicitly to the same stable URL for clarity; never point it anywhere else.
- Keep the bootstrapper packages for `.NET Desktop Runtime 10.0 (x64)` and
  `SQL Server 2019 Express LocalDB`. Prerequisites are only installed by
  `setup.exe` on first install; ClickOnce updates do not reinstall them. If
  prerequisites change later, test a fresh `setup.exe` install and decide how
  existing users get the prerequisite.
- Prerequisite downloads normally come from vendor locations, not from the
  `Installer` folder. If target PCs are offline, either preinstall them or
  change the bootstrapper layout and test both fresh install and update.
- Leave `SignManifests=False` unless asked. Enabling signing/certificates is a
  separate decision; test that an existing unsigned install still updates if
  signing is introduced.
- `ClickOnceProfile2.pubxml` is not used by the release workflow. Do not use it
  or commit the temporary `.pfx` it references.
- Do not change the profile's revision logic to "make CI work"; the release
  workflow overrides `ApplicationVersion`/`ApplicationRevision`.

## Release procedure

1. Run the verification checklist locally on Windows.
2. Choose a version higher than the live ClickOnce version (for example
   `v1.0.55`).
3. Tag the tested commit and publish a **non-prerelease** GitHub Release. Draft
   releases do not trigger deployment.
4. Watch the `Release ClickOnce` workflow: build -> version guard -> online
   migration -> ClickOnce publish -> output validation -> Pages deploy -> live
   manifest check.
5. Existing users launch the app; ClickOnce checks the deployment manifest at
   the stable Pages URL, prompts, downloads changed files, installs side by side
   in the ClickOnce cache, starts the new version, and the app applies local
   migrations.
6. New users open the Pages URL and run `setup.exe`; the bootstrapper installs
   missing prerequisites, then ClickOnce installs per-user and creates the Start
   Menu entry.
7. Optional: attach a zip of the full `Installer` output to the GitHub Release
   for offline/manual installs. A lone `setup.exe` asset is not enough without
   the adjacent `Application Files` tree. Do not treat Release assets as the
   update source.

## Implementation plan

Work in this order; do not enable the new workflow until the earlier checks
pass.

1. **Audit and cleanup**
   - Confirm the live ClickOnce version and deployment manifest filename.
   - Confirm GitHub Pages current source/build settings and environment.
   - Remove/disable `main.yml`, `jekyll-gh-pages.yml`, and `TestDeploy`.
   - Identify and rotate previously exposed credentials; reference
     `accraroad-security`.
2. **App configuration readiness**
   - Decide and test how `appsettings.json` reaches installed clients and how
     per-client `OnlineConnection` is supplied. Keep production credentials out
     of the ClickOnce payload.
   - Verify no dev config, PFX, or secret enters `AccraRoadAttendance/Installer`.
3. **Versioning**
   - Adopt the `vMAJOR.MINOR.PATCH` release-tag convention.
   - Implement tag validation, live-version guard, and manifest version
     assertion. Confirm the exact MSBuild properties produce the expected
     four-part version.
4. **Workflow**
   - Rewrite deployment as release-triggered, .NET 10/EF 10, official Pages
     Actions, explicit project path, strict validation, secret only in the
     migration step.
   - Ensure a clean publish folder before publishing.
5. **GitHub repository settings**
   - Set Pages source to GitHub Actions (or the single chosen alternative).
   - Confirm `PRODUCTION_CONNECTION_STRING` secret exists and is current.
   - Confirm environment protection/permissions allow the release job.
6. **Test on Windows**
   - Run the local publish commands with the target version and inspect the
     manifests.
   - Test the workflow in a fork or staging Pages setup before the first real
     release if possible.
7. **Docs and skills**
   - Update README deployment/release sections and the `accraroad-windows`
     skill once the new workflow is live. Keep `accraroad-verify` as the build
     gate.

## Verification checklist

Build/static:

- `dotnet build AccraRoadAttendance.sln -c Release --nologo` passes with 0
  warnings and 0 errors.
- Workflow YAML parses and has only the intended triggers; no stale workflows
  remain.
- `msbuild` publish uses an explicit project path and produces root
  `AccraRoadAttendance.application`, `setup.exe`, `Index.html`, and
  `Application Files/AccraRoadAttendance_<version>/...`.
- Root deployment manifest version equals the tag-derived version and its
  `deploymentProvider`/codebase points to the stable Pages URL.
- A same-or-lower target version fails before migration/deploy.
- Secret scan of `AccraRoadAttendance/Installer` finds no production connection
  string; `appsettings.Development.json`, `.pfx`, and publish profiles are
  absent.
- Installed app payload contains valid client config per the chosen approach.

Clean-machine install:

- Windows VM with .NET 10 Desktop Runtime and LocalDB absent.
- Run `setup.exe` from the Pages URL; prerequisites install (UAC/admin may be
  required); app launches, local migrations apply, default admin login works or
  is replaced.
- If online sync is configured, sync works; if not, the app still starts and
  sync fails cleanly/offline.

Update path:

- VM with the previously published version installed.
- Publish/next release with a higher version.
- Launch old app online: foreground update prompt appears; accepting updates and
  starts the new version; local migration applies; declining still starts the
  old version.
- Re-launch after update sees no prompt.
- Prerequisites are not reinstalled by the update; confirmed expected.

Post-deploy:

- Live Pages manifest shows the target version and `Application Files` path is
  reachable.
- Workflow logs do not reveal the production connection string.
- Online database shows the new migration applied; rerunning is idempotent.

## Do not

- Do not deploy directly from push to `master`, pull requests, or feature
  branches.
- Do not use GitHub Release asset URLs as `UpdateUrl`/`InstallUrl`.
- Do not use `/p:Revision=...` or trust `IsRevisionIncremented` in CI.
- Do not rewrite `appsettings.json` with production secrets or publish any
  secret.
- Do not change `InstallUrl`, `ProductName`, `PublisherName`, or product
  identity without planning a reinstall/migration for existing users.
- Do not make the app self-contained, remove bootstrapper prerequisites, enable
  signing, or wire Google Drive unless explicitly asked.
- Do not mix branch-push Pages deployment with Actions artifact Pages
  deployment.
- Do not use `Test-Path` as validation without throwing on failure.
- Do not run production database migrations from untrusted or PR-triggered
  runs.
- Do not reproduce credentials from `appsettings.Development.json`,
  `GoogleDriveService.cs`, or any config in this skill or anywhere else.

## Related skills

- `accraroad-security` for secrets, connection strings, signing, and photos.
- `accraroad-data` for local vs online contexts and migration rules.
- `accraroad-windows` for Windows/Visual Studio build and manual publish.
- `accraroad-verify` for the Release build gate.
