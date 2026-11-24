using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NutriApi.Migrations
{
    /// <inheritdoc />
    public partial class PrevenirSolicitudesCompetenciasDuplicadas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "DisciplinaNormalizada",
                table: "SolicitudesCompetencias",
                type: "text",
                nullable: false,
                computedColumnSql: "lower(btrim(\"Disciplina\"))",
                stored: true);

            migrationBuilder.AddColumn<string>(
                name: "NombreNormalizado",
                table: "SolicitudesCompetencias",
                type: "text",
                nullable: false,
                computedColumnSql: "lower(btrim(\"Nombre\"))",
                stored: true);

            migrationBuilder.CreateIndex(
                name: "UX_SolicitudesCompetencias_NoDuplicadas",
                table: "SolicitudesCompetencias",
                columns: new[] { "PacienteId", "NombreNormalizado", "DisciplinaNormalizada", "FechaInicio" },
                unique: true,
                filter: "\"Estado\" IN (1, 2)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_SolicitudesCompetencias_NoDuplicadas",
                table: "SolicitudesCompetencias");

            migrationBuilder.DropColumn(
                name: "DisciplinaNormalizada",
                table: "SolicitudesCompetencias");

            migrationBuilder.DropColumn(
                name: "NombreNormalizado",
                table: "SolicitudesCompetencias");
        }
    }
}
