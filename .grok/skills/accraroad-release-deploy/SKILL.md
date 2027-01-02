---
name: accraroad-release-deploy
description: >
  Release and ClickOnce deployment rules for AccraRoadAttendance. Use when
  changing GitHub Actions workflows, deploying from master, deploying the
  ClickOnce site to GitHub Pages, managing ClickOnce versions and updates,
  prerequisites, or deployed configuration and secrets.
---

# Release and ClickOnce Deployment

## Outcome

A push to `master` (or a manual `workflow_dispatch`) is the production deploy
trigger. ClickOnce version comes from the committed publish profile.

- GitHub Pages hosts the ClickOnce site at the stable URL
  `https://helmut-essien.github.io/AccraRoadAttendance/`.
- Installed clients keep updating from that same URL through ClickOnce; the app
  has no custom updater code.
- New users install through `setup.exe`, which installs missing prerequisites.
- The workflow reads the profile version, migrates the online database, builds
  and validates the app, then deploys the site.
- By owner request, `PRODUCTION_CONNECTION_STRING` is injected into published
  `appsettings.json` so church PCs can sync. That file is public on Pages.

GitHub Pages is the ClickOnce host, not GitHub Releases. ClickOnce needs a
directory tree (`<name>.application` plus `Application Files/...`); GitHub
Release assets are flat files with tag-specific URLs and redirects, so they
cannot serve as `UpdateUrl`/`InstallUrl`.

## Current pipeline

- Production deploy is `.github/workflows/release.yml` only. Triggers: push to
  `master` and `workflow_dispatch`. There is no deploy on pull requests or
  feature branches. GitHub Release tags do not choose the ClickOnce version.
- Compile-only CI is `.github/workflows/ci.yml` on `pull_request` and push to
  `master`. It restores and Release-builds with .NET `10.0.x` on
  `ubuntu-latest`. It does not migrate, publish, or deploy.
- Runner is `windows-latest` with .NET SDK `10.0.x`, `dotnet-ef` `10.0.16`
  restored from `.config/dotnet-tools.json` via `dotnet tool restore`, and
  `microsoft/setup-msbuild@v2`. Pages deploy uses
  `actions/configure-pages@v5`, `actions/upload-pages-artifact@v3`, and
  `actions/deploy-pages@v4`.
- ClickOnce version is `ApplicationVersion` plus `ApplicationRevision` in
  `ClickOnceProfile.pubxml` (`1.0.0.*` and revision `56` → `1.0.0.56`). Bump
  `ApplicationRevision` in git before each deploy. `IsRevisionIncremented` is
  `False`; CI does not increment. The job fails if that version is less than or
  equal to the live manifest.
- `PRODUCTION_CONNECTION_STRING` is used by `dotnet ef database update
  --context OnlineAttendanceDbContext` and, by owner request, injected into
  `appsettings.json` on the runner immediately before ClickOnce publish. The
  committed `appsettings.json` keeps an empty `OnlineConnection`. The published
  Pages payload contains the online connection string.
- After publish, `ClickOnceWeb/index.html` is copied to `Installer/index.html`
  with `{{CLICKONCE_VERSION}}` replaced. Validation throws if required files,
  the manifest version, or the Pages `deploymentProvider` URL are wrong, if
  published `OnlineConnection` is empty, or if the production secret appears
  outside `appsettings.json`.
- Committed `appsettings.json` has LocalDB `DefaultConnection` and empty
  `OnlineConnection`. Publish injects the secret into `OnlineConnection`.
  `appsettings.Development.json` and `launchSettings.json` use
  `CopyToPublishDirectory=Never`. SDK ClickOnce ignores `ExcludeFromClickOnce`.
- Live Pages check (2026-12-30):
  `https://helmut-essien.github.io/AccraRoadAttendance/AccraRoadAttendance.application`
  is still version `1.0.0.54`, `tfm` `net8.0`, `setup.exe` present, `index.html`
  absent. `appsettings.json.deploy` and `appsettings.Development.json.deploy`
  on that build contain an `OnlineConnection` password. Rotate that credential
  before the first `release.yml` deploy. The next ClickOnce version must be
  greater than `1.0.0.54`.
- `ClickOnceProfile.pubxml`: `ApplicationVersion=1.0.0.*`,
  `ApplicationRevision=56`, `IsRevisionIncremented=False`, framework-dependent
  (`SelfContained=False`), `InstallUrl`/`PublishUrl` set to the Pages URL,
  no `UpdateUrl` (falls back to `InstallUrl`), `UpdateEnabled=True`,
  `UpdateMode=Foreground`, `UpdateRequired=False`, unsigned manifests
  (`SignManifests=False`), bootstrapper includes
  `.NET Desktop Runtime 10.0 (x64)` and `SQL Server 2019 Express LocalDB`.
- `appsettings.json` is loaded by `App.xaml.cs` with `AddJsonFile` (not
  optional), then `appsettings.{Environment}.json` (optional), then environment
  variables. Installed clients get `OnlineConnection` from the injected
  published `appsettings.json`.

## Target decisions

### One pipeline, one trigger

- Keep a single production workflow: `.github/workflows/release.yml`.
- Triggers: push to `master` and `workflow_dispatch`. Do not deploy pull
  requests or feature branches.
- Keep the concurrency group `github-pages` with `cancel-in-progress: false`.
- Keep `.github/workflows/ci.yml` as compile-only on pull requests and `master`.
  Do not add another workflow that deploys GitHub Pages.

### Versioning

- Version source is `ClickOnceProfile.pubxml`. Keep `ApplicationVersion` as
  `1.0.0.*` and bump `ApplicationRevision` in git before each deploy (live
  clients are `1.0.0.55`; next is `56` → ClickOnce `1.0.0.56`).
- Keep `IsRevisionIncremented` `False`. Visual Studio and CI both publish the
  committed revision. Do not use `/p:Revision=...` or override
  `ApplicationVersion` / `ApplicationRevision` in the workflow.
- Before migrating, read the live deployment manifest
  `AccraRoadAttendance.application` from the Pages URL and compare versions.
  Fail the workflow if the profile version is less than or equal to the live
  version. A 404 uses floor `1.0.0.54` so existing clients cannot be
  downgraded while Pages is empty. A 200 body that is not a ClickOnce manifest
  fails the job.
- Validate after publish that the generated root `.application` has exactly the
  version resolved from the profile. If MSBuild formats it differently, fix
  the profile; never deploy an unexpected version.
- Do not reuse a revision that was already deployed. If a build fails after
  migration, bump `ApplicationRevision` again and merge.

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
  is allowed to deploy from `master`.
- The site URL must stay `https://helmut-essien.github.io/AccraRoadAttendance/`
  to match `InstallUrl`/`PublishUrl`.
- Do not also run a branch-pusher deploy. If `peaceiris/actions-gh-pages` must
  be kept instead, choose it exclusively: set Pages source to the `gh-pages`
  branch, grant `contents: write`, keep `.nojekyll`, and still remove the other
  Pages workflows. Never mix both approaches.
- After deploy, request the live deployment manifest with retries (Pages can
  take a short time to propagate) and assert the live version equals the target
  version and `Application Files/...` for that version is reachable.
- Keep `.nojekyll` in the published folder so Jekyll does not drop ClickOnce
  files.

### Landing page

Source of truth: `ClickOnceWeb/index.html` at the repo root (outside the WPF
project so it is not compiled or included in the ClickOnce payload).

- After MSBuild publish, copy it to `AccraRoadAttendance/Installer/index.html`
  (lowercase). GitHub Pages serves `/` from that name. `windows-latest` is
  case-insensitive, so a second `Index.html` is the same file; do not require
  both.
- Download links use `a.button:focus-visible` (3px outline, offset 3px;
  white on the primary button, `--sidebar-dark` on the secondary).
- Replace `{{CLICKONCE_VERSION}}` with the `assemblyIdentity` version from the
  root `*.application` manifest.
- Primary download is `setup.exe` (prerequisites plus first install). Secondary
  is `AccraRoadAttendance.application` (ClickOnce when the runtime and LocalDB
  are already installed). Do not link into `Application Files/` for a manual
  download.
- Fail the job if `ClickOnceWeb/index.html`, `Installer/index.html`,
  `Installer/setup.exe`, or the root `*.application` is missing.
- The page is extra; keep `InstallUrl`/`PublishUrl` on the Pages root so
  existing installs still update from `AccraRoadAttendance.application`.
- Do not rely on `CreateWebPageOnPublish` / `WebPageFileName` in CI. Visual
  Studio may emit `Index.html`; the workflow overwrites the landing page from
  `ClickOnceWeb/index.html`.

### Deployed configuration and secrets

Required secret: `PRODUCTION_CONNECTION_STRING`. Pass it through an environment
variable. Call `dotnet ef` with a PowerShell argument array so `--connection`
is one argv element. Immediately before publish, JSON-escape it and replace the
empty `"OnlineConnection": ""` placeholder in `appsettings.json` on the runner
(do not commit that rewrite). Never echo the value. Fail early if it is empty.
The ClickOnce payload will contain this string so church PCs can sync; GitHub
Pages is public.

Client configuration:

1. Commit `appsettings.json` with LocalDB `DefaultConnection` and empty
   `OnlineConnection`. Keep `appsettings.Development.json` and
   `launchSettings.json` at `CopyToPublishDirectory=Never`.
2. Inject `PRODUCTION_CONNECTION_STRING` into `OnlineConnection` on the runner
   before publish. Do not commit the filled file.
3. Never ship `appsettings.Development.json`, `.pfx` files, or publish profiles.
4. Do not turn on Google Drive photo sync, do not add signing certificates, and
   do not put secrets in the skill, README, workflow, or responses. Follow
   `accraroad-security`.

## Workflow specification

The runnable workflow is `.github/workflows/release.yml`. Edit that file and
keep this skill aligned with its behavior.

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
- Every publish assertion must throw on failure.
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
- Keep `IsRevisionIncremented` `False`. Bump `ApplicationRevision` in git
  before each `master` deploy. The workflow publishes that committed number.

## Release procedure

1. Run the verification checklist locally on Windows.
2. Set `ApplicationRevision` in `ClickOnceProfile.pubxml` higher than the live
   ClickOnce version (next: `56` for `1.0.0.56`).
3. Merge that commit to `master`, or run **Release ClickOnce** with
   `workflow_dispatch` on `master`.
4. Watch the `Release ClickOnce` workflow: version guard (from profile) ->
   build -> online migration -> ClickOnce publish -> output validation -> Pages
   deploy -> live manifest check.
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
   - Stale Pages workflows are removed. Confirm GitHub Pages **Source =
     GitHub Actions** and the `github-pages` environment.
   - Rotate previously exposed credentials; reference `accraroad-security`.
2. **App configuration readiness**
   - `appsettings.json` is included in ClickOnce. The runner injects
     `OnlineConnection` from `PRODUCTION_CONNECTION_STRING` before publish.
   - Verify no dev config or PFX enters `AccraRoadAttendance/Installer`.
     `OnlineConnection` in published `appsettings.json` is expected.
3. **Versioning**
   - Next `master` deploy must have `ApplicationRevision` greater than live
     `1.0.0.55` (profile is currently `56`).
4. **Workflow**
   - Keep `.github/workflows/release.yml` as the only Pages deploy (`master`
     and `workflow_dispatch`). Do not add `peaceiris/actions-gh-pages` alongside
     `deploy-pages`.
5. **GitHub repository settings**
   - Set Pages source to GitHub Actions.
   - Confirm `PRODUCTION_CONNECTION_STRING` secret exists and is current.
   - Confirm environment protection/permissions allow the `master` deploy.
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
  `AccraRoadAttendance.application`, `setup.exe`, and
  `Application Files/AccraRoadAttendance_<version>/...`. The job then copies
  `ClickOnceWeb/index.html` to `Installer/index.html`.
- After deploy, `https://helmut-essien.github.io/AccraRoadAttendance/` serves
  the landing page, and `/setup.exe` and `/AccraRoadAttendance.application`
  are reachable.
- Root deployment manifest version equals the profile-derived version and its
  `deploymentProvider`/codebase points to the stable Pages URL.
- A same-or-lower target version fails before migration/deploy.
- Published `appsettings.json` contains `OnlineConnection` from the secret.
  `appsettings.Development.json`, `.pfx`, and publish profiles are absent. The
  secret must not appear in `index.html` or other payload files.
- Installed app payload contains valid client config per the chosen approach.

Clean-machine install:

- Windows VM with .NET 10 Desktop Runtime and LocalDB absent.
- Run `setup.exe` from the Pages URL; prerequisites install (UAC/admin may be
  required); app launches, local migrations apply, default admin login works or
  is replaced.
- After a successful release, installed clients load `OnlineConnection` from
  published `appsettings.json` and can sync. A local run without the injected
  file still starts; sync fails cleanly when the string is empty.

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

- Do not deploy pull requests or feature branches. Production deploys from
  `master` and `workflow_dispatch` only.
- Do not use GitHub Release asset URLs as `UpdateUrl`/`InstallUrl`.
- Do not use `/p:Revision=...` or `IsRevisionIncremented` to invent a version
  in CI. Publish the committed `ApplicationRevision`.
- Do not commit a rewritten `appsettings.json` with `OnlineConnection` filled
  in. Inject only on the runner. Do not echo the secret.
- Do not change `InstallUrl`, `ProductName`, `PublisherName`, or product
  identity without planning a reinstall/migration for existing users.
- Do not make the app self-contained, remove bootstrapper prerequisites, enable
  signing, or wire Google Drive unless explicitly asked.
- Do not mix branch-push Pages deployment with Actions artifact Pages
  deployment.
- Do not use `Test-Path` as validation without throwing on failure.
- Do not rely on `CreateWebPageOnPublish` for the GitHub Pages landing page.
- Do not run production database migrations from untrusted or PR-triggered
  runs.
- Do not reproduce credentials from `appsettings.Development.json`,
  `GoogleDriveService.cs`, or any config in this skill or anywhere else.

## Related skills

- `accraroad-security` for secrets, connection strings, signing, and photos.
- `accraroad-data` for local vs online contexts and migration rules.
- `accraroad-windows` for Windows/Visual Studio build and manual publish.
- `accraroad-verify` for the Release build gate.
