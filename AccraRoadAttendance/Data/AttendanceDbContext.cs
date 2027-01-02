using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using AccraRoadAttendance.Models;
using Microsoft.AspNetCore.Identity;

namespace AccraRoadAttendance.Data
{
    public class AttendanceDbContext : IdentityDbContext<User>
    {
        public  DbSet<Member> Members { get; set; }
        public new DbSet<User> Users { get; set; }
        public DbSet<Attendance> Attendances { get; set; }
        public DbSet<ChurchAttendanceSummary> ChurchAttendanceSummaries { get; set; }
        public DbSet<SyncMetadata> SyncMetadata { get; set; }
        public DbSet<MemberImportStaging> MemberImportStaging { get; set; }
        public DbSet<Visitor> Visitors { get; set; }
        public DbSet<AttendanceDraft> AttendanceDrafts { get; set; }
        public DbSet<AttendanceDraftMember> AttendanceDraftMembers { get; set; }

        public AttendanceDbContext(DbContextOptions<AttendanceDbContext> options)
            : base(options)
        {
        }

        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);

            // Rename Identity tables for SQLite compatibility
            builder.Entity<IdentityRole>().ToTable("AspNetRoles");
            builder.Entity<User>().ToTable("AspNetUsers");
           
            builder.Entity<IdentityUserClaim<string>>().ToTable("AspNetUserClaims");
            builder.Entity<IdentityUserLogin<string>>().ToTable("AspNetUserLogins");
            builder.Entity<IdentityUserToken<string>>().ToTable("AspNetUserTokens");
            builder.Entity<IdentityRoleClaim<string>>().ToTable("AspNetRoleClaims");
            builder.Entity<IdentityUserRole<string>>().ToTable("AspNetUserRoles");


            // Configure User entity
            builder.Entity<User>(entity =>
            {
                entity.HasOne(u => u.Member)
                      .WithOne(m => m.User)
                      .HasForeignKey<User>(u => u.MemberId)
                      .IsRequired(false);
                
                entity.HasIndex(u => u.Email).IsUnique();
            });

            // Configure Member entity
            builder.Entity<Member>(entity =>
            {
                // Generate a new GUID on insert if you don’t supply one:
                entity.Property(m => m.Id)
                .ValueGeneratedOnAdd();

                entity.HasIndex(m => m.Email).IsUnique().HasFilter("[Email] IS NOT NULL");
                entity.HasIndex(m => m.PhoneNumber).IsUnique().HasFilter("[PhoneNumber] IS NOT NULL");

                entity.HasMany(m => m.Attendances)
                    .WithOne(a => a.Member)
                    .HasForeignKey(a => a.MemberId)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.Property(m => m.Sex)
                    .HasConversion<string>();
            });

            
            // Configure Attendance entity
            builder.Entity<Attendance>(entity =>
            {
                // Configure Attendance.Id to auto generate NEWID() on add
                entity.Property(a => a.Id)
                      .HasDefaultValueSql("NEWID()")
                      .ValueGeneratedOnAdd();

                entity.HasIndex(a => new { a.MemberId, a.ServiceDate, a.ServiceType })
                      .IsUnique()
                      .HasDatabaseName("IX_Attendances_MemberId_ServiceDate_ServiceType");

                entity.HasIndex(a => a.ServiceDate)
                      .HasDatabaseName("IX_Attendance_ServiceDate");

                entity.HasIndex(a => new { a.ServiceDate, a.ServiceType })
                      .HasDatabaseName("IX_ServiceDate_ServiceType");

                entity.Property(a => a.ServiceType)
                      .HasConversion<string>();

                entity.Property(a => a.Status)
                      .HasConversion<string>();

                entity.Property(a => a.RecordedByUserId)
                      .HasMaxLength(450);

                entity.Property(a => a.LastModifiedByUserId)
                      .HasMaxLength(450);
            });

            // Configure ChurchAttendanceSummary entity
            builder.Entity<ChurchAttendanceSummary>(entity =>
            {
                entity.HasKey(c => new { c.SummaryDate, c.ServiceType });

                entity.Property(c => c.ServiceType)
                    .HasConversion<string>();

                entity.HasIndex(c => c.SummaryDate)
                    .HasDatabaseName("IX_Summary_Date");

                entity.HasIndex(c => c.ServiceType)
                    .HasDatabaseName("IX_Summary_ServiceType");

                entity.Property(c => c.RecordedByUserId)
                    .HasMaxLength(450);

                entity.Property(c => c.LastModifiedByUserId)
                    .HasMaxLength(450);
            });

            //Configure SyncMetadata entity
            builder.Entity<SyncMetadata>(entity =>
            {
                entity.HasKey(sm => sm.Key);
                entity.Property(sm => sm.Value).IsRequired();
            });

            // Configure MemberImportStaging entity
            builder.Entity<MemberImportStaging>(entity =>
            {
                entity.HasIndex(s => s.Status);
            });

            // Per-service visitor details (local + online sync).
            builder.Entity<Visitor>(entity =>
            {
                entity.Property(v => v.Id)
                      .ValueGeneratedOnAdd();

                entity.Property(v => v.ServiceType)
                      .HasConversion<string>();

                entity.Property(v => v.Purpose)
                      .HasConversion<string>();

                entity.HasIndex(v => new { v.ServiceDate, v.ServiceType })
                      .HasDatabaseName("IX_Visitors_ServiceDate_ServiceType");

                entity.Property(v => v.RecordedByUserId)
                      .HasMaxLength(450);

                entity.Property(v => v.LastModifiedByUserId)
                      .HasMaxLength(450);
            });

            // Local-only attendance drafts (never synced to the online database).
            builder.Entity<AttendanceDraft>(entity =>
            {
                entity.HasIndex(d => new { d.ServiceDate, d.ServiceType })
                      .IsUnique()
                      .HasDatabaseName("IX_AttendanceDrafts_ServiceDate_ServiceType");

                entity.Property(d => d.ServiceType)
                      .HasConversion<string>();

                entity.Property(d => d.CreatedByUserId)
                      .HasMaxLength(450);

                entity.Property(d => d.LastModifiedByUserId)
                      .HasMaxLength(450);

                entity.HasMany(d => d.Members)
                      .WithOne(m => m.Draft)
                      .HasForeignKey(m => m.DraftId)
                      .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<AttendanceDraftMember>(entity =>
            {
                entity.HasKey(m => new { m.DraftId, m.MemberId });

                entity.Property(m => m.Status)
                      .HasConversion<string>();
            });
        }
    }

}
