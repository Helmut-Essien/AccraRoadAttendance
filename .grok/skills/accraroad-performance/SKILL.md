---
name: accraroad-performance
description: >
  Performance rules for AccraRoadAttendance. Use when changing database
  queries, member lists, attendance loading, dashboard, reports, Excel import
  or export, sync, startup, or any code that can freeze the WPF UI on Windows.
---

# Performance

- Keep database work off repeated UI events. Load a list once, then filter, search, and page in memory.
- Read-only queries use `AsNoTracking`.
- Project only the columns a screen needs when the full entity is not required.
- Do not query the database inside a loop or once per grid row. The dashboard absentee query already does a per-member lookup; do not copy that pattern.
- Do not call `ToList()` on the full member table to compute a count or a single lookup.
- New page loads that hit SQL Server should be async so the window stays responsive. Do not add more synchronous `_context` calls on the UI thread.
- Attendance save stays in one transaction.
- Excel import reads existing phones and emails once, then saves valid members in one `AddRange` and one `SaveChanges`.
- PDF and Excel generation can stay on the click handler only while the result set is a normal church report. If a new export can be large, run the file work off the UI thread and marshal the result back with the dispatcher.
- Sync already runs off the UI thread and reports progress. Keep progress updates on the dispatcher, and do not navigate away as a side effect of sync.
- Update WPF controls only on the UI thread.
- Do not add `Thread.Sleep` or other blocking delays on startup or navigation. Startup already waits one second before migrate; do not add another delay.
- Do not reload the whole page from the database on every keystroke, page change, or grid resize.
- Search that queries SQL Server on each keystroke must cancel the previous query. In-memory search does not need that.
