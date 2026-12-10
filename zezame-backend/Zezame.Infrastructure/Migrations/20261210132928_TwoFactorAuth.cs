using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Zezame.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class TwoFactorAuth : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "twofactorenabledat",
                table: "users",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "twofactorlaststep",
                table: "users",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "twofactorpendingsecret",
                table: "users",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string[]>(
                name: "twofactorrecoverycodes",
                table: "users",
                type: "text[]",
                nullable: false,
                defaultValue: new string[0]);

            migrationBuilder.AddColumn<string>(
                name: "twofactorsecret",
                table: "users",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "twofactorenabledat",
                table: "users");

            migrationBuilder.DropColumn(
                name: "twofactorlaststep",
                table: "users");

            migrationBuilder.DropColumn(
                name: "twofactorpendingsecret",
                table: "users");

            migrationBuilder.DropColumn(
                name: "twofactorrecoverycodes",
                table: "users");

            migrationBuilder.DropColumn(
                name: "twofactorsecret",
                table: "users");
        }
    }
}
