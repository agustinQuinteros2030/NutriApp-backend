namespace NutriApi.Calculos;

public static class CalculadoraNutricional
{
    public static ResultadoCalculoNutricional Calcular(
        decimal cantidadConsumida,
        decimal cantidadBase,
        decimal? caloriasBase,
        decimal? proteinasBase,
        decimal? carbohidratosBase,
        decimal? grasasBase)
        => Calcular(cantidadConsumida, cantidadBase, caloriasBase, proteinasBase, carbohidratosBase, grasasBase,
            tolerarDesbordamientoPorNutriente: false);

    internal static ResultadoCalculoNutricional Calcular(
        decimal cantidadConsumida,
        decimal cantidadBase,
        decimal? caloriasBase,
        decimal? proteinasBase,
        decimal? carbohidratosBase,
        decimal? grasasBase,
        bool tolerarDesbordamientoPorNutriente)
    {
        if (cantidadConsumida <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(cantidadConsumida),
                "La cantidad consumida debe ser mayor a cero."
            );
        }

        if (cantidadBase <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(cantidadBase),
                "La cantidad base del alimento debe ser mayor a cero."
            );
        }


        var factor =
            cantidadConsumida /
            cantidadBase;


        return new ResultadoCalculoNutricional
        {
            Cantidad =
                cantidadConsumida,

            Factor =
                Math.Round(
                    factor,
                    4
                ),

            Calorias =
                CalcularValor(
                    caloriasBase,
                    factor,
                    tolerarDesbordamientoPorNutriente
                ),

            Proteinas =
                CalcularValor(
                    proteinasBase,
                    factor,
                    tolerarDesbordamientoPorNutriente
                ),

            Carbohidratos =
                CalcularValor(
                    carbohidratosBase,
                    factor,
                    tolerarDesbordamientoPorNutriente
                ),

            Grasas =
                CalcularValor(
                    grasasBase,
                    factor,
                    tolerarDesbordamientoPorNutriente
                )
        };
    }


    private static decimal? CalcularValor(
        decimal? valorBase,
        decimal factor,
        bool tolerarDesbordamiento)
    {
        if (!valorBase.HasValue)
        {
            return null;
        }


        try
        {
            return Math.Round(valorBase.Value * factor, 2);
        }
        catch (OverflowException) when (tolerarDesbordamiento)
        {
            return null;
        }
    }
}
