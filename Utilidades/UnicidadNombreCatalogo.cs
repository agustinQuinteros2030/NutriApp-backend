using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace NutriApi.Utilidades;

internal static class UnicidadNombreCatalogo
{
    internal static bool EsDuplicado(DbUpdateException error) =>
        error.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: "IX_Alimentos_NutricionistaId_Nombre"
                or "IX_CategoriasAlimentos_NutricionistaId_Nombre"
                or "UX_Alimentos_Nutricionista_NombreNormalizado"
                or "UX_CategoriasAlimentos_Nutricionista_NombreNormalizado"
                or "UX_GruposEquivalencias_Nutricionista_NombreNormalizado"
        };
}
