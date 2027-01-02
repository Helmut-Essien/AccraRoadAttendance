using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using NUlid;

namespace AccraRoadAttendance.Models
{
    /// <summary>
    /// A visitor captured for one service (date + type). Mirrors the church's paper
    /// visitors' form and syncs between the local and online databases.
    /// </summary>
    public class Visitor
    {
        public string Id { get; set; } = Ulid.NewUlid().ToString();

        [Required]
        [Column(TypeName = "date")]
        public DateTime ServiceDate { get; set; }

        [Required]
        public ServiceType ServiceType { get; set; }

        [Required]
        [MaxLength(200)]
        public string FullName { get; set; } = string.Empty;

        [MaxLength(500)]
        public string? ResidentialAddress { get; set; }

        public bool IsChurchMember { get; set; }

        [MaxLength(200)]
        public string? CongregationName { get; set; }

        // Only meaningful when the visitor is not a member of the Church of Christ.
        public bool? AttendsOtherChurch { get; set; }

        [MaxLength(200)]
        public string? OtherChurchName { get; set; }

        [Required]
        public VisitorPurpose Purpose { get; set; }

        [MaxLength(100)]
        public string? Contact { get; set; }

        [Required]
        [Column(TypeName = "datetime")]
        public DateTime RecordedAt { get; set; } = DateTime.UtcNow;

        [Required]
        [Column(TypeName = "datetime")]
        public DateTime LastModified { get; set; } = DateTime.UtcNow;

        public bool SyncStatus { get; set; } = false;

        // Soft-delete tombstone so removals are also synchronised instead of being re-pulled.
        public bool IsDeleted { get; set; } = false;

        [MaxLength(450)]
        public string? RecordedByUserId { get; set; }

        [MaxLength(450)]
        public string? LastModifiedByUserId { get; set; }
    }

    public enum VisitorPurpose
    {
        [Display(Name = "To visit")]
        ToVisit,

        [Display(Name = "To worship with us")]
        ToWorship
    }
}
