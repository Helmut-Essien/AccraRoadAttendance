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
- Form save requires first name, last name, gender, 10-digit phone, date of birth, marital status, occupation, education, nationality, address, next of kin name, and 10-digit next of kin contact.
- Email is optional, max 50 characters, and must be unique when present.
- Married members need spouse name and contact. Baptized members need a past baptism date and place. Family in church needs family name and 10-digit contact.
- Optional mother, father, and family contacts must be 10 digits when present.
- Age group uses the full birthday: Child through 12, Teen through 19, Young adult through 35, Adult through 55, otherwise Senior.
- Zones: Galilea, Iron City, Amanfrom, Brigade, Top Town.
- Photos are copied to `LocalApplicationData/AccraRoadAttendance/ProfilePictures`. Import leaves `PicturePath` null.
- Excel import uses the same required fields as the form, rejects duplicate phones and emails, and saves only valid rows.
- Import phone numbers are normalized to 10 digits: strip punctuation, turn a 233 prefix into a leading 0, and add a leading 0 to a 9-digit number.
- Import dates accept an Excel date or day/month/year text. Blank Is Active means Active. Blank membership start means today.
- A failed member save must leave the tracked entity as it was before the failed edit.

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
