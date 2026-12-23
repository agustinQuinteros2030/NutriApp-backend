using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NutriApi.Migrations
{
    /// <inheritdoc />
    public partial class AgregarPlanificacionNutricionalDieta : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddUniqueConstraint(
                name: "AK_Comidas_DietaId_Id",
                table: "Comidas",
                columns: new[] { "DietaId", "Id" });

            migrationBuilder.CreateTable(
                name: "PlanificacionesNutricionalesDietas",
                columns: table => new
                {
                    DietaId = table.Column<int>(type: "integer", nullable: false),
                    FechaCreacionUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    FechaActualizacionUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    VersionEsquema = table.Column<int>(type: "integer", nullable: false),
                    Revision = table.Column<Guid>(type: "uuid", nullable: false),
                    TieneDistribucion = table.Column<bool>(type: "boolean", nullable: false),
                    ContenidoJson = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlanificacionesNutricionalesDietas", x => x.DietaId);
                    table.CheckConstraint("CK_PlanificacionesDietas_Contenido", "jsonb_typeof(\"ContenidoJson\") = 'object' AND octet_length(\"ContenidoJson\"::text) <= 131072");
                    table.CheckConstraint("CK_PlanificacionesDietas_Version", "\"VersionEsquema\" > 0");
                    table.ForeignKey(
                        name: "FK_PlanificacionesNutricionalesDietas_Dietas_DietaId",
                        column: x => x.DietaId,
                        principalTable: "Dietas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "PlanificacionesNutricionalesComidas",
                columns: table => new
                {
                    DietaId = table.Column<int>(type: "integer", nullable: false),
                    ComidaId = table.Column<int>(type: "integer", nullable: false),
                    ContenidoJson = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlanificacionesNutricionalesComidas", x => new { x.DietaId, x.ComidaId });
                    table.CheckConstraint("CK_PlanificacionesComidas_Contenido", "jsonb_typeof(\"ContenidoJson\") = 'object' AND octet_length(\"ContenidoJson\"::text) <= 16384");
                    table.ForeignKey(
                        name: "FK_PlanificacionesNutricionalesComidas_Comidas_DietaId_ComidaId",
                        columns: x => new { x.DietaId, x.ComidaId },
                        principalTable: "Comidas",
                        principalColumns: new[] { "DietaId", "Id" });
                    table.ForeignKey(
                        name: "FK_PlanificacionesNutricionalesComidas_PlanificacionesNutricio~",
                        column: x => x.DietaId,
                        principalTable: "PlanificacionesNutricionalesDietas",
                        principalColumn: "DietaId",
                        onDelete: ReferentialAction.Cascade);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PlanificacionesNutricionalesComidas");

            migrationBuilder.DropTable(
                name: "PlanificacionesNutricionalesDietas");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_Comidas_DietaId_Id",
                table: "Comidas");
        }
    }
}
