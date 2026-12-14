using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Zezame.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class HarmonizeProjectColors : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Paleta de IDATIS: los colores de proyecto que mezclaban petróleo o verde con ámbar
            // (daban un tono grisáceo) pasan a pares de tonos vecinos.
            migrationBuilder.Sql(@"
UPDATE projects SET color = 'from-coral to-cyan' WHERE color = 'from-coral to-yellow';
UPDATE projects SET color = 'from-yellow to-amber-500' WHERE color = 'from-yellow to-lime';
UPDATE projects SET color = 'from-coral to-purple' WHERE color = 'from-purple to-coral';
");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Sin vuelta atrás: los colores anteriores siguen siendo válidos, pero no se distinguen
            // cuáles se cambiaron aquí.
        }
    }
}
