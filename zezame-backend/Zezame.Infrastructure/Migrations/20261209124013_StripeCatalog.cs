using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Zezame.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class StripeCatalog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "externalmonthlypriceid",
                table: "plans");

            migrationBuilder.DropColumn(
                name: "externalyearlypriceid",
                table: "plans");

            migrationBuilder.AlterColumn<decimal>(
                name: "yearlyprice",
                table: "plans",
                type: "numeric(10,2)",
                precision: 10,
                scale: 2,
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "numeric(10,2)",
                oldPrecision: 10,
                oldScale: 2);

            migrationBuilder.UpdateData(
                table: "plans",
                keyColumn: "id",
                keyValue: new Guid("0b7f1a2c-0000-4000-8000-000000000001"),
                column: "yearlyprice",
                value: null);

            migrationBuilder.UpdateData(
                table: "plans",
                keyColumn: "id",
                keyValue: new Guid("0b7f1a2c-0000-4000-8000-000000000002"),
                columns: new[] { "code", "description", "maxseats", "monthlyprice", "name", "yearlyprice" },
                values: new object[] { "starter", "Para equipos que crecen: paga solo por cada persona.", 25, 1.23m, "Starter", null });

            migrationBuilder.UpdateData(
                table: "plans",
                keyColumn: "id",
                keyValue: new Guid("0b7f1a2c-0000-4000-8000-000000000003"),
                columns: new[] { "description", "isperseat", "monthlyprice", "yearlyprice" },
                values: new object[] { "Para organizaciones grandes, sin límite de personas.", true, 2.45m, null });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<decimal>(
                name: "yearlyprice",
                table: "plans",
                type: "numeric(10,2)",
                precision: 10,
                scale: 2,
                nullable: false,
                defaultValue: 0m,
                oldClrType: typeof(decimal),
                oldType: "numeric(10,2)",
                oldPrecision: 10,
                oldScale: 2,
                oldNullable: true);

            migrationBuilder.AddColumn<string>(
                name: "externalmonthlypriceid",
                table: "plans",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "externalyearlypriceid",
                table: "plans",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.UpdateData(
                table: "plans",
                keyColumn: "id",
                keyValue: new Guid("0b7f1a2c-0000-4000-8000-000000000001"),
                columns: new[] { "externalmonthlypriceid", "externalyearlypriceid", "yearlyprice" },
                values: new object[] { null, null, 0m });

            migrationBuilder.UpdateData(
                table: "plans",
                keyColumn: "id",
                keyValue: new Guid("0b7f1a2c-0000-4000-8000-000000000002"),
                columns: new[] { "code", "description", "externalmonthlypriceid", "externalyearlypriceid", "maxseats", "monthlyprice", "name", "yearlyprice" },
                values: new object[] { "pro", "Paga solo por las plazas que necesitas.", null, null, 100, 6m, "Pro", 60m });

            migrationBuilder.UpdateData(
                table: "plans",
                keyColumn: "id",
                keyValue: new Guid("0b7f1a2c-0000-4000-8000-000000000003"),
                columns: new[] { "description", "externalmonthlypriceid", "externalyearlypriceid", "isperseat", "monthlyprice", "yearlyprice" },
                values: new object[] { "Usuarios ilimitados con tarifa fija.", null, null, false, 149m, 1490m });
        }
    }
}
