using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NutriApi.Migrations
{
    /// <inheritdoc />
    public partial class PersistirInformesSeguimientoIA : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "OperacionesSeguimientoIA",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    NutricionistaId = table.Column<int>(type: "integer", nullable: false),
                    PacienteId = table.Column<int>(type: "integer", nullable: false),
                    InicioSemana = table.Column<DateOnly>(type: "date", nullable: false),
                    HastaAnalizado = table.Column<DateOnly>(type: "date", nullable: false),
                    DesdeComparacion = table.Column<DateOnly>(type: "date", nullable: false),
                    HastaComparacion = table.Column<DateOnly>(type: "date", nullable: false),
                    HuellaContexto = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    VersionPrompt = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Modelo = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    FechaReservaUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ReservaHastaUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    FechaFinalizacionUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Estado = table.Column<int>(type: "integer", nullable: false),
                    CuentaParaCuota = table.Column<bool>(type: "boolean", nullable: false),
                    VersionSemana = table.Column<int>(type: "integer", nullable: true),
                    InformeJson = table.Column<string>(type: "jsonb", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OperacionesSeguimientoIA", x => x.Id);
                    table.CheckConstraint("CK_SeguimientoIA_Estado", "\"Estado\" IN (1, 2, 3, 4) AND (\"Estado\" = 1) = (\"FechaFinalizacionUtc\" IS NULL)\r\nAND \"ReservaHastaUtc\" > \"FechaReservaUtc\" AND \"FechaFinalizacionUtc\" >= \"FechaReservaUtc\"\r\nAND (\"CuentaParaCuota\" OR \"Estado\" = 3)");
                    table.CheckConstraint("CK_SeguimientoIA_Huella", "\"HuellaContexto\" ~ '^[0-9A-F]{64}$'");
                    table.CheckConstraint("CK_SeguimientoIA_Informe", "(\"Estado\" = 2 AND \"InformeJson\" IS NOT NULL AND jsonb_typeof(\"InformeJson\") = 'object'\r\n    AND \"VersionSemana\" IS NOT NULL AND \"VersionSemana\" > 0)\r\nOR (\"Estado\" <> 2 AND \"InformeJson\" IS NULL AND \"VersionSemana\" IS NULL)");
                    table.CheckConstraint("CK_SeguimientoIA_Periodos", "EXTRACT(ISODOW FROM \"InicioSemana\") = 1 AND \"HastaAnalizado\" BETWEEN \"InicioSemana\" AND \"InicioSemana\" + 6\r\nAND \"DesdeComparacion\" = \"InicioSemana\" - 7 AND \"HastaComparacion\" = \"HastaAnalizado\" - 7");
                    table.ForeignKey(
                        name: "FK_OperacionesSeguimientoIA_AspNetUsers_NutricionistaId",
                        column: x => x.NutricionistaId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OperacionesSeguimientoIA_AspNetUsers_PacienteId",
                        column: x => x.PacienteId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_OperacionesSeguimientoIA_PacienteId",
                table: "OperacionesSeguimientoIA",
                column: "PacienteId");

            migrationBuilder.CreateIndex(
                name: "IX_SeguimientoIA_ConsumoGlobal",
                table: "OperacionesSeguimientoIA",
                column: "FechaReservaUtc",
                filter: "\"CuentaParaCuota\"");

            migrationBuilder.CreateIndex(
                name: "IX_SeguimientoIA_ConsumoNutricionista",
                table: "OperacionesSeguimientoIA",
                columns: new[] { "NutricionistaId", "FechaReservaUtc" },
                filter: "\"CuentaParaCuota\"");

            migrationBuilder.CreateIndex(
                name: "IX_SeguimientoIA_FallasRecientes",
                table: "OperacionesSeguimientoIA",
                columns: new[] { "NutricionistaId", "PacienteId", "InicioSemana", "HuellaContexto", "FechaFinalizacionUtc" },
                filter: "\"Estado\" = 3 AND \"CuentaParaCuota\"");

            migrationBuilder.CreateIndex(
                name: "IX_SeguimientoIA_Historial",
                table: "OperacionesSeguimientoIA",
                columns: new[] { "NutricionistaId", "PacienteId", "FechaFinalizacionUtc", "Id" },
                descending: new[] { false, false, true, true },
                filter: "\"Estado\" = 2");

            migrationBuilder.CreateIndex(
                name: "UX_SeguimientoIA_HuellaProtegida",
                table: "OperacionesSeguimientoIA",
                columns: new[] { "NutricionistaId", "PacienteId", "InicioSemana", "HuellaContexto" },
                unique: true,
                filter: "\"Estado\" IN (1, 2, 4)");

            migrationBuilder.CreateIndex(
                name: "UX_SeguimientoIA_VersionSemana",
                table: "OperacionesSeguimientoIA",
                columns: new[] { "NutricionistaId", "PacienteId", "InicioSemana", "VersionSemana" },
                unique: true,
                filter: "\"Estado\" = 2");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "OperacionesSeguimientoIA");
        }
    }
}
