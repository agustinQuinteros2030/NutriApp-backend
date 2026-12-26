using NutriApi.DTOs.Dietas;
using NutriApp.Models.Alimentos;

namespace NutriApi.Services.Dietas;

internal static class ValidacionEdicionDieta
{
    internal static string? Vigencia(DateOnly? inicio, DateOnly? fin, bool previsualizacion = false)
    {
        if (!previsualizacion && inicio.GetValueOrDefault() == default)
            return "La fecha de inicio es obligatoria.";

        return fin < inicio ? "La fecha de fin no puede ser anterior a la fecha de inicio." : null;
    }

    internal static bool CantidadValida(decimal cantidad, decimal maximo) =>
        cantidad >= 0.01m && cantidad <= maximo && decimal.Round(cantidad, 2) == cantidad;

    internal static bool Disponible(Alimento alimento) => alimento.Activo && alimento.CantidadBase > 0 && Enum.IsDefined(alimento.UnidadBase);

    internal static bool ObjetivoValido(decimal? objetivo) =>
        objetivo is null || objetivo == 0 || CantidadValida(objetivo.Value, 99999999.99m);

    internal static string? Objetivos(ActualizarObjetivosNutricionalesDto dto)
    {
        decimal?[] valores = [dto.ObjetivoCalorias, dto.ObjetivoProteinas, dto.ObjetivoCarbohidratos, dto.ObjetivoGrasas];
        if (valores.Any(v => v is < 0m or > 99999999.99m))
            return "Los objetivos deben estar entre 0 y 99999999.99.";

        return valores.All(ObjetivoValido) ? null : "Los objetivos admiten hasta dos decimales.";
    }
}
