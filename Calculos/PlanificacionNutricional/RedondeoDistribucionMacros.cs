using static NutriApi.Calculos.PlanificacionNutricional.PrecisionPlanificacion;

namespace NutriApi.Calculos.PlanificacionNutricional;

internal static class RedondeoDistribucionMacros
{
    private const decimal Centesimo = 0.01m;

    internal static decimal[]? ConservarPorMayorResto(decimal objetivo, decimal[] valores)
    {
        var publicado = valores.Select(v => Math.Round(v, 2, MidpointRounding.ToZero)).ToArray();
        var meta = Redondear(objetivo)!.Value;
        var pendiente = meta - Indicador(() => publicado.Sum());
        if (pendiente is null || pendiente < 0m || pendiente > valores.Length * Centesimo)
        {
            return null;
        }

        // Cada centésimo va al mayor resto fraccionario. Los empates siguen el orden de entrada.
        foreach (var indice in Enumerable.Range(0, valores.Length).OrderByDescending(i => valores[i] - publicado[i]).ThenBy(i => i))
        {
            if (pendiente == 0m)
            {
                break;
            }
            var aumentado = Indicador(() => publicado[indice] + Centesimo);
            if (aumentado - publicado[indice] == Centesimo)
            {
                publicado[indice] = aumentado!.Value;
                pendiente -= Centesimo;
            }
        }
        return pendiente == 0m && Indicador(() => publicado.Sum()) == meta ? publicado : null;
    }

    internal static decimal[]? ConservarEnRestante(decimal objetivo, decimal[] valores, int restante)
    {
        var publicado = valores.Select(v => Redondear(v)!.Value).ToArray();
        var fijo = Indicador(() => publicado.Where((_, i) => i != restante).Sum());
        var disponible = Redondear(objetivo) - fijo;
        if (disponible is not >= 0m)
        {
            return null;
        }
        publicado[restante] = disponible.Value;
        return Indicador(() => publicado.Sum()) == Redondear(objetivo) ? publicado : null;
    }
}
