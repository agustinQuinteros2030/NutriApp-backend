using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace NutriApi.Migrations
{
    /// <inheritdoc />
    public partial class AgregarGestionCuotasPacientes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "CuotaPacienteId",
                table: "PagosPacientes",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "CuotasPacientes",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    PacienteId = table.Column<int>(type: "integer", nullable: false),
                    Concepto = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Periodo = table.Column<DateOnly>(type: "date", nullable: false),
                    Monto = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    FechaVencimiento = table.Column<DateOnly>(type: "date", nullable: false),
                    Observaciones = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Anulada = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    FechaCreacion = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    FechaActualizacion = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CuotasPacientes", x => x.Id);
                    table.UniqueConstraint("AK_CuotasPacientes_Id_PacienteId", x => new { x.Id, x.PacienteId });
                    table.CheckConstraint("CK_CuotasPacientes_MontoPositivo", "\"Monto\" > 0");
                    table.CheckConstraint("CK_CuotasPacientes_Periodo", "EXTRACT(DAY FROM \"Periodo\") = 1");
                    table.ForeignKey(
                        name: "FK_CuotasPacientes_AspNetUsers_PacienteId",
                        column: x => x.PacienteId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PagosPacientes_CuotaPacienteId_PacienteId",
                table: "PagosPacientes",
                columns: new[] { "CuotaPacienteId", "PacienteId" });

            migrationBuilder.CreateIndex(
                name: "IX_CuotasPacientes_Anulada_FechaVencimiento",
                table: "CuotasPacientes",
                columns: new[] { "Anulada", "FechaVencimiento" });

            migrationBuilder.CreateIndex(
                name: "UX_CuotasPacientes_Paciente_Periodo",
                table: "CuotasPacientes",
                columns: new[] { "PacienteId", "Periodo" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_PagosPacientes_CuotasPacientes_CuotaPacienteId_PacienteId",
                table: "PagosPacientes",
                columns: new[] { "CuotaPacienteId", "PacienteId" },
                principalTable: "CuotasPacientes",
                principalColumns: new[] { "Id", "PacienteId" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_PagosPacientes_CuotasPacientes_CuotaPacienteId_PacienteId",
                table: "PagosPacientes");

            migrationBuilder.DropTable(
                name: "CuotasPacientes");

            migrationBuilder.DropIndex(
                name: "IX_PagosPacientes_CuotaPacienteId_PacienteId",
                table: "PagosPacientes");

            migrationBuilder.DropColumn(
                name: "CuotaPacienteId",
                table: "PagosPacientes");
        }
    }
}
