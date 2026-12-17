using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace NutriApi.Migrations
{
    /// <inheritdoc />
    public partial class AgregarGruposNutricionales : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "GrupoNutricionalId",
                table: "Alimentos",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "GruposNutricionales",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    NutricionistaId = table.Column<int>(type: "integer", nullable: false),
                    Nombre = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    NombreNormalizado = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    CodigoInicial = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    Activo = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GruposNutricionales", x => x.Id);
                    table.UniqueConstraint("AK_GruposNutricionales_NutricionistaId_Id", x => new { x.NutricionistaId, x.Id });
                    table.ForeignKey(
                        name: "FK_GruposNutricionales_AspNetUsers_NutricionistaId",
                        column: x => x.NutricionistaId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Alimentos_NutricionistaId_GrupoNutricionalId",
                table: "Alimentos",
                columns: new[] { "NutricionistaId", "GrupoNutricionalId" });

            migrationBuilder.CreateIndex(
                name: "IX_GruposNutricionales_NutricionistaId_CodigoInicial",
                table: "GruposNutricionales",
                columns: new[] { "NutricionistaId", "CodigoInicial" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_GruposNutricionales_NutricionistaId_NombreNormalizado",
                table: "GruposNutricionales",
                columns: new[] { "NutricionistaId", "NombreNormalizado" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Alimentos_GruposNutricionales_NutricionistaId_GrupoNutricio~",
                table: "Alimentos",
                columns: new[] { "NutricionistaId", "GrupoNutricionalId" },
                principalTable: "GruposNutricionales",
                principalColumns: new[] { "NutricionistaId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql("""
                INSERT INTO "GruposNutricionales"
                    ("NutricionistaId", "CodigoInicial", "Nombre", "NombreNormalizado", "Activo")
                SELECT usuario."Id", grupos.codigo, grupos.nombre, grupos.normalizado, TRUE
                FROM "AspNetUsers" AS usuario
                CROSS JOIN (VALUES
                    ('PROTEINAS', 'Proteínas', 'PROTEÍNAS'),
                    ('CARBOHIDRATOS', 'Carbohidratos', 'CARBOHIDRATOS'),
                    ('GRASAS_NATURALES', 'Grasas naturales', 'GRASAS NATURALES'),
                    ('VERDURAS', 'Verduras', 'VERDURAS'),
                    ('FRUTAS', 'Frutas', 'FRUTAS'),
                    ('OTROS', 'Otros', 'OTROS')
                ) AS grupos(codigo, nombre, normalizado)
                WHERE usuario."TipoUsuario" = 'Nutricionista';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Alimentos_GruposNutricionales_NutricionistaId_GrupoNutricio~",
                table: "Alimentos");

            migrationBuilder.DropTable(
                name: "GruposNutricionales");

            migrationBuilder.DropIndex(
                name: "IX_Alimentos_NutricionistaId_GrupoNutricionalId",
                table: "Alimentos");

            migrationBuilder.DropColumn(
                name: "GrupoNutricionalId",
                table: "Alimentos");
        }
    }
}
