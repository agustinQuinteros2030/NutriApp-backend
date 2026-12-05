using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NutriApi.Migrations
{
    /// <inheritdoc />
    public partial class RecordatoriosAutomaticosCuotas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "RecordatoriosCuotas",
                columns: table => new
                {
                    CuotaPacienteId = table.Column<int>(type: "integer", nullable: false),
                    FechaVencimiento = table.Column<DateOnly>(type: "date", nullable: false),
                    Estado = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    FechaReservaUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    FechaProcesamientoUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RecordatoriosCuotas", x => new { x.CuotaPacienteId, x.FechaVencimiento });
                    table.CheckConstraint("CK_RecordatoriosCuotas_Estado", "\"Estado\" IN (\r\n    'Reservado',\r\n    'Aceptado',\r\n    'Rechazado',\r\n    'Incierto',\r\n    'Omitido',\r\n    'NoConfigurado'\r\n)");
                    table.ForeignKey(
                        name: "FK_RecordatoriosCuotas_CuotasPacientes_CuotaPacienteId",
                        column: x => x.CuotaPacienteId,
                        principalTable: "CuotasPacientes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_RecordatoriosCuotas_FechaReservaUtc",
                table: "RecordatoriosCuotas",
                column: "FechaReservaUtc");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "RecordatoriosCuotas");
        }
    }
}
