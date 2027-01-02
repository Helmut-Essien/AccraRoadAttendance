---
name: accraroad-domain
description: >
  Domain rules for AccraRoadAttendance members, attendance, reports, and the
  dashboard. Use when changing member records, Excel import, mark attendance,
  visitors, offering, reports, or absentee lists.
---

# Domain

## Members

- Directory shows Active members by default. Inactive members stay in the database and can be filtered or reactivated.
- Search matches name, other names, phone, email, and zone. Null-check optional fields.
- TEMPORARY (database-aligned) required fields: form and import requiredness mirrors the `Members` table NOT NULL user fields — first name, last name, gender, and marital status. Everything else is optional. Stricter rules are preserved under "Deferred required-field rules" below.
- Form save currently requires only: first name, last name, gender, and marital status. All other fields are optional, including 10-digit phone, date of birth, occupation, education level, nationality, address, next of kin, spouse, baptism, and family member details.
- Email is optional, max 50 characters, and must be unique when present. Optional phone/contact fields must be 10 digits when present; phone numbers and emails must be unique.
- Optional mother, father, spouse, next of kin, and family member contacts must be 10 digits when present.
- Age group uses the full birthday: Child through 12, Teen through 19, Young adult through 35, Adult through 55, otherwise Senior.
- Zones: Galilea, Iron City, Amanfrom, Brigade, Top Town.
- Photos are copied to `LocalApplicationData/AccraRoadAttendance/ProfilePictures`. Import leaves `PicturePath` null.
- Import required columns (4): first name, last name, gender, marital status. The sheet must contain these headers and each row must fill them; duplicate phones/emails are rejected.
- Import save: valid rows are added to Members; rows with issues are saved to `MemberImportStaging` (status Pending) with batch id, source file name/row number, typed values, and validation errors. No row is silently dropped. Members and staging rows are saved in one SaveChanges transaction.
- Re-import safety: rows whose phone/email already belongs to a saved member are marked `Existing` and skipped (not staged). Rows matching an existing Pending row — first by same source file name + row number, then by normalized phone, email, or name + DOB when contact fields are blank — update that pending row one-to-one instead of inserting a duplicate. A row that is now valid resolves the matching pending issue and imports the member, so fixed rows do not leave stale issues behind. New issues use a new staging row. Save result reports imported, new issues, updated existing issues, auto-resolved existing issues, and skipped existing rows.
- Import issues: the Members page shows an "Import issues" button with the pending count when issues exist. The Import issues page lists pending rows; Resolve opens an edit form prefilled from the staging row. Saving runs the same import validation rules against live Members (duplicate phone/email re-checked). A clean row is added to Members and its staging row becomes Resolved; validation errors keep the row Pending, save the edits/errors, and show them in the form. Discard marks the row Discarded after confirmation; Clear all marks every Pending row Discarded after confirmation so the file can be re-imported. Only Pending rows are listed. Download template exports all Pending rows as a re-uploadable `Members` workbook with the same template columns, red-highlights every cell tied to a validation error, and carries a hidden `Import Issue ID` column so re-uploading resolves/updates the original pending rows even if values changed.
- Staging rows are never hard-deleted; keep Pending/Resolved/Discarded history for sync safety. Resolving or discarding updates the staging row instead of deleting it.
- Import optional fields: phone number, date of birth, nationality, address, occupation, education level, next of kin name, next of kin contact, spouse details, baptism details, family-in-church details, and all other template columns (other names, email, membership start date, is active, location, hometown, zone, occupation description, is baptized, baptism date, place of baptism, mother/father name/contact, has family member in church, family member name/contact, role in church, skills, previous congregation). All are nullable in the database.
- Import has no conditional spouse/baptism requirements while alignment is in effect. Married members may omit spouse details, and baptized members may omit baptism date/place. Baptism Date still accepts month/year only (for example 03/2010 or March 2010), stored as the first day of that month. Family member details are optional (10-digit format when present).
- Import blanks: Phone Number, Date of Birth, Nationality, Address, Occupation, Education, Next of Kin, Spouse, Baptism, Family Member, and Email are saved as null; blank Marital Status is an error (required); blank Is Active means Active; blank membership start means today. Placeholder text such as `-`, `--`, `—`, `–`, and `N/A` counts as blank (nullable fields save as null; boolean fields use their defaults). Format rules still apply to values present (10-digit contacts, valid dates, valid enum text, duplicate phone/email checks).
- Import phone numbers are normalized to 10 digits: strip punctuation, turn a 233 prefix into a leading 0, and add a leading 0 to a 9-digit number.
- Import dates accept an Excel date (including cells formatted as short date) or short date text in day/month/year or month/day/year order, with 2- or 4-digit years and `/`, `-`, or `.` separators. Baptism Date additionally accepts month/year only; Date of Birth and Membership Start still require a full date. Blank Is Active means Active. Blank membership start means today.
- A failed member save must leave the tracked entity as it was before the failed edit.

### Deferred required-field rules (saved 2027-01-02, currently disabled)

Keep these intact. They were the stricter rules before temporarily aligning required/optional fields with the `Members` database schema; restore them when asked.

- Form save requires 12 fields: first name, last name, gender, 10-digit phone, date of birth, marital status, occupation, education level, nationality, address, next of kin name, and 10-digit next of kin contact.
- Form conditional rules: married members need spouse name and contact; baptized members need a past baptism date (full date or month/year) and place of baptism; family in church needs family member name and 10-digit contact.
- Import required columns (4): first name, last name, gender, 10-digit phone. The sheet must contain these headers and each row must fill them.
- Import conditional rules: Married needs Spouse Name and 10-digit Spouse Contact; Baptized needs past Baptism Date and Place of Baptism. Family in church does not require family member name/contact; those are optional.
- Email is optional, max 50 characters, and must be unique when present; duplicate phone/email checks and 10-digit/date/enum format rules still apply to values present.
- Import blanks under those rules: Date of Birth/Nationality/Address/Occupation/Education/Next of Kin/Email saved as null; blank Marital Status keeps the enum default (`Married`) without triggering the spouse rule; blank Is Active means Active; blank membership start means today.

## Attendance

- The marking list contains active members only.
- Opening or changing date and service loads saved marks for that date and service. A member with no saved mark starts Absent.
- Changing date or service asks before discarding unsaved marks. No restores the previous date and service.
- Status values are Present, Absent, and Excused. There is no Late status.
- Service types are Sunday Service, Wednesday Prayer, Thursday Bible Study, and Special Event.
- Visitors, children, offering, and theme are stored on `ChurchAttendanceSummary`, not on member rows.
- The save dialog is prefilled from the saved summary. Totals on the marking page show present members plus saved visitors and children.
- Saving an existing service updates those attendance rows. It does not delete the service and insert it again.
- Search filters the visible marking list and does not clear marks that are off the current page.

## Reports and dashboard

- Demographic report counts unique present members, not present marks.
- Visitor report includes visitor counts and newcomers whose membership start date falls in the range.
- Offering report includes a period total when there are rows, and does not invent a total row for an empty range.
- Reports export to PDF with MigraDoc and to Excel with ClosedXML.
- Absent 2+ weeks includes only active members. A member who never attended appears only after 14 days on the roll. Last attended shows Never when there is no present mark.
- Dashboard trend chart is the native `AttendanceBars` control, not LiveCharts.
- Dashboard member totals currently count every member row. If a change touches that card, count active members unless asked to keep the old total.
