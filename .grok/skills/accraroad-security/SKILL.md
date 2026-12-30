---
name: accraroad-security
description: >
  Security and privacy rules for AccraRoadAttendance. Use when changing login,
  users, roles, secrets, connection strings, member personal data, Excel
  export, photos, sync, ClickOnce signing, or error messages.
---

# Security

- Do not copy connection strings with passwords, Drive keys, passphrases, certificate passwords, or other secrets into replies, skills, commits, logs, or new source files.
- Do not add a new hardcoded account, password, or API secret.
- Prefer user secrets or environment-specific config over a committed password. The project already has a user-secrets id.
- `appsettings.Development.json` can override the database connection on a developer machine. Do not print that file's secrets, and do not commit new secrets into it.
- `CurrentUserService` is the session. A new admin-only action checks `IsInRole("Admin")` in the handler, not only by hiding a button.
- User management stays Admin-only.
- User-facing errors show a short message. Do not show stack traces or raw exception dumps.
- Member phones, emails, addresses, and family contacts are personal data. Do not write them to logs.
- Excel export prefixes cell text that starts with `=`, `+`, `-`, `@`, tab, or carriage return.
- Google Drive upload is not registered in DI. Do not turn on public photo links or wire Drive unless asked.
- `OnlineConnection` in git is empty. The ClickOnce release injects `PRODUCTION_CONNECTION_STRING` at publish so installed clients can sync; that payload is public on GitHub Pages. Sync must still fail cleanly when the string is empty (local runs without the secret).
- Do not commit local database files, publish output, or signing certificates.
- ClickOnce manifests are currently unsigned. Do not add a certificate or password to the repo unless asked.
