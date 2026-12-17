using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NutriApi.Migrations
{
    /// <inheritdoc />
    public partial class AgregarSeguimientoDiarioPesoPasos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "PesoKg",
                table: "RegistrosDiariosPacientes",
                type: "numeric(6,2)",
                precision: 6,
                scale: 2,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ConfiguracionesSeguimientoDiarioPacientes",
                columns: table => new
                {
                    PacienteId = table.Column<int>(type: "integer", nullable: false),
                    ObjetivoDiarioPasos = table.Column<int>(type: "integer", nullable: true),
                    SeguimientoPasosHabilitado = table.Column<bool>(type: "boolean", nullable: false),
                    RecordatoriosPesoHabilitados = table.Column<bool>(type: "boolean", nullable: false),
                    FrecuenciaPesaje = table.Column<int>(type: "integer", nullable: true),
                    DiasPesaje = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ConfiguracionesSeguimientoDiarioPacientes", x => x.PacienteId);
                    table.CheckConstraint("CK_ConfiguracionDiaria_DiasPesaje", "\"DiasPesaje\" BETWEEN 0 AND 127");
                    table.CheckConstraint("CK_ConfiguracionDiaria_ObjetivoPasos", "\"ObjetivoDiarioPasos\" >= 0");
                    table.ForeignKey(
                        name: "FK_ConfiguracionesSeguimientoDiarioPacientes_AspNetUsers_Pacie~",
                        column: x => x.PacienteId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RegistrosPasosPacientes",
                columns: table => new
                {
                    PacienteId = table.Column<int>(type: "integer", nullable: false),
                    Fecha = table.Column<DateOnly>(type: "date", nullable: false),
                    Pasos = table.Column<int>(type: "integer", nullable: false),
                    FechaCreacion = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    FechaActualizacion = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RegistrosPasosPacientes", x => new { x.PacienteId, x.Fecha });
                    table.CheckConstraint("CK_RegistrosPasosPacientes_Pasos", "\"Pasos\" >= 0");
                    table.ForeignKey(
                        name: "FK_RegistrosPasosPacientes_AspNetUsers_PacienteId",
                        column: x => x.PacienteId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_RegistrosDiariosPacientes_PesoKg",
                table: "RegistrosDiariosPacientes",
                sql: "\"PesoKg\" > 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ConfiguracionesSeguimientoDiarioPacientes");

            migrationBuilder.DropTable(
                name: "RegistrosPasosPacientes");

            migrationBuilder.DropCheckConstraint(
                name: "CK_RegistrosDiariosPacientes_PesoKg",
                table: "RegistrosDiariosPacientes");

            migrationBuilder.DropColumn(
                name: "PesoKg",
                table: "RegistrosDiariosPacientes");
        }
    }
}
