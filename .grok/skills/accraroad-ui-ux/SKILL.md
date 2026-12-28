---
name: accraroad-ui-ux
description: >
  UI and UX rules for AccraRoadAttendance WPF screens. Use when changing
  windows, pages, dialogs, DataGrids, layout, buttons, forms, keyboard
  behavior, or user-facing messages in this church attendance app.
  Visual tokens and styles are in accraroad-design-system.
---

# UI/UX

Colors, type, radius, named styles, and theme brushes are in `accraroad-design-system`.

## Layout

- The main window can be maximized. Shell size and chrome are in `accraroad-design-system`.
- Toolbars with several actions must wrap. Place actions and filters so they stay usable at the minimum window width.
- Long forms keep Save and Cancel reachable without scrolling past the whole form.
- XAML `d:DesignWidth` and `d:DesignHeight` are designer sizes, not the runtime window size.

## Interaction

- Destructive or irreversible actions ask for confirmation: delete, deactivate, logout, exit, discard unsaved attendance.
- Icon-only buttons have a tooltip.
- Dialogs set `Owner` and `CenterOwner`. The default button saves. Cancel and Escape close without saving.
- Put initial focus on the first field of a dialog or login form.
- Login: Enter in the email field moves to the password field. Enter in the password field signs in. Show a busy state while sign-in is running.
- Show a clear success or error message. Error wording rules are in `accraroad-security`.
- Dates shown to staff use `dd/MM/yyyy`. Money uses `en-GH`.
- Login field `txtUsername` is the account email. Keep email wording on login.
- Member and attendance behavior is defined in `accraroad-domain`. The screen must make that behavior visible: current filter, search results, empty results, and unsaved attendance state.
- A disabled control stays visible and looks disabled. Do not hide the attendance grid merely because no service is selected; the existing page disables it until date and service are both set.

## Forms

- Keep Add and Edit member forms aligned with the validation in `accraroad-domain`.
- Show field errors next to the field, and block save while the form is invalid.
- Enum combo boxes show the display name, not the raw enum identifier.
- Back and Cancel return through `INavigationService`, not by opening a second main window.
