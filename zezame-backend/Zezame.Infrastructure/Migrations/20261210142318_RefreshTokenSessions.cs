using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Zezame.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class RefreshTokenSessions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "rotated",
                table: "refreshtokens",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "sessionid",
                table: "refreshtokens",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            // Los tokens anteriores: cada uno es su propia sesión (no se mezclan dispositivos).
            migrationBuilder.Sql("UPDATE refreshtokens SET sessionid = id;");
            // Hasta ahora todo token revocado y reutilizado se trataba como robo: se conserva.
            migrationBuilder.Sql("UPDATE refreshtokens SET rotated = true WHERE revokedat IS NOT NULL;");

            migrationBuilder.CreateIndex(
                name: "IX_refreshtokens_sessionid_userid",
                table: "refreshtokens",
                columns: new[] { "sessionid", "userid" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_refreshtokens_sessionid_userid",
                table: "refreshtokens");

            migrationBuilder.DropColumn(
                name: "rotated",
                table: "refreshtokens");

            migrationBuilder.DropColumn(
                name: "sessionid",
                table: "refreshtokens");
        }
    }
}
