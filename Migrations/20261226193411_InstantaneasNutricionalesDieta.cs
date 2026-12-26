using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NutriApi.Migrations
{
    /// <inheritdoc />
    public partial class InstantaneasNutricionalesDieta : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "VersionSnapshotNutricional",
                table: "Dietas",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "DietasAlimentosSnapshot",
                columns: table => new
                {
                    DietaId = table.Column<int>(type: "integer", nullable: false),
                    AlimentoId = table.Column<int>(type: "integer", nullable: false),
                    Nombre = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    CantidadBase = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    UnidadBase = table.Column<int>(type: "integer", nullable: false),
                    Calorias = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: true),
                    Proteinas = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: true),
                    Carbohidratos = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: true),
                    Grasas = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: true),
                    FechaCapturaUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    OrigenCaptura = table.Column<int>(type: "integer", nullable: false),
                    VersionEsquema = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DietasAlimentosSnapshot", x => new { x.DietaId, x.AlimentoId });
                    table.CheckConstraint("CK_DAS_Base", "\"CantidadBase\" > 0 AND \"UnidadBase\" IN (1,2,3,4)");
                    table.CheckConstraint("CK_DAS_Captura", "\"VersionEsquema\" > 0 AND \"OrigenCaptura\" IN (1,2)");
                    table.CheckConstraint("CK_DAS_Nutrientes", "\"Calorias\" >= 0 AND \"Proteinas\" >= 0 AND \"Carbohidratos\" >= 0 AND \"Grasas\" >= 0");
                    table.ForeignKey(
                        name: "FK_DietasAlimentosSnapshot_Alimentos_AlimentoId",
                        column: x => x.AlimentoId,
                        principalTable: "Alimentos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DietasAlimentosSnapshot_Dietas_DietaId",
                        column: x => x.DietaId,
                        principalTable: "Dietas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "DietasAlternativasSnapshot",
                columns: table => new
                {
                    AlternativaItemComidaId = table.Column<int>(type: "integer", nullable: false),
                    DietaId = table.Column<int>(type: "integer", nullable: false),
                    AlimentoOrigenId = table.Column<int>(type: "integer", nullable: false),
                    AlimentoDestinoId = table.Column<int>(type: "integer", nullable: false),
                    GrupoEquivalenciaId = table.Column<int>(type: "integer", nullable: false),
                    NombreGrupo = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Criterio = table.Column<int>(type: "integer", nullable: false),
                    FechaCapturaUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    OrigenCaptura = table.Column<int>(type: "integer", nullable: false),
                    VersionEsquema = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DietasAlternativasSnapshot", x => x.AlternativaItemComidaId);
                    table.CheckConstraint("CK_DAltS_Captura", "\"VersionEsquema\" > 0 AND \"OrigenCaptura\" IN (1,2)");
                    table.CheckConstraint("CK_DAltS_Criterio", "\"Criterio\" IN (1,2,3,4)");
                    table.ForeignKey(
                        name: "FK_DietasAlternativasSnapshot_AlternativasItemsComidas_Alterna~",
                        column: x => x.AlternativaItemComidaId,
                        principalTable: "AlternativasItemsComidas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_DietasAlternativasSnapshot_DietasAlimentosSnapshot_DietaId_~",
                        columns: x => new { x.DietaId, x.AlimentoDestinoId },
                        principalTable: "DietasAlimentosSnapshot",
                        principalColumns: new[] { "DietaId", "AlimentoId" });
                    table.ForeignKey(
                        name: "FK_DietasAlternativasSnapshot_DietasAlimentosSnapshot_DietaId~1",
                        columns: x => new { x.DietaId, x.AlimentoOrigenId },
                        principalTable: "DietasAlimentosSnapshot",
                        principalColumns: new[] { "DietaId", "AlimentoId" });
                    table.ForeignKey(
                        name: "FK_DietasAlternativasSnapshot_GruposEquivalencias_GrupoEquival~",
                        column: x => x.GrupoEquivalenciaId,
                        principalTable: "GruposEquivalencias",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_Dietas_VersionSnapshotNutricional",
                table: "Dietas",
                sql: "\"VersionSnapshotNutricional\" > 0");

            migrationBuilder.CreateIndex(
                name: "IX_DietasAlimentosSnapshot_AlimentoId",
                table: "DietasAlimentosSnapshot",
                column: "AlimentoId");

            migrationBuilder.CreateIndex(
                name: "IX_DietasAlternativasSnapshot_DietaId_AlimentoDestinoId",
                table: "DietasAlternativasSnapshot",
                columns: new[] { "DietaId", "AlimentoDestinoId" });

            migrationBuilder.CreateIndex(
                name: "IX_DietasAlternativasSnapshot_DietaId_AlimentoOrigenId",
                table: "DietasAlternativasSnapshot",
                columns: new[] { "DietaId", "AlimentoOrigenId" });

            migrationBuilder.CreateIndex(
                name: "IX_DietasAlternativasSnapshot_GrupoEquivalenciaId",
                table: "DietasAlternativasSnapshot",
                column: "GrupoEquivalenciaId");

            // Una sola transacción. Las tablas temporales se eliminan al confirmar.
            // Se incluye todo menú y alternativa, incluso si ya no están activos.
            migrationBuilder.Sql("""
                LOCK TABLE "Comidas", "SeccionesComidas", "OpcionesSeccionesComidas",
                    "ItemsOpcionesComidas", "AlternativasItemsComidas", "Alimentos",
                    "GruposEquivalencias" IN SHARE MODE;

                CREATE TEMP TABLE tmp_snapshot_items ON COMMIT DROP AS
                SELECT d."Id" AS dieta, p."NutricionistaId" AS profesional, i."Id" AS item,
                       i."AlimentoId" AS origen, i."UnidadMedida" AS unidad
                FROM "Dietas" d
                JOIN "AspNetUsers" p ON p."Id" = d."PacienteId" AND p."TipoUsuario" = 'Paciente'
                JOIN "Comidas" c ON c."DietaId" = d."Id"
                JOIN "SeccionesComidas" s ON s."ComidaId" = c."Id"
                JOIN "OpcionesSeccionesComidas" o ON o."SeccionComidaId" = s."Id"
                JOIN "ItemsOpcionesComidas" i ON i."OpcionSeccionComidaId" = o."Id"
                WHERE d."Estado" IN (2, 3);

                CREATE TEMP TABLE tmp_snapshot_alternativas ON COMMIT DROP AS
                SELECT i.dieta, i.profesional, i.origen, a."Id" AS alternativa,
                       a."AlimentoId" AS destino, a."GrupoEquivalenciaId" AS grupo
                FROM tmp_snapshot_items i
                JOIN "AlternativasItemsComidas" a ON a."ItemOpcionComidaId" = i.item;

                DO $validar$
                BEGIN
                    IF EXISTS (
                        SELECT 1 FROM "Dietas" d
                        LEFT JOIN "AspNetUsers" p ON p."Id" = d."PacienteId" AND p."TipoUsuario" = 'Paciente'
                        WHERE d."Estado" IN (2, 3) AND (p."NutricionistaId" IS NULL OR
                            (d."Estado" = 2 AND NOT EXISTS (SELECT 1 FROM tmp_snapshot_items i WHERE i.dieta = d."Id")))
                    ) THEN
                        RAISE EXCEPTION 'Hay dietas sin profesional o dietas activas sin ítems.';
                    END IF;
                    IF EXISTS (
                        SELECT 1 FROM tmp_snapshot_items i
                        LEFT JOIN "Alimentos" a ON a."Id" = i.origen AND a."NutricionistaId" = i.profesional
                        WHERE a."Id" IS NULL OR a."UnidadBase" <> i.unidad OR btrim(a."Nombre") = ''
                    ) THEN
                        RAISE EXCEPTION 'Hay alimentos de dieta ausentes, ajenos o con unidad incompatible.';
                    END IF;
                    IF EXISTS (
                        SELECT 1 FROM tmp_snapshot_alternativas r
                        LEFT JOIN "Alimentos" a ON a."Id" = r.destino AND a."NutricionistaId" = r.profesional
                        LEFT JOIN "GruposEquivalencias" g ON g."Id" = r.grupo AND g."NutricionistaId" = r.profesional
                        WHERE a."Id" IS NULL OR g."Id" IS NULL OR btrim(a."Nombre") = '' OR btrim(g."Nombre") = ''
                    ) THEN
                        RAISE EXCEPTION 'Hay alternativas con alimentos o grupos ausentes o ajenos.';
                    END IF;
                END;
                $validar$;

                INSERT INTO "DietasAlimentosSnapshot"
                    ("DietaId", "AlimentoId", "Nombre", "CantidadBase", "UnidadBase", "Calorias",
                     "Proteinas", "Carbohidratos", "Grasas", "FechaCapturaUtc", "OrigenCaptura", "VersionEsquema")
                SELECT r.dieta, a."Id", a."Nombre", a."CantidadBase", a."UnidadBase", a."Calorias",
                       a."Proteinas", a."Carbohidratos", a."Grasas", CURRENT_TIMESTAMP, 2, 1
                FROM (
                    SELECT dieta, origen AS alimento FROM tmp_snapshot_items
                    UNION
                    SELECT dieta, destino FROM tmp_snapshot_alternativas
                ) r JOIN "Alimentos" a ON a."Id" = r.alimento;

                INSERT INTO "DietasAlternativasSnapshot"
                    ("AlternativaItemComidaId", "DietaId", "AlimentoOrigenId", "AlimentoDestinoId",
                     "GrupoEquivalenciaId", "NombreGrupo", "Criterio", "FechaCapturaUtc", "OrigenCaptura", "VersionEsquema")
                SELECT r.alternativa, r.dieta, r.origen, r.destino, g."Id", g."Nombre", g."Criterio",
                       CURRENT_TIMESTAMP, 2, 1
                FROM tmp_snapshot_alternativas r JOIN "GruposEquivalencias" g ON g."Id" = r.grupo;

                UPDATE "Dietas" SET "VersionSnapshotNutricional" = 1 WHERE "Estado" IN (2, 3);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DietasAlternativasSnapshot");

            migrationBuilder.DropTable(
                name: "DietasAlimentosSnapshot");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Dietas_VersionSnapshotNutricional",
                table: "Dietas");

            migrationBuilder.DropColumn(
                name: "VersionSnapshotNutricional",
                table: "Dietas");
        }
    }
}
