using static NutriApi.Calculos.PlanificacionNutricional.PrecisionPlanificacion;

namespace NutriApi.Calculos.PlanificacionNutricional;

internal static class CalculadoraObjetivoCalorico
{
    internal static ResultadoObjetivoCalorico Calcular(EntradaObjetivoCalorico entrada, ComparacionEnergetica? comparacion = null,
        bool usarPrecisionEnergeticaDisponible = false)
    {
        ArgumentNullException.ThrowIfNull(entrada);

        var faltantes = new List<CampoPlanificacion>();
        var errores = new List<ErrorPlanificacion>();
        var advertencias = new List<AdvertenciaPlanificacion>();
        var modalidadValida = Enum.IsDefined(entrada.Modalidad);
        var manual = entrada.Modalidad == ModalidadObjetivoCalorico.Manual;
        var (gasto, version) = ResolverGasto(entrada, comparacion, manual, usarPrecisionEnergeticaDisponible, faltantes, errores, advertencias);
        if (modalidadValida)
        {
            ValidarParametro(entrada.AjusteKcal, CampoPlanificacion.AjusteKcal,
                entrada.Modalidad is ModalidadObjetivoCalorico.DeficitAbsoluto or ModalidadObjetivoCalorico.SuperavitAbsoluto,
                permiteCero: true, faltantes, errores);
            ValidarParametro(entrada.AjustePorcentual, CampoPlanificacion.AjustePorcentual,
                entrada.Modalidad is ModalidadObjetivoCalorico.DeficitPorcentual or ModalidadObjetivoCalorico.SuperavitPorcentual,
                permiteCero: true, faltantes, errores);
            ValidarParametro(entrada.ObjetivoManualKcal, CampoPlanificacion.ObjetivoManualKcal,
                manual, permiteCero: false, faltantes, errores);
            if (entrada.Modalidad == ModalidadObjetivoCalorico.DeficitPorcentual && entrada.AjustePorcentual >= 100m)
            {
                errores.Add(new(CampoPlanificacion.AjustePorcentual, CodigoErrorPlanificacion.DeficitDebeSerMenorA100));
            }
        }
        else
        {
            errores.Add(new(CampoPlanificacion.ModalidadObjetivo, CodigoErrorPlanificacion.ModalidadDesconocida));
        }

        decimal? objetivo = null;
        if (faltantes.Count == 0 && errores.Count == 0)
        {
            objetivo = CalcularValor(entrada, gasto, errores);
        }

        var ajuste = objetivo - gasto;
        decimal? porcentaje = null;
        if (ajuste.HasValue && gasto is > 0m)
        {
            porcentaje = Porcentaje(ajuste.Value, gasto.Value);
            if (porcentaje is null)
            {
                advertencias.Add(AdvertenciaPlanificacion.IndicadorFueraDeRangoDecimal);
            }
        }

        return new ResultadoObjetivoCalorico(entrada.Modalidad, entrada.MetodoEnergeticoId, version, Redondear(gasto),
            Redondear(ajuste), Redondear(porcentaje), Redondear(objetivo), faltantes.AsReadOnly(), errores.AsReadOnly(), advertencias.AsReadOnly())
        {
            ObjetivoSinRedondearKcal = objetivo
        };
    }

    private static (decimal? Gasto, string? Version) ResolverGasto(EntradaObjetivoCalorico entrada, ComparacionEnergetica? comparacion,
        bool manual, bool usarPrecisionEnergeticaDisponible, List<CampoPlanificacion> faltantes, List<ErrorPlanificacion> errores,
        List<AdvertenciaPlanificacion> advertencias)
    {
        if (entrada.MetodoEnergeticoId is { } id)
        {
            if (entrada.GastoDiarioKcal.HasValue)
            {
                errores.Add(new(CampoPlanificacion.GastoDiarioKcal, CodigoErrorPlanificacion.ParametroIncompatible));
                return (null, null);
            }

            var metodo = comparacion?.Metodos.SingleOrDefault(m => string.Equals(m.Id, id, StringComparison.Ordinal));
            if (string.IsNullOrWhiteSpace(id) || (comparacion is not null && metodo is null))
            {
                errores.Add(new(CampoPlanificacion.MetodoEnergeticoId, CodigoErrorPlanificacion.MetodoEnergeticoDesconocido));
            }
            else if (metodo?.EstimacionDiariaKcal is > 0m)
            {
                var gasto = usarPrecisionEnergeticaDisponible
                    ? metodo.EstimacionDiariaSinRedondearKcal ?? metodo.EstimacionDiariaKcal
                    : metodo.EstimacionDiariaKcal;
                return (gasto, metodo.VersionEcuacion);
            }
            else if (manual)
            {
                advertencias.Add(AdvertenciaPlanificacion.ReferenciaEnergeticaNoDisponible);
            }
            else
            {
                errores.Add(new(CampoPlanificacion.GastoDiarioKcal, CodigoErrorPlanificacion.GastoDiarioNoDisponible));
            }
            return (null, metodo?.VersionEcuacion);
        }

        if (entrada.GastoDiarioKcal is > 0m)
        {
            return (entrada.GastoDiarioKcal, null);
        }
        if (entrada.GastoDiarioKcal.HasValue)
        {
            errores.Add(new(CampoPlanificacion.GastoDiarioKcal, CodigoErrorPlanificacion.ValorDebeSerPositivo));
        }
        else if (!manual)
        {
            faltantes.Add(CampoPlanificacion.GastoDiarioKcal);
        }
        return (null, null);
    }

    private static void ValidarParametro(decimal? valor, CampoPlanificacion campo, bool requerido, bool permiteCero,
        List<CampoPlanificacion> faltantes, List<ErrorPlanificacion> errores)
    {
        if (!requerido && valor.HasValue)
        {
            errores.Add(new(campo, CodigoErrorPlanificacion.ParametroIncompatible));
        }
        else if (requerido && valor is null)
        {
            faltantes.Add(campo);
        }
        else if (requerido && (valor < 0m || (!permiteCero && valor == 0m)))
        {
            errores.Add(new(campo, permiteCero ? CodigoErrorPlanificacion.ValorNegativo : CodigoErrorPlanificacion.ValorDebeSerPositivo));
        }
    }

    private static decimal? CalcularValor(EntradaObjetivoCalorico entrada, decimal? gasto, List<ErrorPlanificacion> errores)
    {
        var objetivo = Indicador(() => entrada.Modalidad switch
        {
            ModalidadObjetivoCalorico.Mantenimiento => gasto!.Value,
            ModalidadObjetivoCalorico.DeficitAbsoluto => gasto!.Value - entrada.AjusteKcal!.Value,
            ModalidadObjetivoCalorico.DeficitPorcentual => gasto!.Value * (1m - entrada.AjustePorcentual!.Value / 100m),
            ModalidadObjetivoCalorico.SuperavitAbsoluto => gasto!.Value + entrada.AjusteKcal!.Value,
            ModalidadObjetivoCalorico.SuperavitPorcentual => gasto!.Value * (1m + entrada.AjustePorcentual!.Value / 100m),
            ModalidadObjetivoCalorico.Manual => entrada.ObjetivoManualKcal!.Value,
            _ => throw new ArgumentOutOfRangeException(nameof(entrada))
        });

        if (objetivo is null)
        {
            errores.Add(new(CampoPlanificacion.ObjetivoCaloricoKcal, CodigoErrorPlanificacion.DesbordamientoDecimal));
        }
        else if (objetivo <= 0m)
        {
            errores.Add(new(CampoPlanificacion.ObjetivoCaloricoKcal, CodigoErrorPlanificacion.ValorDebeSerPositivo));
        }
        else if (Redondear(objetivo) == 0m)
        {
            errores.Add(new(CampoPlanificacion.ObjetivoCaloricoKcal, CodigoErrorPlanificacion.ObjetivoInferiorALaPrecision));
        }
        return errores.Count == 0 ? objetivo : null;
    }
}
