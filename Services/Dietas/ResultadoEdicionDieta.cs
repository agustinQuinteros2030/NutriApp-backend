using NutriApi.DTOs.Dietas;

namespace NutriApi.Services.Dietas;

public sealed record ResultadoEdicionDieta<T>(
    T? Datos,
    TipoErrorDieta TipoError = TipoErrorDieta.Ninguno,
    IReadOnlyList<ErrorDietaEditorDto>? Errores = null,
    IReadOnlyList<EliminacionDietaEditorDto>? EliminacionesRequeridas = null
) where T : class
{
    internal static ResultadoEdicionDieta<T> Fallo(
        TipoErrorDieta tipo, string codigo, string campo, string mensaje
    ) => new(null, tipo, [new(codigo, campo, mensaje)]);
}
