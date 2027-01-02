using AccraRoadAttendance.Models;

namespace AccraRoadAttendance.Services
{
    /// <summary>
    /// One parsed member import row. Used by the Excel parser, the shared
    /// validation rules, the staging table, and the resolve-issue form.
    /// </summary>
    public sealed class MemberImportRecord
    {
        public string FirstName { get; set; } = string.Empty;
        public string LastName { get; set; } = string.Empty;
        public string OtherNames { get; set; } = string.Empty;
        public Member.Gender? Gender { get; set; }
        public string PhoneNumber { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public DateTime? DateOfBirth { get; set; }
        public DateTime? MembershipStartDate { get; set; }
        public bool IsActive { get; set; } = true;
        public string Nationality { get; set; } = string.Empty;
        public string Address { get; set; } = string.Empty;
        public string Location { get; set; } = string.Empty;
        public string Hometown { get; set; } = string.Empty;
        public Member.Zone? Zone { get; set; }
        public Member.MaritalStatus? MaritalStatus { get; set; }
        public string SpouseName { get; set; } = string.Empty;
        public string SpouseContact { get; set; } = string.Empty;
        public Member.OccupationType? Occupation { get; set; }
        public string OccupationDescription { get; set; } = string.Empty;
        public Member.EducationalLevel? EducationLevel { get; set; }
        public bool IsBaptized { get; set; }
        public DateTime? BaptismDate { get; set; }
        public string PlaceOfBaptism { get; set; } = string.Empty;
        public string NextOfKinName { get; set; } = string.Empty;
        public string NextOfKinContact { get; set; } = string.Empty;
        public string MotherName { get; set; } = string.Empty;
        public string MotherContact { get; set; } = string.Empty;
        public string FatherName { get; set; } = string.Empty;
        public string FatherContact { get; set; } = string.Empty;
        public bool HasFamilyMemberInChurch { get; set; }
        public string FamilyMemberName { get; set; } = string.Empty;
        public string FamilyMemberContact { get; set; } = string.Empty;
        public string MemberRole { get; set; } = string.Empty;
        public string Skills { get; set; } = string.Empty;
        public string PreviousCongregation { get; set; } = string.Empty;
    }
}
