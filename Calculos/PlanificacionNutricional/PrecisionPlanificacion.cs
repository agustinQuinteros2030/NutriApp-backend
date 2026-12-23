namespace NutriApi.Calculos.PlanificacionNutricional;

internal static class PrecisionPlanificacion
{
    // Redondear al publicar. El total calculado puede diferir de la suma de valores visibles ya redondeados.
    internal static decimal? Redondear(decimal? valor)
    {
        if (!valor.HasValue)
        {
            return null;
        }
        var redondeado = Math.Round(valor.Value, 2, MidpointRounding.AwayFromZero);
        return redondeado == 0m ? 0m : redondeado;
    }

    // Solo se usa con un denominador positivo. Un porcentaje que excede decimal no invalida los valores de origen.
    internal static decimal? Porcentaje(decimal numerador, decimal denominador) =>
        Indicador(() => numerador / denominador * 100m);

    internal static decimal? Indicador(Func<decimal> calcular)
    {
        try
        {
            return calcular();
        }
        catch (OverflowException)
        {
            return null;
        }
    }
}
