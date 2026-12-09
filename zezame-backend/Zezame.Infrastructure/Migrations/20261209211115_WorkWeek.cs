using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Zezame.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class WorkWeek : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int[]>(
                name: "workweekminutes",
                table: "users",
                type: "integer[]",
                nullable: true);

            migrationBuilder.AddColumn<int[]>(
                name: "workweekminutes",
                table: "organizations",
                type: "integer[]",
                nullable: false,
                defaultValueSql: "ARRAY[480,480,480,480,480,0,0]");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "workweekminutes",
                table: "users");

            migrationBuilder.DropColumn(
                name: "workweekminutes",
                table: "organizations");
        }
    }
}
