using static NutriApi.Calculos.PlanificacionNutricional.PrecisionPlanificacion;

namespace NutriApi.Calculos.PlanificacionNutricional;

internal static class CalculadoraMacronutrientes
{
    internal const decimal KcalPorGramoProteina = 4m;
    internal const decimal KcalPorGramoCarbohidrato = 4m;
    internal const decimal KcalPorGramoGrasa = 9m;

    internal static ResultadoMacronutrientes Calcular(EntradaMacronutrientes entrada)
    {
        ArgumentNullException.ThrowIfNull(entrada);

        var faltantes = new List<CampoPlanificacion>();
        var errores = new List<ErrorPlanificacion>();
        var advertencias = new List<AdvertenciaPlanificacion>();
        var macros = new[]
        {
            new CalculoMacro(CampoPlanificacion.Proteinas, entrada.Proteinas, KcalPorGramoProteina),
            new CalculoMacro(CampoPlanificacion.Carbohidratos, entrada.Carbohidratos, KcalPorGramoCarbohidrato),
            new CalculoMacro(CampoPlanificacion.Grasas, entrada.Grasas, KcalPorGramoGrasa)
        };
        var (peso, objetivo) = ValidarReferencias(entrada, macros, faltantes, errores, advertencias);

        for (var i = 0; i < macros.Length; i++)
        {
            macros[i] = CalcularIndividual(macros[i], peso, objetivo, faltantes, errores);
        }
        ValidarSumaPorcentual(macros, errores);
        CalcularRestante(macros, objetivo, errores);

        var energias = macros.Where(m => m.Energia.HasValue).Select(m => m.Energia!.Value).ToArray();
        decimal? energiaCalculada = null;
        if (energias.Length > 0)
        {
            energiaCalculada = Indicador(() => energias.Sum());
            if (energiaCalculada is null)
            {
                errores.Add(new(CampoPlanificacion.Distribucion, CodigoErrorPlanificacion.DesbordamientoDecimal));
            }
        }

        var estado = errores.Count > 0 ? EstadoCalculoMacronutrientes.Invalido : energias.Length switch
        {
            3 => EstadoCalculoMacronutrientes.Completo,
            0 => EstadoCalculoMacronutrientes.Incompleto,
            _ => EstadoCalculoMacronutrientes.Parcial
        };
        var total = estado == EstadoCalculoMacronutrientes.Completo ? energiaCalculada : null;
        var diferencia = total - objetivo;
        var diferenciaPorcentual = PorcentajeVisible(diferencia, objetivo, advertencias);
        if (Redondear(diferencia) is not (null or 0m))
        {
            advertencias.Add(AdvertenciaPlanificacion.DiferenciaRespectoAlObjetivo);
        }

        var proteinas = Publicar(macros[0], peso, objetivo, total, advertencias);
        var carbohidratos = Publicar(macros[1], peso, objetivo, total, advertencias);
        var grasas = Publicar(macros[2], peso, objetivo, total, advertencias);
        return new ResultadoMacronutrientes(proteinas, carbohidratos, grasas, Redondear(objetivo), Redondear(total),
            Redondear(total.HasValue ? null : energiaCalculada), Redondear(diferencia), diferenciaPorcentual,
            diferencia.HasValue ? Redondear(Math.Max(0m, -diferencia.Value)) : null,
            diferencia.HasValue ? Redondear(Math.Max(0m, diferencia.Value)) : null, estado,
            faltantes.AsReadOnly(), errores.AsReadOnly(), Array.AsReadOnly(advertencias.Distinct().ToArray()))
        {
            ObjetivoSinRedondearKcal = objetivo,
            GramosSinRedondear = (macros[0].Gramos, macros[1].Gramos, macros[2].Gramos)
        };
    }

    private static (decimal? Peso, decimal? Objetivo) ValidarReferencias(EntradaMacronutrientes entrada, CalculoMacro[] macros,
        List<CampoPlanificacion> faltantes, List<ErrorPlanificacion> errores, List<AdvertenciaPlanificacion> advertencias)
    {
        var requierePeso = macros.Any(m => m.Indicacion?.Modalidad == ModalidadMacronutriente.GramosPorKilogramo);
        var requiereObjetivo = macros.Any(m => m.Indicacion?.Modalidad is ModalidadMacronutriente.Porcentaje or ModalidadMacronutriente.Restante);
        var peso = ValidarReferencia(entrada.PesoKg, requierePeso, CampoPlanificacion.PesoKg, false,
            AdvertenciaPlanificacion.PesoOpcionalInvalido, faltantes, errores, advertencias);
        var objetivo = ValidarReferencia(entrada.ObjetivoCaloricoKcal, requiereObjetivo, CampoPlanificacion.ObjetivoCaloricoKcal, true,
            AdvertenciaPlanificacion.ObjetivoOpcionalInvalido, faltantes, errores, advertencias);
        return (peso, objetivo);
    }

    private static decimal? ValidarReferencia(decimal? valor, bool requerida, CampoPlanificacion campo, bool exigePrecisionDeSalida,
        AdvertenciaPlanificacion advertencia, List<CampoPlanificacion> faltantes, List<ErrorPlanificacion> errores,
        List<AdvertenciaPlanificacion> advertencias)
    {
        if (valor is null)
        {
            if (requerida)
            {
                faltantes.Add(campo);
            }
            return null;
        }

        var bajoPrecision = exigePrecisionDeSalida && valor > 0m && Redondear(valor) == 0m;
        if (valor > 0m && !bajoPrecision)
        {
            return valor;
        }

        if (requerida)
        {
            errores.Add(new(campo, bajoPrecision ? CodigoErrorPlanificacion.ObjetivoInferiorALaPrecision : CodigoErrorPlanificacion.ValorDebeSerPositivo));
        }
        else
        {
            advertencias.Add(advertencia);
        }
        return null;
    }

    private static CalculoMacro CalcularIndividual(CalculoMacro macro, decimal? peso, decimal? objetivo,
        List<CampoPlanificacion> faltantes, List<ErrorPlanificacion> errores)
    {
        if (macro.Indicacion is not { } indicacion)
        {
            faltantes.Add(macro.Campo);
            return macro;
        }
        if (!Enum.IsDefined(indicacion.Modalidad))
        {
            errores.Add(new(macro.Campo, CodigoErrorPlanificacion.ModalidadDesconocida));
            return macro;
        }
        if (indicacion.Modalidad == ModalidadMacronutriente.Restante)
        {
            if (indicacion.Valor.HasValue)
            {
                errores.Add(new(macro.Campo, CodigoErrorPlanificacion.ParametroIncompatible));
            }
            return macro;
        }
        if (indicacion.Valor is not decimal valor)
        {
            faltantes.Add(macro.Campo);
            return macro;
        }
        if (valor < 0m || (indicacion.Modalidad == ModalidadMacronutriente.Porcentaje && valor > 100m))
        {
            var codigo = indicacion.Modalidad == ModalidadMacronutriente.Porcentaje
                ? CodigoErrorPlanificacion.PorcentajeFueraDeRango : CodigoErrorPlanificacion.ValorNegativo;
            errores.Add(new(macro.Campo, codigo));
            return macro;
        }

        if (indicacion.Modalidad == ModalidadMacronutriente.Porcentaje)
        {
            if (objetivo is not decimal meta)
            {
                return macro;
            }
            // Multiplicar primero conserva porcentajes ínfimos. Si ese intermedio desborda, escalar antes es seguro (0–100 %).
            var energia = Indicador(() => meta * valor / 100m) ?? meta * (valor / 100m);
            return macro with { Gramos = energia / macro.Factor, Energia = energia };
        }

        if (indicacion.Modalidad == ModalidadMacronutriente.GramosPorKilogramo && peso is null)
        {
            return macro;
        }

        var gramos = indicacion.Modalidad == ModalidadMacronutriente.GramosPorKilogramo
            ? Indicador(() => peso!.Value * valor) : valor;
        var kcal = gramos.HasValue ? Indicador(() => gramos.Value * macro.Factor) : null;
        if (kcal is null)
        {
            errores.Add(new(macro.Campo, CodigoErrorPlanificacion.DesbordamientoDecimal));
        }
        return macro with { Gramos = gramos, Energia = kcal };
    }

    private static void ValidarSumaPorcentual(CalculoMacro[] macros, List<ErrorPlanificacion> errores)
    {
        if (macros.All(m => m.Indicacion is { Modalidad: ModalidadMacronutriente.Porcentaje, Valor: >= 0m and <= 100m })
            && macros.Sum(m => m.Indicacion!.Valor!.Value) != 100m)
        {
            errores.Add(new(CampoPlanificacion.Distribucion, CodigoErrorPlanificacion.PorcentajesNoSuman100));
        }
    }

    private static void CalcularRestante(CalculoMacro[] macros, decimal? objetivo, List<ErrorPlanificacion> errores)
    {
        var restantes = macros.Where(m => m.Indicacion?.Modalidad == ModalidadMacronutriente.Restante).ToArray();
        if (restantes.Length > 1)
        {
            errores.Add(new(CampoPlanificacion.Distribucion, CodigoErrorPlanificacion.MasDeUnMacronutrienteRestante));
            return;
        }
        if (restantes.Length == 0)
        {
            return;
        }

        var restante = restantes[0];
        var fijos = macros.Where(m => m.Campo != restante.Campo).ToArray();
        if (fijos.Any(m => m.Indicacion?.Modalidad == ModalidadMacronutriente.Porcentaje))
        {
            errores.Add(new(restante.Campo, CodigoErrorPlanificacion.ParametroIncompatible));
            return;
        }
        if (restante.Indicacion!.Valor.HasValue || objetivo is not decimal disponible || fijos.Any(m => m.Energia is null))
        {
            return;
        }

        foreach (var fijo in fijos)
        {
            if (fijo.Energia!.Value > disponible)
            {
                errores.Add(new(restante.Campo, CodigoErrorPlanificacion.EnergiaInsuficienteParaRestante));
                return;
            }
            disponible -= fijo.Energia.Value;
        }

        macros[Array.IndexOf(macros, restante)] = restante with { Gramos = disponible / restante.Factor, Energia = disponible };
    }

    private static ResultadoMacronutriente Publicar(CalculoMacro macro, decimal? peso, decimal? objetivo, decimal? total,
        List<AdvertenciaPlanificacion> advertencias)
    {
        var gramosPorKg = macro.Indicacion?.Modalidad == ModalidadMacronutriente.GramosPorKilogramo && macro.Gramos.HasValue
            ? Redondear(macro.Indicacion.Valor)
            : CocienteVisible(macro.Gramos, peso, (gramos, kg) => Indicador(() => gramos / kg), advertencias);
        return new ResultadoMacronutriente(macro.Indicacion?.Modalidad, macro.Indicacion?.Valor, Redondear(macro.Gramos), gramosPorKg,
            Redondear(macro.Energia), PorcentajeVisible(macro.Energia, total, advertencias),
            PorcentajeVisible(macro.Energia, objetivo, advertencias), macro.Gramos.HasValue
                && macro.Indicacion?.Modalidad != ModalidadMacronutriente.GramosAbsolutos);
    }

    private static decimal? PorcentajeVisible(decimal? numerador, decimal? denominador, List<AdvertenciaPlanificacion> advertencias) =>
        CocienteVisible(numerador, denominador, Porcentaje, advertencias);

    private static decimal? CocienteVisible(decimal? numerador, decimal? denominador, Func<decimal, decimal, decimal?> calcular,
        List<AdvertenciaPlanificacion> advertencias)
    {
        if (!numerador.HasValue || denominador is not > 0m)
        {
            return null;
        }
        var valor = calcular(numerador.Value, denominador.Value);
        if (!valor.HasValue)
        {
            advertencias.Add(AdvertenciaPlanificacion.IndicadorFueraDeRangoDecimal);
        }
        return Redondear(valor);
    }

    private sealed record CalculoMacro(CampoPlanificacion Campo, IndicacionMacronutriente? Indicacion, decimal Factor,
        decimal? Gramos = null, decimal? Energia = null);
}
