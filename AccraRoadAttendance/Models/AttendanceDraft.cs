using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using NUlid;

namespace AccraRoadAttendance.Models
{
    /// <summary>
    /// Local-only, in-progress attendance for one service (date + type). Drafts are
    /// never synced; they are converted to official Attendance + ChurchAttendanceSummary
    /// rows when the roll is finalised.
    /// </summary>
    public class AttendanceDraft
    {
        public string Id { get; set; } = Ulid.NewUlid().ToString();

        [Required]
        [Column(TypeName = "date")]
        public DateTime ServiceDate { get; set; }

        [Required]
        public ServiceType ServiceType { get; set; }

        [MaxLength(500)]
        public string? ServiceTheme { get; set; }

        // Optional summary fields: null means "not entered yet".
        public int? Visitors { get; set; }
        public int? Children { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal? OfferingAmount { get; set; }

        [Column(TypeName = "datetime")]
        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

        [Column(TypeName = "datetime")]
        public DateTime LastModifiedUtc { get; set; } = DateTime.UtcNow;

        [MaxLength(450)]
        public string? CreatedByUserId { get; set; }

        [MaxLength(450)]
        public string? LastModifiedByUserId { get; set; }

        public List<AttendanceDraftMember> Members { get; set; } = new();
    }

    /// <summary>
    /// One member's in-progress status and notes inside an <see cref="AttendanceDraft"/>.
    /// </summary>
    public class AttendanceDraftMember
    {
        [MaxLength(450)]
        public string DraftId { get; set; } = string.Empty;

        public AttendanceDraft? Draft { get; set; }

        [MaxLength(450)]
        public string MemberId { get; set; } = string.Empty;

        [Required]
        public AttendanceStatus Status { get; set; }

        [MaxLength(500)]
        public string? Notes { get; set; }
    }
}
