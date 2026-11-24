using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NutriApi.Migrations
{
    /// <inheritdoc />
    public partial class IntegridadVersionesYDietaActiva : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Dietas_PacienteId",
                table: "Dietas");

            migrationBuilder.CreateIndex(
                name: "UX_Dietas_Paciente_Version",
                table: "Dietas",
                columns: new[] { "PacienteId", "Version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_Dietas_UnaActivaPorPaciente",
                table: "Dietas",
                column: "PacienteId",
                unique: true,
                filter: "\"Estado\" = 2");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_Dietas_Paciente_Version",
                table: "Dietas");

            migrationBuilder.DropIndex(
                name: "UX_Dietas_UnaActivaPorPaciente",
                table: "Dietas");

            migrationBuilder.CreateIndex(
                name: "IX_Dietas_PacienteId",
                table: "Dietas",
                column: "PacienteId");
        }
    }
}
