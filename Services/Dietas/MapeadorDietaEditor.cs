using NutriApi.Calculos;
using NutriApi.DTOs.Dietas;
using NutriApp.Enums;
using NutriApp.Models.Dietas;

namespace NutriApi.Services.Dietas;

internal static class MapeadorDietaEditor
{
    internal static bool EsCompatible(Comida comida) => DetectarIncompatibilidad(comida) is null;

    public static DietaEditorDto Mapear(Dieta dieta, DietaDetalleDto detalle)
    {
        var comidas = dieta.Comidas.OrderBy(c => c.Orden).ThenBy(c => c.Id).ToList();
        var incompatibilidades = new List<IncompatibilidadDietaEditorDto>();

        foreach (var comida in comidas)
        {
            var codigo = DetectarIncompatibilidad(comida);

            if (codigo is not null)
            {
                incompatibilidades.Add(new IncompatibilidadDietaEditorDto(comida.Id, codigo));
            }
        }

        var compatible = incompatibilidades.Count == 0;

        return new DietaEditorDto(
            detalle,
            compatible ? "Simple" : "Avanzado",
            compatible && dieta.Estado != EstadoDieta.Archivada,
            incompatibilidades,
            compatible ? comidas.Select(MapearComida).ToList() : [],
            dieta.Hidratacion is null
                ? null
                : ComplementoDietaService.MapearHidratacion(dieta.Hidratacion),
            dieta.Suplementacion is null
                ? null
                : ComplementoDietaService.MapearSuplementacion(dieta.Suplementacion)
        );
    }

    private static string? DetectarIncompatibilidad(Comida comida)
    {
        if (comida.Secciones.Count == 0)
        {
            return "ComidaSinSeccion";
        }

        if (comida.Secciones.Count > 1)
        {
            return "MultiplesSecciones";
        }

        var seccion = comida.Secciones.Single();

        if (seccion.Tipo != TipoSeccionComida.General)
        {
            return "SeccionNoGeneral";
        }

        if (seccion.Opciones.Count == 0)
        {
            return "ComidaSinMenus";
        }

        if (seccion.Opciones.Count(o => o.EsPredeterminada) != 1)
        {
            return "MenuPredeterminadoInvalido";
        }

        if (seccion.Opciones.Any(o => o.Items.Count == 0))
        {
            return "MenuSinAlimentos";
        }

        if (seccion.Opciones.SelectMany(o => o.Items).Any(i =>
            i.Alimento is null
            || !i.Alimento.Activo
            || CalculadoraTotalesNutricionales.CalcularItem(i) is null))
        {
            return "AlimentoIncompatible";
        }

        return null;
    }

    private static ComidaEditorDto MapearComida(Comida comida)
    {
        var seccion = comida.Secciones.Single();
        var menus = seccion.Opciones
            .OrderBy(o => o.Orden)
            .ThenBy(o => o.Id)
            .Select(MapearMenu)
            .ToList();

        return new ComidaEditorDto(
            comida.Id,
            comida.Tipo.ToString(),
            comida.Nombre,
            comida.Orden,
            comida.Observaciones,
            seccion.Nombre,
            seccion.Observaciones,
            comida.ObjetivoCalorias,
            comida.ObjetivoProteinas,
            comida.ObjetivoCarbohidratos,
            comida.ObjetivoGrasas,
            menus.SingleOrDefault(m => m.EsPredeterminado)?.Totales
                ?? MapeadorTotalesNutricionales.Mapear(
                    CalculadoraTotalesNutricionales.CalcularSecciones(comida.Secciones)
                ),
            menus
        );
    }

    private static MenuEditorDto MapearMenu(OpcionSeccionComida opcion)
    {
        var totales = MapeadorTotalesNutricionales.Mapear(
            CalculadoraTotalesNutricionales.CalcularOpcion(opcion.Items)
        );
        if (opcion.Items.Count == 0)
        {
            totales.EsCompleto = false;
        }

        return new MenuEditorDto(
            opcion.Id,
            opcion.Nombre,
            opcion.Orden,
            opcion.EsPredeterminada,
            opcion.Observaciones,
            totales,
            opcion.Items.OrderBy(i => i.Orden).ThenBy(i => i.Id).Select(MapearItem).ToList()
        );
    }

    internal static PrevisualizacionDietaEditorDto Previsualizar(
        Dieta dieta,
        IReadOnlyList<ErrorDietaEditorDto> advertencias,
        IReadOnlyList<EliminacionDietaEditorDto> eliminaciones
    )
    {
        var comidas = dieta.Comidas.OrderBy(c => c.Orden)
            .ThenBy(c => c.Id)
            .Select(MapearComida)
            .ToList();
        var totales = MapeadorTotalesNutricionales.Mapear(
            CalculadoraTotalesNutricionales.CalcularSecciones(dieta.Comidas.SelectMany(c => c.Secciones))
        );
        totales.EsCompleto &= comidas.All(c => c.Totales.EsCompleto);

        return new(totales, comidas, advertencias, eliminaciones);
    }

    private static ItemMenuEditorDto MapearItem(ItemOpcionComida item)
    {
        var calculo = CalculadoraTotalesNutricionales.CalcularItem(item);

        return new ItemMenuEditorDto(
            item.Id,
            item.AlimentoId,
            item.Alimento.Nombre,
            item.Cantidad,
            item.UnidadMedida.ToString(),
            item.Orden,
            item.Indicaciones,
            calculo is null ? null : new NutricionCalculadaDto
            {
                Calorias = calculo.Calorias,
                Proteinas = calculo.Proteinas,
                Carbohidratos = calculo.Carbohidratos,
                Grasas = calculo.Grasas
            },
            item.Alternativas.OrderBy(a => a.Id)
                .Select(a => new AlternativaItemEditorDto(
                    a.Id, a.AlimentoId, a.GrupoEquivalenciaId, a.Activa
                ))
                .ToList()
        );
    }
}
