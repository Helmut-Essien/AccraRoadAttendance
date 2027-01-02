using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AccraRoadAttendance.Migrations.AttendanceDb
{
    /// <inheritdoc />
    public partial class AddAttendanceAuditFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "LastModifiedByUserId",
                table: "ChurchAttendanceSummaries",
                type: "nvarchar(450)",
                maxLength: 450,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RecordedByUserId",
                table: "ChurchAttendanceSummaries",
                type: "nvarchar(450)",
                maxLength: 450,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LastModifiedByUserId",
                table: "Attendances",
                type: "nvarchar(450)",
                maxLength: 450,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RecordedByUserId",
                table: "Attendances",
                type: "nvarchar(450)",
                maxLength: 450,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "LastModifiedByUserId",
                table: "ChurchAttendanceSummaries");

            migrationBuilder.DropColumn(
                name: "RecordedByUserId",
                table: "ChurchAttendanceSummaries");

            migrationBuilder.DropColumn(
                name: "LastModifiedByUserId",
                table: "Attendances");

            migrationBuilder.DropColumn(
                name: "RecordedByUserId",
                table: "Attendances");
        }
    }
}
