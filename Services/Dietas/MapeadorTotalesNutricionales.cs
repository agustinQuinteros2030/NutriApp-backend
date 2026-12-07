using NutriApi.Calculos;
using NutriApi.DTOs.Dietas;

namespace NutriApi.Services.Dietas;

internal static class MapeadorTotalesNutricionales
{
    public static TotalesNutricionalesDto Mapear(
        ResultadoTotalesNutricionales resultado
    )
    {
        return new TotalesNutricionalesDto
        {
            Calorias = resultado.Calorias,

            Proteinas = resultado.Proteinas,

            Carbohidratos = resultado.Carbohidratos,

            Grasas = resultado.Grasas,

            CantidadItems = resultado.CantidadItems,

            ItemsSinCalculo = resultado.ItemsSinCalculo,

            SeccionesSinOpcionPredeterminada =
                resultado.SeccionesSinOpcionPredeterminada,

            EsCompleto = resultado.EsCompleto,
        };
    }
}