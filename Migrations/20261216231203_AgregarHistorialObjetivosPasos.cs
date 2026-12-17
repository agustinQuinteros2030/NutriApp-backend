using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NutriApi.Migrations
{
    /// <inheritdoc />
    public partial class AgregarHistorialObjetivosPasos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "HistorialObjetivosPasos",
                columns: table => new
                {
                    PacienteId = table.Column<int>(type: "integer", nullable: false),
                    FechaDesde = table.Column<DateOnly>(type: "date", nullable: false),
                    ObjetivoPasos = table.Column<int>(type: "integer", nullable: true),
                    SeguimientoHabilitado = table.Column<bool>(type: "boolean", nullable: false),
                    FechaCreacionUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HistorialObjetivosPasos", x => new { x.PacienteId, x.FechaDesde });
                    table.CheckConstraint("CK_HistorialObjetivosPasos_Objetivo", "\"ObjetivoPasos\" >= 0");
                    table.ForeignKey(
                        name: "FK_HistorialObjetivosPasos_AspNetUsers_PacienteId",
                        column: x => x.PacienteId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            // La configuración previa no tiene fecha de vigencia. La primera evidencia se toma al aplicar la migración.
            migrationBuilder.Sql("""
                LOCK TABLE "ConfiguracionesSeguimientoDiarioPacientes" IN SHARE MODE;

                WITH incorporacion AS MATERIALIZED (SELECT clock_timestamp() AS instante)
                INSERT INTO "HistorialObjetivosPasos"
                    ("PacienteId", "FechaDesde", "ObjetivoPasos", "SeguimientoHabilitado", "FechaCreacionUtc")
                SELECT configuracion."PacienteId", (incorporacion.instante AT TIME ZONE 'America/Argentina/Buenos_Aires')::date,
                    configuracion."ObjetivoDiarioPasos", configuracion."SeguimientoPasosHabilitado", incorporacion.instante
                FROM "ConfiguracionesSeguimientoDiarioPacientes" AS configuracion CROSS JOIN incorporacion;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "HistorialObjetivosPasos");
        }
    }
}
