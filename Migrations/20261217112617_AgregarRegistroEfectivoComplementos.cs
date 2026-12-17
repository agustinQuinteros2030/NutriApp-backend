using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace NutriApi.Migrations
{
    /// <inheritdoc />
    public partial class AgregarRegistroEfectivoComplementos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "VigenciasComplementosPacientes",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    PacienteId = table.Column<int>(type: "integer", nullable: false),
                    FechaDesde = table.Column<DateOnly>(type: "date", nullable: false),
                    FechaCreacionUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    DietaId = table.Column<int>(type: "integer", nullable: true),
                    VersionDieta = table.Column<int>(type: "integer", nullable: true),
                    InicioPlan = table.Column<DateOnly>(type: "date", nullable: true),
                    FinPlan = table.Column<DateOnly>(type: "date", nullable: true),
                    ObjetivoMililitros = table.Column<int>(type: "integer", nullable: true),
                    ObjetivoVasos = table.Column<int>(type: "integer", nullable: true),
                    IndicacionesJson = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VigenciasComplementosPacientes", x => x.Id);
                    table.UniqueConstraint("AK_VigenciasComplementosPacientes_PacienteId_Id", x => new { x.PacienteId, x.Id });
                    table.CheckConstraint("CK_VigenciaComplementos_Indicaciones", "jsonb_typeof(\"IndicacionesJson\") = 'array'");
                    table.CheckConstraint("CK_VigenciaComplementos_Objetivos", "\"ObjetivoMililitros\" > 0 AND \"ObjetivoVasos\" > 0");
                    table.ForeignKey(
                        name: "FK_VigenciasComplementosPacientes_AspNetUsers_PacienteId",
                        column: x => x.PacienteId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ComplementosDiasPacientes",
                columns: table => new
                {
                    PacienteId = table.Column<int>(type: "integer", nullable: false),
                    Fecha = table.Column<DateOnly>(type: "date", nullable: false),
                    HidratacionFijada = table.Column<bool>(type: "boolean", nullable: false),
                    ObjetivoMililitros = table.Column<int>(type: "integer", nullable: true),
                    ObjetivoVasos = table.Column<int>(type: "integer", nullable: true),
                    ConsumoCeroDeclarado = table.Column<bool>(type: "boolean", nullable: false),
                    VigenciaSuplementacionId = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ComplementosDiasPacientes", x => new { x.PacienteId, x.Fecha });
                    table.CheckConstraint("CK_ComplementosDia_Hidratacion", "(\"HidratacionFijada\" OR (\"ObjetivoMililitros\" IS NULL AND \"ObjetivoVasos\" IS NULL AND NOT \"ConsumoCeroDeclarado\"))\r\nAND (\"ObjetivoMililitros\" IS NULL OR \"ObjetivoMililitros\" > 0) AND (\"ObjetivoVasos\" IS NULL OR \"ObjetivoVasos\" > 0)");
                    table.ForeignKey(
                        name: "FK_ComplementosDiasPacientes_AspNetUsers_PacienteId",
                        column: x => x.PacienteId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ComplementosDiasPacientes_VigenciasComplementosPacientes_Pa~",
                        columns: x => new { x.PacienteId, x.VigenciaSuplementacionId },
                        principalTable: "VigenciasComplementosPacientes",
                        principalColumns: new[] { "PacienteId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RegistrosHidratacionPacientes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PacienteId = table.Column<int>(type: "integer", nullable: false),
                    Fecha = table.Column<DateOnly>(type: "date", nullable: false),
                    ClaveIdempotencia = table.Column<Guid>(type: "uuid", nullable: false),
                    MililitrosIniciales = table.Column<int>(type: "integer", nullable: false),
                    Mililitros = table.Column<int>(type: "integer", nullable: false),
                    FechaCreacionUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    FechaActualizacionUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    FechaEliminacionUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RegistrosHidratacionPacientes", x => x.Id);
                    table.CheckConstraint("CK_RegistroHidratacion_Mililitros", "\"Mililitros\" BETWEEN 1 AND 10000 AND \"MililitrosIniciales\" BETWEEN 1 AND 10000");
                    table.ForeignKey(
                        name: "FK_RegistrosHidratacionPacientes_ComplementosDiasPacientes_Pac~",
                        columns: x => new { x.PacienteId, x.Fecha },
                        principalTable: "ComplementosDiasPacientes",
                        principalColumns: new[] { "PacienteId", "Fecha" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RegistrosTomasSuplementosPacientes",
                columns: table => new
                {
                    PacienteId = table.Column<int>(type: "integer", nullable: false),
                    Fecha = table.Column<DateOnly>(type: "date", nullable: false),
                    ItemSuplementacionId = table.Column<int>(type: "integer", nullable: false),
                    Estado = table.Column<int>(type: "integer", nullable: false),
                    FechaEjecucionUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    FechaCreacionUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    FechaActualizacionUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RegistrosTomasSuplementosPacientes", x => new { x.PacienteId, x.Fecha, x.ItemSuplementacionId });
                    table.CheckConstraint("CK_RegistroToma_Estado", "\"Estado\" IN (0, 1, 2) AND (\"Estado\" = 1 OR \"FechaEjecucionUtc\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_RegistrosTomasSuplementosPacientes_ComplementosDiasPaciente~",
                        columns: x => new { x.PacienteId, x.Fecha },
                        principalTable: "ComplementosDiasPacientes",
                        principalColumns: new[] { "PacienteId", "Fecha" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ComplementosDiasPacientes_PacienteId_VigenciaSuplementacion~",
                table: "ComplementosDiasPacientes",
                columns: new[] { "PacienteId", "VigenciaSuplementacionId" });

            migrationBuilder.CreateIndex(
                name: "IX_RegistrosHidratacionPacientes_PacienteId_ClaveIdempotencia",
                table: "RegistrosHidratacionPacientes",
                columns: new[] { "PacienteId", "ClaveIdempotencia" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RegistrosHidratacionPacientes_PacienteId_Fecha",
                table: "RegistrosHidratacionPacientes",
                columns: new[] { "PacienteId", "Fecha" });

            migrationBuilder.CreateIndex(
                name: "IX_VigenciasComplementosPacientes_PacienteId_FechaDesde_Id",
                table: "VigenciasComplementosPacientes",
                columns: new[] { "PacienteId", "FechaDesde", "Id" });

            // Los planes anteriores carecen de historial de complementos. El plan activo solo se acredita desde esta incorporación.
            migrationBuilder.Sql("""
                LOCK TABLE "Dietas", "HidratacionesDietas", "SuplementacionesDietas", "ItemsSuplementacion" IN SHARE MODE;

                WITH incorporacion AS MATERIALIZED (SELECT clock_timestamp() AS instante)
                INSERT INTO "VigenciasComplementosPacientes"
                    ("PacienteId", "FechaDesde", "FechaCreacionUtc", "DietaId", "VersionDieta", "InicioPlan", "FinPlan",
                     "ObjetivoMililitros", "ObjetivoVasos", "IndicacionesJson")
                SELECT d."PacienteId", (c.instante AT TIME ZONE 'America/Argentina/Buenos_Aires')::date, c.instante,
                    d."Id", d."Version", d."FechaInicio", d."FechaFin",
                    CASE WHEN h."MililitrosDiarios" > 0 THEN h."MililitrosDiarios" END,
                    CASE WHEN h."VasosDiarios" > 0 THEN h."VasosDiarios" END,
                    COALESCE((SELECT jsonb_agg(jsonb_build_object(
                        'itemSuplementacionId', i."Id", 'nombre', i."Nombre", 'cantidad', i."Cantidad", 'unidad', i."Unidad",
                        'momento', i."Momento", 'indicaciones', i."Indicaciones", 'orden', i."Orden") ORDER BY i."Orden", i."Id")
                        FROM "ItemsSuplementacion" i WHERE i."SuplementacionDietaId" = s."Id"), '[]'::jsonb)
                FROM "Dietas" d CROSS JOIN incorporacion c
                LEFT JOIN "HidratacionesDietas" h ON h."DietaId" = d."Id"
                LEFT JOIN "SuplementacionesDietas" s ON s."DietaId" = d."Id"
                WHERE d."Estado" = 2;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "RegistrosHidratacionPacientes");

            migrationBuilder.DropTable(
                name: "RegistrosTomasSuplementosPacientes");

            migrationBuilder.DropTable(
                name: "ComplementosDiasPacientes");

            migrationBuilder.DropTable(
                name: "VigenciasComplementosPacientes");
        }
    }
}
