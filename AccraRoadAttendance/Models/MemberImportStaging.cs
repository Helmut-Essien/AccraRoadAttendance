using NUlid;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace AccraRoadAttendance.Models
{
    public enum MemberImportStagingStatus
    {
        Pending,
        Resolved,
        Discarded
    }

    /// <summary>
    /// A member row from an Excel import that still needs attention.
    /// Rows stay here (and sync to the online database) until they are
    /// resolved into Members or discarded.
    /// </summary>
    public class MemberImportStaging
    {
        [Key]
        public string Id { get; set; } = Ulid.NewUlid().ToString();

        [MaxLength(50)]
        public string ImportBatchId { get; set; } = string.Empty;

        [MaxLength(260)]
        public string SourceFileName { get; set; } = string.Empty;

        public int SourceRowNumber { get; set; }

        public MemberImportStagingStatus Status { get; set; } = MemberImportStagingStatus.Pending;

        public string? ValidationErrors { get; set; }

        public string? FirstName { get; set; }
        public string? LastName { get; set; }
        public string? OtherNames { get; set; }
        public Member.Gender? Gender { get; set; }
        public string? PhoneNumber { get; set; }
        public string? Email { get; set; }

        [Column(TypeName = "date")]
        public DateTime? DateOfBirth { get; set; }

        [Column(TypeName = "date")]
        public DateTime? MembershipStartDate { get; set; }

        public bool IsActive { get; set; } = true;

        public string? Nationality { get; set; }
        public string? Address { get; set; }
        public string? Location { get; set; }
        public string? Hometown { get; set; }
        public Member.Zone? Zone { get; set; }
        public Member.MaritalStatus? MaritalStatus { get; set; }
        public string? SpouseName { get; set; }
        public string? SpouseContact { get; set; }
        public Member.OccupationType? Occupation { get; set; }
        public string? OccupationDescription { get; set; }
        public Member.EducationalLevel? EducationLevel { get; set; }
        public bool IsBaptized { get; set; }

        [Column(TypeName = "date")]
        public DateTime? BaptismDate { get; set; }

        public string? PlaceOfBaptism { get; set; }
        public string? NextOfKinName { get; set; }
        public string? NextOfKinContact { get; set; }
        public string? MotherName { get; set; }
        public string? MotherContact { get; set; }
        public string? FatherName { get; set; }
        public string? FatherContact { get; set; }
        public bool HasFamilyMemberInChurch { get; set; }
        public string? FamilyMemberName { get; set; }
        public string? FamilyMemberContact { get; set; }
        public string? MemberRole { get; set; }
        public string? Skills { get; set; }
        public string? PreviousCongregation { get; set; }

        [Column(TypeName = "datetime")]
        public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;

        [Column(TypeName = "datetime")]
        public DateTime LastModified { get; set; } = DateTime.UtcNow;

        public bool SyncStatus { get; set; }

        [NotMapped]
        public string SourceDisplay => string.IsNullOrWhiteSpace(SourceFileName)
            ? $"Row {SourceRowNumber}"
            : $"{SourceFileName} · row {SourceRowNumber}";

        [NotMapped]
        public string MemberName => $"{FirstName} {LastName}".Trim();
    }
}
