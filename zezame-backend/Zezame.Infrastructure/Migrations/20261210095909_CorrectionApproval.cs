using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Zezame.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class CorrectionApproval : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "approvedbyname",
                table: "timeentryaudits",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "approvedbyuserid",
                table: "timeentryaudits",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "requirecorrectionapproval",
                table: "organizations",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "time_correction_requests",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    organizationid = table.Column<Guid>(type: "uuid", nullable: false),
                    userid = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    timeentryid = table.Column<Guid>(type: "uuid", nullable: true),
                    starttime = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    endtime = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    projectid = table.Column<Guid>(type: "uuid", nullable: true),
                    activityid = table.Column<Guid>(type: "uuid", nullable: true),
                    before = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    status = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    reviewedbyid = table.Column<Guid>(type: "uuid", nullable: true),
                    reviewedat = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    reviewcomment = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    createdat = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updatedat = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    isdeleted = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_time_correction_requests", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_time_correction_requests_organizationid_status_createdat",
                table: "time_correction_requests",
                columns: new[] { "organizationid", "status", "createdat" });

            migrationBuilder.CreateIndex(
                name: "IX_time_correction_requests_timeentryid",
                table: "time_correction_requests",
                column: "timeentryid");

            migrationBuilder.CreateIndex(
                name: "IX_time_correction_requests_userid_createdat",
                table: "time_correction_requests",
                columns: new[] { "userid", "createdat" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "time_correction_requests");

            migrationBuilder.DropColumn(
                name: "approvedbyname",
                table: "timeentryaudits");

            migrationBuilder.DropColumn(
                name: "approvedbyuserid",
                table: "timeentryaudits");

            migrationBuilder.DropColumn(
                name: "requirecorrectionapproval",
                table: "organizations");
        }
    }
}
