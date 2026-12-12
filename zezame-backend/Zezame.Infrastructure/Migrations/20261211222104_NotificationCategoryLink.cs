using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Zezame.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class NotificationCategoryLink : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "category",
                table: "notifications",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "link",
                table: "notifications",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            // Los avisos que ya existían se clasifican por su título (los de cada tipo tienen títulos
            // fijos), para poder filtrarlos y que lleven a su pantalla. Los demás quedan como General.
            // Categorías: 1 Timer, 2 Corrections, 3 Tasks, 4 Team, 5 Security.
            migrationBuilder.Sql(@"
UPDATE notifications SET category = 1, link = '/dashboard'
 WHERE title = '¿Se te olvidó el temporizador?';
UPDATE notifications SET category = 2, link = '/dashboard/team?tab=corrections'
 WHERE title = 'Corrección pendiente de aprobar';
UPDATE notifications SET category = 2, link = '/dashboard/calendar'
 WHERE title IN ('Corrección aprobada', 'Corrección rechazada', 'Se ha corregido tu registro de tiempo');
UPDATE notifications SET category = 3, link = '/dashboard/projects'
 WHERE title LIKE 'Nueva actividad asignada%' OR title LIKE 'Te han añadido a un proyecto%' OR title = 'Te han quitado de un proyecto';
UPDATE notifications SET category = 4, link = '/dashboard/team'
 WHERE title LIKE 'Invitación aceptada%' OR title LIKE 'Ahora eres el propietario%';
UPDATE notifications SET category = 4
 WHERE title = 'Tu rol ha cambiado';
UPDATE notifications SET category = 5, link = '/dashboard/settings?tab=security'
 WHERE title IN ('Verificación en dos pasos activada', 'Verificación en dos pasos desactivada', 'Has usado un código de recuperación');
");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "category",
                table: "notifications");

            migrationBuilder.DropColumn(
                name: "link",
                table: "notifications");
        }
    }
}
