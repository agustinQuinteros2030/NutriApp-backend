using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NutriApi.Migrations
{
    /// <inheritdoc />
    public partial class ControlConsumoYConfirmacionIA : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "OperacionesGeneracionIA",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    NutricionistaId = table.Column<int>(type: "integer", nullable: false),
                    PacienteId = table.Column<int>(type: "integer", nullable: true),
                    ClaveIdempotencia = table.Column<Guid>(type: "uuid", nullable: false),
                    HashSolicitud = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Estado = table.Column<int>(type: "integer", nullable: false),
                    FechaCreacionUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    BloqueoHastaUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    FechaFinalizacionUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    TokensEntrada = table.Column<int>(type: "integer", nullable: true),
                    TokensSalida = table.Column<int>(type: "integer", nullable: true),
                    HashPropuesta = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    HashCatalogo = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    DietaConfirmadaId = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OperacionesGeneracionIA", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_OperacionesIA_Bloqueos",
                table: "OperacionesGeneracionIA",
                columns: new[] { "NutricionistaId", "Estado", "BloqueoHastaUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_OperacionesIA_Fecha",
                table: "OperacionesGeneracionIA",
                column: "FechaCreacionUtc");

            migrationBuilder.CreateIndex(
                name: "IX_OperacionesIA_Nutricionista_Fecha",
                table: "OperacionesGeneracionIA",
                columns: new[] { "NutricionistaId", "FechaCreacionUtc" });

            migrationBuilder.CreateIndex(
                name: "UX_OperacionesIA_DietaConfirmada",
                table: "OperacionesGeneracionIA",
                column: "DietaConfirmadaId",
                unique: true,
                filter: "\"DietaConfirmadaId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_OperacionesIA_Nutricionista_Clave",
                table: "OperacionesGeneracionIA",
                columns: new[] { "NutricionistaId", "ClaveIdempotencia" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "OperacionesGeneracionIA");
        }
    }
}
