using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NutriApi.Migrations
{
    /// <inheritdoc />
    public partial class OptimizarActivacionesYHistorialPagos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_PagosPacientes_PacienteId_FechaPago_Id",
                table: "PagosPacientes",
                columns: new[] { "PacienteId", "FechaPago", "Id" },
                descending: new[] { false, true, true });

            migrationBuilder.CreateIndex(
                name: "IX_Dietas_ActivacionesPendientes",
                table: "Dietas",
                columns: new[] { "FechaActivacionProgramada", "Id" },
                filter: "\"Estado\" = 1 AND \"FechaActivacionProgramada\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_PagosPacientes_PacienteId_FechaPago_Id",
                table: "PagosPacientes");

            migrationBuilder.DropIndex(
                name: "IX_Dietas_ActivacionesPendientes",
                table: "Dietas");
        }
    }
}
