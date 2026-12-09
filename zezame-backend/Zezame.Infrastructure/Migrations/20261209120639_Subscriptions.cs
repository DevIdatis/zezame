using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Zezame.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Subscriptions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "plans",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    description = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    isperseat = table.Column<bool>(type: "boolean", nullable: false),
                    maxseats = table.Column<int>(type: "integer", nullable: true),
                    monthlyprice = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    yearlyprice = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    isactive = table.Column<bool>(type: "boolean", nullable: false),
                    sortorder = table.Column<int>(type: "integer", nullable: false),
                    externalmonthlypriceid = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    externalyearlypriceid = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    createdat = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updatedat = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    isdeleted = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_plans", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "subscriptions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    organizationid = table.Column<Guid>(type: "uuid", nullable: false),
                    planid = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<int>(type: "integer", nullable: false),
                    billingperiod = table.Column<int>(type: "integer", nullable: false),
                    seats = table.Column<int>(type: "integer", nullable: true),
                    currentperiodstart = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    currentperiodend = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    trialendsat = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    cancelatperiodend = table.Column<bool>(type: "boolean", nullable: false),
                    canceledat = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    externalcustomerid = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    externalsubscriptionid = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    createdat = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updatedat = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    isdeleted = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_subscriptions", x => x.id);
                    table.ForeignKey(
                        name: "FK_subscriptions_organizations_organizationid",
                        column: x => x.organizationid,
                        principalTable: "organizations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_subscriptions_plans_planid",
                        column: x => x.planid,
                        principalTable: "plans",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "plans",
                columns: new[] { "id", "code", "createdat", "currency", "description", "externalmonthlypriceid", "externalyearlypriceid", "isactive", "isdeleted", "isperseat", "maxseats", "monthlyprice", "name", "sortorder", "updatedat", "yearlyprice" },
                values: new object[,]
                {
                    { new Guid("0b7f1a2c-0000-4000-8000-000000000001"), "free", new DateTime(2026, 12, 9, 0, 0, 0, 0, DateTimeKind.Utc), "EUR", "Para equipos pequeños que empiezan a medir su tiempo.", null, null, true, false, false, 5, 0m, "Gratis", 0, null, 0m },
                    { new Guid("0b7f1a2c-0000-4000-8000-000000000002"), "pro", new DateTime(2026, 12, 9, 0, 0, 0, 0, DateTimeKind.Utc), "EUR", "Paga solo por las plazas que necesitas.", null, null, true, false, true, 100, 6m, "Pro", 1, null, 60m },
                    { new Guid("0b7f1a2c-0000-4000-8000-000000000003"), "business", new DateTime(2026, 12, 9, 0, 0, 0, 0, DateTimeKind.Utc), "EUR", "Usuarios ilimitados con tarifa fija.", null, null, true, false, false, null, 149m, "Business", 2, null, 1490m }
                });

            migrationBuilder.CreateIndex(
                name: "IX_plans_code",
                table: "plans",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_subscriptions_externalsubscriptionid",
                table: "subscriptions",
                column: "externalsubscriptionid");

            migrationBuilder.CreateIndex(
                name: "IX_subscriptions_organizationid",
                table: "subscriptions",
                column: "organizationid",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_subscriptions_planid",
                table: "subscriptions",
                column: "planid");

            // Organizaciones existentes: alta en el plan gratuito (5 plazas, lo mismo que
            // tenían por defecto). Solo inserta; no modifica ni borra datos existentes.
            migrationBuilder.Sql(@"
                INSERT INTO subscriptions (id, organizationid, planid, status, billingperiod, seats,
                    currentperiodstart, cancelatperiodend, createdat, isdeleted)
                SELECT uuid_generate_v4(), o.id, '0b7f1a2c-0000-4000-8000-000000000001', 1, 0, NULL,
                    now(), false, now(), false
                FROM organizations o
                WHERE NOT EXISTS (SELECT 1 FROM subscriptions s WHERE s.organizationid = o.id);");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "subscriptions");

            migrationBuilder.DropTable(
                name: "plans");
        }
    }
}
