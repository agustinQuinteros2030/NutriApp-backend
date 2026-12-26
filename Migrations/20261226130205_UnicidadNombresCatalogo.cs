using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NutriApi.Migrations
{
    /// <inheritdoc />
    public partial class UnicidadNombresCatalogo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Índices de expresión de PostgreSQL. No requieren columnas adicionales.
            foreach (var tabla in new[] { "Alimentos", "CategoriasAlimentos", "GruposEquivalencias" })
            {
                migrationBuilder.Sql($"""
                    DO $catalogo$
                    BEGIN
                        IF EXISTS (
                            SELECT 1 FROM "{tabla}"
                            GROUP BY "NutricionistaId", lower(btrim("Nombre"))
                            HAVING count(*) > 1
                        ) THEN
                            RAISE EXCEPTION 'Hay nombres duplicados por nutricionista en {tabla}. Revisalos antes de aplicar la migración.';
                        END IF;
                    END;
                    $catalogo$;

                    CREATE UNIQUE INDEX "UX_{tabla}_Nutricionista_NombreNormalizado"
                        ON "{tabla}" ("NutricionistaId", lower(btrim("Nombre")));
                    """);
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex("UX_GruposEquivalencias_Nutricionista_NombreNormalizado");
            migrationBuilder.DropIndex("UX_CategoriasAlimentos_Nutricionista_NombreNormalizado");
            migrationBuilder.DropIndex("UX_Alimentos_Nutricionista_NombreNormalizado");
        }
    }
}
