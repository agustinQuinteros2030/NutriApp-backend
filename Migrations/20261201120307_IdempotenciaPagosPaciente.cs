using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NutriApi.Migrations
{
    public partial class IdempotenciaPagosPaciente : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ClaveIdempotencia",
                table: "PagosPacientes",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "UX_PagosPacientes_Paciente_ClaveIdempotencia",
                table: "PagosPacientes",
                columns: new[] { "PacienteId", "ClaveIdempotencia" },
                unique: true,
                filter: "\"ClaveIdempotencia\" IS NOT NULL");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_PagosPacientes_Paciente_ClaveIdempotencia",
                table: "PagosPacientes");

            migrationBuilder.DropColumn(
                name: "ClaveIdempotencia",
                table: "PagosPacientes");
        }
    }
}