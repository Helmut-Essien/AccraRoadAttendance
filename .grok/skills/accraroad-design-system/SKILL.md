---
name: accraroad-design-system
description: >
  Visual design system for AccraRoadAttendance. Use when changing colors,
  typography, spacing, radius, icons, cards, buttons, grids, chrome, theme,
  or the look of any WPF screen in this church attendance app.
---

# Design system

The look comes from MaterialDesignThemes 5.2.1 plus the named styles in `AccraRoadAttendance/App.xaml`. Match the screen being edited. Reuse those styles for a new control of the same kind.

Source of truth is `App.xaml`, `Views/MainWindow.xaml`, and the page XAML. Interaction rules stay in `accraroad-ui-ux`.

## Theme

- `BundledTheme` starts Light, Primary Blue, Secondary Lime. Defaults come from `MaterialDesign2.Defaults.xaml`.
- Page surfaces and text use dynamic brushes: `MaterialDesignPaper`, `MaterialDesignBackground`, `MaterialDesignBody`, `MaterialDesignBodyLight`, `MaterialDesignDivider`.
- Grid row hover uses `MaterialDesignDataGridRowHoverBackground`. Selection uses `MaterialDesign.Brush.DataGrid.Selected`. `MaterialDesignSelection` is not a brush in 5.2.1.
- Primary actions that use the Material blue set `Background` to `PrimaryHueMidBrush` and `Foreground` to White.
- The theme toggle is `MaterialDesignSwitchToggleButton`. It lasts for the current run only.
- The sidebar has a full-width light brand header (`SidebarBrandPanel`, `SidebarBrandBackgroundBrush`, `SidebarBrandBorderBrush`) above the purple/dark navigation items. The transparent color logo (`AppImages/CLogoc.png`, `SidebarLogoSource`) sits directly on that header without a floating box.
- Login and splash show `AppLogoSource` directly on the themed surface: `CLogoc.png` in light mode and the white transparent `CLogocWhite.png` in dark mode, so no logo plaque/box is needed.
- After a theme or layout change, check light and dark mode. The check itself is in `accraroad-verify`.

## Shell

- Main window: custom chrome, `WindowStyle` None, default 1180x760, minimum 960x640, caption height 56, resize grip.
- Outer card: margin 5, elevation Dp4, paper background, corner radius 15.
- Sidebar: width 220, background `#623ed0`, corner radius `15,0,0,15`. Logo height 88, margin `16,16,16,8`.
- Sidebar items use `menuButton`: height 42, margin `10,4`, radius 8, white label. The style font is 14; the label `TextBlock` is 15. Icon is `materialDesign:PackIcon` 22x22, margin `8,0,10,0`, white.
- Menu hover `#7B5CD6`. Active item sets `Tag="Active"` and background `#4A2FB8`.
- Title bar text is 20 SemiBold, `MaterialDesignBody`: "Attendance Management System".
- Chrome buttons use `windowChromeButton` (40x32, radius 4, hover `MaterialDesignDivider`). Close uses `windowCloseButton` (hover `#E53935`, white icon).
- Content host background is `MaterialDesignBackground`.
- Login is a separate 420x680 borderless window. Card radius 15, elevation Dp4, fields width 300, sign-in button height 53, radius 10, `MaterialDesignFlatMidBgButton`.
- Splash is 500x280, card radius 15, church name 20 Bold in `PrimaryHueMidBrush`.

## Type

- Members title: 32 SemiBold.
- Attendance, Reports, and Users titles: 28 SemiBold.
- Add and Edit member titles: 24 Bold, with a 30px `PrimaryHueMidBrush` icon.
- Import dialog title: 22 SemiBold.
- Dashboard section titles: 18 Bold. Summary values: 24 Bold. Summary labels: 14.
- Grid and `DataGridStyle1` text: 13.
- Helper text under a field: 12, `MaterialDesignBodyLight`.
- Chart date labels: 11.
- Titles and body text on themed pages use `MaterialDesignBody`.

## Shape and space

- Page margin is usually `10,2`. Dashboard margin is 20. Dialog content margin is 16.
- Directory and attendance grids sit in a `materialDesign:Card`, elevation Dp4, paper background.
- Dashboard cards use elevation Dp2 and radius 10.
- Pagination bar: paper background, `MaterialDesignDivider` border, elevation Dp4, radius 5, aligned right.
- Search fields on Members set `TextFieldCornerRadius` 7.
- Member list initials chip: 25x25, radius 50, white letter.
- Attendance photo: 65x60, radius 30. Member details photo: 120x120, radius 60. Add/Edit preview: 150x150, radius 5, divider border.
- Chart bars: width 28, `PrimaryHueMidBrush`, radius `4,4,0,0`.

## Controls

Use the style that the same kind of control already uses.

- Sidebar navigation: `menuButton`.
- Members toolbar actions (Add, Import, Download template): `addButton`. Height 35, min width 150, font 13, radius 7, fill `#6741D9`, hover `#7B5CD6`, white text. Leading MahApps icon is 11px.
- Save, report, and form submit actions: `MaterialDesignRaisedButton`, often with `PrimaryHueMidBrush` and white foreground.
- Dialog cancel: `MaterialDesignOutlinedButton`. Dialog confirm: `MaterialDesignRaisedButton`.
- Back on Add, Edit, and Details: `MaterialDesignFlatButton` with a 20px arrow and the label Back.
- Text fields: `MaterialDesignOutlinedTextBox`. Password: `MaterialDesignOutlinedPasswordBox`. Combo: `MaterialDesignOutlinedComboBox`. Date: `MaterialDesignOutlinedDatePicker`. Reports type picker: `MaterialDesignFloatingHintComboBox`.
- Search boxes show the hint and a trailing Magnify icon.
- Directory, attendance, and users grids: `DataGridStyle1`, `DataGridRowStyle1`, `DataGridCellStyle1`, `DataGridColumnHeaderStyle1`. Rows use paper, radius 5, margin `0,4,0,0`, no grid lines, single full-row selection.
- Reports preview and import preview use `MaterialDesignDataGrid` (reports also sets the Material cell and header styles).
- Row actions on Members: `gridEditButton` (`#512DA8`, border `#4A148C`, hover `#673AB7`), `gridDetailsButton` (`#009688`, border `#00796B`, hover `#00E5FF`), `gridRemoveButton` (`#D32F2F`, border `#B71C1C`, hover `#F44336`). Radius 5, padding 5. Icon style `gridButtonIcon` is 12px. Details icon style is `gridDetailsIcon`.
- Users row actions use `MaterialDesignToolButton`. Delete text is `#D32F2F`.
- Paging: `pagingButton`, font 13, radius 5, current and hover `#7950f2` with white text. Icon style `pagingButtonIcon` is 10px. Ellipsis is 15, `MaterialDesignBodyLight`.
- Icons: sidebar and most page chrome use `materialDesign:PackIcon`. Grid and paging icons use MahApps `PackIconMaterial`.

## Existing screen colors

Keep these fills when editing the screen that already uses them. A new page uses the dynamic theme brushes and the named styles above.

- Dashboard Total Members `#2196F3`, Men `#4CAF50`, Women `#F06292`, Last Sunday Attendance `#FFB300`. Card text and icons are white.
- `HyperlinkButtonStyle`, `filterTextBox`, and `CheckBoxStyle1` are defined in `App.xaml` and are unused by the current screens. Current search fields use the outlined Material text box.
- Add and Edit member forms mark a required label with a red `*`, and show a red warning glyph from the page validation template.
