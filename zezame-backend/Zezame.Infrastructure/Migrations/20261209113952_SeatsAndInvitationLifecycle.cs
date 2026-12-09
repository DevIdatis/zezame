using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Zezame.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class SeatsAndInvitationLifecycle : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_invitations_organizationid",
                table: "invitations");

            migrationBuilder.AddColumn<int>(
                name: "seatlimit",
                table: "organizations",
                type: "integer",
                nullable: false,
                defaultValue: 5);

            migrationBuilder.AddColumn<DateTime>(
                name: "lastsentat",
                table: "invitations",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "revokedat",
                table: "invitations",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_invitations_organizationid_email_status",
                table: "invitations",
                columns: new[] { "organizationid", "email", "status" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_invitations_organizationid_email_status",
                table: "invitations");

            migrationBuilder.DropColumn(
                name: "seatlimit",
                table: "organizations");

            migrationBuilder.DropColumn(
                name: "lastsentat",
                table: "invitations");

            migrationBuilder.DropColumn(
                name: "revokedat",
                table: "invitations");

            migrationBuilder.CreateIndex(
                name: "IX_invitations_organizationid",
                table: "invitations",
                column: "organizationid");
        }
    }
}
