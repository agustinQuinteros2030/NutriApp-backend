using NutriApp.Models.Dietas;
using static NutriApi.Calculos.PlanificacionNutricional.PrecisionPlanificacion;
using Valores = NutriApi.Calculos.PlanificacionNutricional.IndicadoresMenu<decimal?>;

namespace NutriApi.Calculos.PlanificacionNutricional;

internal static class CalculadoraOpcionesPlanificadas
{
    internal static Valores SinDatos { get; } = new(null, null, null, null);
    private static Valores Cero { get; } = new(0m, 0m, 0m, 0m);

    internal sealed record AporteOpcion(Valores Total, Valores Minimos, Valores Maximos,
        IReadOnlyList<AporteReemplazo> Reemplazos, IReadOnlyList<DiagnosticoMenu> Diagnosticos);

    internal sealed record AporteReemplazo(AlternativaItemComida Alternativa, int ItemId, decimal? Cantidad, string? Unidad,
        Valores Aporte, DiagnosticoMenu? Diagnostico = null);

    internal static AporteOpcion Calcular(OpcionSeccionComida opcion, IReadOnlySet<(int, int)>? membresias)
    {
        if (opcion.Items.Count == 0)
        {
            return new(SinDatos, SinDatos, SinDatos, [], [new(CodigoDiagnosticoMenu.MenuSinAlimentos)]);
        }

        var diagnosticos = new List<DiagnosticoMenu>();
        var items = opcion.Items.OrderBy(i => i.Orden).ThenBy(i => i.Id).ToArray();
        var aportes = items.Select(i => CalcularItem(i, diagnosticos)).ToArray();
        var otrosAportes = SumarExcepto(aportes, diagnosticos);
        var minimos = new Valores[items.Length];
        var maximos = new Valores[items.Length];
        var reemplazos = new List<AporteReemplazo>();
        for (var i = 0; i < items.Length; i++)
        {
            var variantes = new List<Valores> { aportes[i] };
            foreach (var alternativa in items[i].Alternativas.Where(a => a.Activa).OrderBy(a => a.Id).ThenBy(a => a.AlimentoId))
            {
                var reemplazo = CalcularReemplazo(items[i], alternativa, membresias);
                if (reemplazo.Diagnostico is not null) diagnosticos.Add(reemplazo.Diagnostico);
                if (reemplazo.Diagnostico?.Codigo == CodigoDiagnosticoMenu.ReemplazoNoAplicable) continue;

                variantes.Add(reemplazo.Aporte);
                reemplazos.Add(reemplazo with { Aporte = Sumar(otrosAportes[i], reemplazo.Aporte, diagnosticos) });
            }
            minimos[i] = Extremos(variantes, minimo: true);
            maximos[i] = Extremos(variantes, minimo: false);
        }

        return new(Sumar(aportes, diagnosticos), Sumar(minimos, diagnosticos), Sumar(maximos, diagnosticos),
            reemplazos.AsReadOnly(), Array.AsReadOnly(diagnosticos.Distinct().ToArray()));
    }

    private static Valores CalcularItem(ItemOpcionComida item, List<DiagnosticoMenu> diagnosticos)
    {
        ResultadoCalculoNutricional? calculo;
        try
        {
            calculo = Enum.IsDefined(item.UnidadMedida)
                ? CalculadoraTotalesNutricionales.CalcularItem(item, tolerarDesbordamientoPorNutriente: true)
                : null;
        }
        catch (OverflowException)
        {
            diagnosticos.Add(new(CodigoDiagnosticoMenu.DesbordamientoDecimal));
            return SinDatos;
        }

        if (calculo is null)
        {
            diagnosticos.Add(new(CodigoDiagnosticoMenu.AlimentoSinCalculo));
            return SinDatos;
        }

        var calculados = new Valores(calculo.Calorias, calculo.Proteinas, calculo.Carbohidratos, calculo.Grasas);
        var bases = new Valores(item.Alimento.Calorias, item.Alimento.Proteinas, item.Alimento.Carbohidratos, item.Alimento.Grasas);
        return Valores.Crear(n =>
        {
            var valor = calculados[n];
            if (valor is null && bases[n].HasValue) diagnosticos.Add(new(CodigoDiagnosticoMenu.DesbordamientoDecimal));
            if (bases[n] < 0m)
            {
                diagnosticos.Add(new(CodigoDiagnosticoMenu.AlimentoSinCalculo));
                return null;
            }
            return valor;
        });
    }

    private static AporteReemplazo CalcularReemplazo(ItemOpcionComida item, AlternativaItemComida alternativa,
        IReadOnlySet<(int, int)>? membresias)
    {
        AporteReemplazo Problema(CodigoDiagnosticoMenu codigo) =>
            new(alternativa, item.Id, null, null, SinDatos, new(codigo));

        var origen = item.Alimento;
        var destino = alternativa.Alimento;
        var grupo = alternativa.GrupoEquivalencia;
        var grupoId = alternativa.GrupoEquivalenciaId;
        if (membresias is not null && (!membresias.Contains((grupoId, item.AlimentoId))
            || !membresias.Contains((grupoId, alternativa.AlimentoId))))
        {
            return Problema(CodigoDiagnosticoMenu.ReemplazoNoAplicable);
        }
        if (origen is null || destino is null || grupo is null)
        {
            return Problema(CodigoDiagnosticoMenu.ReemplazoSinVerificar);
        }
        if (!origen.Activo || !destino.Activo || !grupo.Activo || item.AlimentoId == alternativa.AlimentoId
            || origen.NutricionistaId != destino.NutricionistaId || origen.NutricionistaId != grupo.NutricionistaId
            || !Enum.IsDefined(grupo.Criterio) || !Enum.IsDefined(destino.UnidadBase))
        {
            return Problema(CodigoDiagnosticoMenu.ReemplazoNoAplicable);
        }
        if (membresias is null || item.UnidadMedida != origen.UnidadBase || item.Cantidad <= 0m
            || origen.CantidadBase <= 0m || destino.CantidadBase <= 0m
            || CalculadoraEquivalencias.ObtenerValorCriterio(origen, grupo.Criterio) is not > 0m
            || CalculadoraEquivalencias.ObtenerValorCriterio(destino, grupo.Criterio) is not > 0m)
        {
            return Problema(CodigoDiagnosticoMenu.ReemplazoSinVerificar);
        }

        var cantidad = Indicador(() => CalculadoraEquivalencias.CalcularCantidadDestino(item.Cantidad, origen, destino, grupo.Criterio));
        if (cantidad is null) return Problema(CodigoDiagnosticoMenu.DesbordamientoDecimal);
        if (cantidad <= 0m) return Problema(CodigoDiagnosticoMenu.ReemplazoNoAplicable);

        var diagnosticos = new List<DiagnosticoMenu>();
        var aporte = CalcularItem(new ItemOpcionComida
        {
            Alimento = destino, Cantidad = cantidad.Value, UnidadMedida = destino.UnidadBase
        }, diagnosticos);
        return new(alternativa, item.Id, cantidad, destino.UnidadBase.ToString(), aporte, diagnosticos.FirstOrDefault());
    }

    internal static Valores Extremos(IReadOnlyList<Valores> alternativas, bool minimo) => Valores.Crear(n =>
    {
        if (alternativas.Count == 0 || alternativas.Any(a => a[n] is null)) return null;
        return minimo ? alternativas.Min(a => a[n]) : alternativas.Max(a => a[n]);
    });

    internal static Valores Sumar(IEnumerable<Valores> valores, List<DiagnosticoMenu> diagnosticos) =>
        valores.Aggregate(Cero, (acumulado, actual) => Sumar(acumulado, actual, diagnosticos));

    internal static Valores Sumar(Valores izquierda, Valores derecha, List<DiagnosticoMenu> diagnosticos) => Valores.Crear(n =>
    {
        if (izquierda[n] is not decimal a || derecha[n] is not decimal b) return null;
        var valor = Indicador(() => a + b);
        if (valor is null) diagnosticos.Add(new(CodigoDiagnosticoMenu.DesbordamientoDecimal));
        return valor;
    });

    // Sumas de prefijo y sufijo. Un aporte ausente invalida solo las combinaciones que lo incluyen.
    internal static Valores[] SumarExcepto(IReadOnlyList<Valores> aportes, List<DiagnosticoMenu> diagnosticos)
    {
        var otros = new Valores[aportes.Count];
        var anteriores = Cero;
        for (var i = 0; i < aportes.Count; i++)
        {
            otros[i] = anteriores;
            if (i < aportes.Count - 1) anteriores = Sumar(anteriores, aportes[i], diagnosticos);
        }
        var posteriores = Cero;
        for (var i = aportes.Count - 1; i >= 0; i--)
        {
            otros[i] = Sumar(otros[i], posteriores, diagnosticos);
            if (i > 0) posteriores = Sumar(aportes[i], posteriores, diagnosticos);
        }
        return otros;
    }
}
