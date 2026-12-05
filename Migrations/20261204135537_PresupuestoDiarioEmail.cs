using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NutriApi.Migrations
{
    /// <inheritdoc />
    public partial class PresupuestoDiarioEmail : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ConsumosEmailDiarios",
                columns: table => new
                {
                    FechaUtc = table.Column<DateOnly>(type: "date", nullable: false),
                    CantidadIntentos = table.Column<int>(type: "integer", nullable: false),
                    FechaActualizacionUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ConsumosEmailDiarios", x => x.FechaUtc);
                    table.CheckConstraint("CK_ConsumosEmailDiarios_CantidadIntentos", "\"CantidadIntentos\" >= 0");
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ConsumosEmailDiarios");
        }
    }
}
