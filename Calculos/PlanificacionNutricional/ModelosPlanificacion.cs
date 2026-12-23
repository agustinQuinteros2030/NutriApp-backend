namespace NutriApi.Calculos.PlanificacionNutricional;

internal enum ModalidadObjetivoCalorico
{
    Mantenimiento,
    DeficitAbsoluto,
    DeficitPorcentual,
    SuperavitAbsoluto,
    SuperavitPorcentual,
    Manual
}

internal enum ModalidadMacronutriente
{
    GramosAbsolutos,
    GramosPorKilogramo,
    Porcentaje,
    Restante
}

internal enum CampoPlanificacion
{
    ModalidadObjetivo,
    GastoDiarioKcal,
    MetodoEnergeticoId,
    AjusteKcal,
    AjustePorcentual,
    ObjetivoManualKcal,
    ObjetivoCaloricoKcal,
    PesoKg,
    Proteinas,
    Carbohidratos,
    Grasas,
    Distribucion
}

internal enum CodigoErrorPlanificacion
{
    ModalidadDesconocida,
    ParametroIncompatible,
    MetodoEnergeticoDesconocido,
    GastoDiarioNoDisponible,
    ValorDebeSerPositivo,
    ValorNegativo,
    DeficitDebeSerMenorA100,
    PorcentajeFueraDeRango,
    PorcentajesNoSuman100,
    MasDeUnMacronutrienteRestante,
    EnergiaInsuficienteParaRestante,
    DesbordamientoDecimal,
    ObjetivoInferiorALaPrecision
}

internal enum AdvertenciaPlanificacion
{
    ReferenciaEnergeticaNoDisponible,
    PesoOpcionalInvalido,
    ObjetivoOpcionalInvalido,
    IndicadorFueraDeRangoDecimal,
    DiferenciaRespectoAlObjetivo
}

internal sealed record ErrorPlanificacion(CampoPlanificacion Campo, CodigoErrorPlanificacion Codigo);

internal sealed record EntradaObjetivoCalorico(
    ModalidadObjetivoCalorico Modalidad,
    decimal? GastoDiarioKcal = null,
    string? MetodoEnergeticoId = null,
    decimal? AjusteKcal = null,
    decimal? AjustePorcentual = null,
    decimal? ObjetivoManualKcal = null);

internal sealed record ResultadoObjetivoCalorico(
    ModalidadObjetivoCalorico Modalidad,
    string? MetodoEnergeticoId,
    string? VersionMetodoEnergetico,
    decimal? GastoDiarioReferenciaKcal,
    decimal? AjusteAbsolutoEfectivoKcal,
    decimal? AjustePorcentualEfectivo,
    decimal? ObjetivoCaloricoKcal,
    IReadOnlyList<CampoPlanificacion> DatosFaltantes,
    IReadOnlyList<ErrorPlanificacion> Errores,
    IReadOnlyList<AdvertenciaPlanificacion> Advertencias)
{
    internal bool Disponible => ObjetivoCaloricoKcal.HasValue;
    internal decimal? ObjetivoSinRedondearKcal { get; init; }
}

internal sealed record IndicacionMacronutriente(ModalidadMacronutriente Modalidad, decimal? Valor = null);

internal sealed record EntradaMacronutrientes(
    decimal? PesoKg = null,
    decimal? ObjetivoCaloricoKcal = null,
    IndicacionMacronutriente? Proteinas = null,
    IndicacionMacronutriente? Carbohidratos = null,
    IndicacionMacronutriente? Grasas = null);

internal enum EstadoCalculoMacronutrientes
{
    Incompleto,
    Parcial,
    Completo,
    Invalido
}

internal sealed record ResultadoMacronutriente(
    ModalidadMacronutriente? Modalidad,
    decimal? ValorOriginal,
    decimal? GramosDiarios,
    decimal? GramosPorKg,
    decimal? EnergiaKcal,
    decimal? PorcentajeSobreEnergiaMacros,
    decimal? PorcentajeSobreObjetivoCalorico,
    bool EsCalculoAutomatico);

internal sealed record ResultadoMacronutrientes(
    ResultadoMacronutriente Proteinas,
    ResultadoMacronutriente Carbohidratos,
    ResultadoMacronutriente Grasas,
    decimal? ObjetivoCaloricoKcal,
    decimal? TotalEnergeticoKcal,
    decimal? SubtotalEnergeticoKcal,
    decimal? DiferenciaKcal,
    decimal? DiferenciaPorcentual,
    decimal? EnergiaPendienteKcal,
    decimal? EnergiaExcedenteKcal,
    EstadoCalculoMacronutrientes Estado,
    IReadOnlyList<CampoPlanificacion> DatosFaltantes,
    IReadOnlyList<ErrorPlanificacion> Errores,
    IReadOnlyList<AdvertenciaPlanificacion> Advertencias)
{
    internal bool EsCompleto => Estado == EstadoCalculoMacronutrientes.Completo;
    internal decimal? ObjetivoSinRedondearKcal { get; init; }
    internal (decimal? Proteinas, decimal? Carbohidratos, decimal? Grasas) GramosSinRedondear { get; init; }
}
