using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AccraRoadAttendance.Migrations.AttendanceDb
{
    /// <inheritdoc />
    public partial class AddAttendanceDrafts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AttendanceDrafts",
                columns: table => new
                {
                    Id = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    ServiceDate = table.Column<DateTime>(type: "date", nullable: false),
                    ServiceType = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    ServiceTheme = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Visitors = table.Column<int>(type: "int", nullable: true),
                    Children = table.Column<int>(type: "int", nullable: true),
                    OfferingAmount = table.Column<decimal>(type: "decimal(18,2)", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime", nullable: false),
                    LastModifiedUtc = table.Column<DateTime>(type: "datetime", nullable: false),
                    CreatedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    LastModifiedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AttendanceDrafts", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "AttendanceDraftMembers",
                columns: table => new
                {
                    DraftId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    MemberId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Notes = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AttendanceDraftMembers", x => new { x.DraftId, x.MemberId });
                    table.ForeignKey(
                        name: "FK_AttendanceDraftMembers_AttendanceDrafts_DraftId",
                        column: x => x.DraftId,
                        principalTable: "AttendanceDrafts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AttendanceDrafts_ServiceDate_ServiceType",
                table: "AttendanceDrafts",
                columns: new[] { "ServiceDate", "ServiceType" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AttendanceDraftMembers");

            migrationBuilder.DropTable(
                name: "AttendanceDrafts");
        }
    }
}
