namespace NutriApi.Calculos.PlanificacionNutricional;

internal enum ModalidadDistribucionMacros { PorcentajeGeneral, PorcentajesIndependientes, GramosManuales, ComidaRestante, Equitativa }

internal enum EstadoDistribucionMacros { Incompleta, CompletaEquilibrada, CompletaConDiferencias, CompletaSinReferencias, Invalida }

internal enum CampoDistribucionMacros { Calorias, Proteinas, Carbohidratos, Grasas, Comidas, Clave, Modalidad, PorcentajeGeneral, ComidaRestante }

internal enum CodigoErrorDistribucionMacros
{
    LimiteDeComidas,
    ClaveDuplicada,
    ModalidadDesconocida,
    ParametroIncompatible,
    PorcentajeFueraDeRango,
    PorcentajesExcedidos,
    PorcentajesNoSuman100,
    ValorNegativo,
    MultiplesComidasRestantes,
    ObjetivoInsuficienteParaRestante,
    DesbordamientoDecimal,
    ResiduoNoRepresentable
}

internal enum AdvertenciaDistribucionMacros
{
    DiferenciaRespectoAlObjetivo,
    AjusteDeRedondeo,
    DiferenciaDePresentacion,
    IndicadorFueraDeRangoDecimal
}

internal sealed record ErrorDistribucionMacros(CampoDistribucionMacros Campo, CodigoErrorDistribucionMacros Codigo);

internal sealed record ValoresMacros(decimal? Proteinas = null, decimal? Carbohidratos = null, decimal? Grasas = null);

internal sealed record ObjetivosDiariosDistribucionMacros(
    decimal? CaloriasKcal = null, decimal? ProteinasG = null, decimal? CarbohidratosG = null, decimal? GrasasG = null)
{
    internal static ObjetivosDiariosDistribucionMacros Desde(ResultadoMacronutrientes resultado)
    {
        ArgumentNullException.ThrowIfNull(resultado);
        return new(resultado.ObjetivoSinRedondearKcal ?? resultado.ObjetivoCaloricoKcal,
            resultado.GramosSinRedondear.Proteinas ?? resultado.Proteinas.GramosDiarios,
            resultado.GramosSinRedondear.Carbohidratos ?? resultado.Carbohidratos.GramosDiarios,
            resultado.GramosSinRedondear.Grasas ?? resultado.Grasas.GramosDiarios);
    }
}

internal sealed record ConfiguracionDistribucionComida(string? Clave, decimal? PorcentajeGeneral = null,
    ValoresMacros? Porcentajes = null, ValoresMacros? Gramos = null, bool EsRestante = false);

internal sealed record EntradaDistribucionMacros(ModalidadDistribucionMacros Modalidad,
    IReadOnlyList<ConfiguracionDistribucionComida?>? Comidas, ObjetivosDiariosDistribucionMacros? ObjetivosDiarios = null,
    bool DeclaradaCompleta = false);

internal sealed record AvanceDistribucionPorcentual(decimal? PorcentajeInformado, decimal? PorcentajePendiente, decimal? PorcentajeExcedido);

internal sealed record BalanceDistribucionMacros(
    decimal? Objetivo, decimal? TotalDistribuido, decimal? SubtotalParcial, decimal? Diferencia, decimal? Pendiente,
    decimal? Excedente, decimal? PorcentajeDistribuido, decimal? DiferenciaPorcentual, decimal? DiferenciaDePresentacion)
{
    internal bool TieneDiferenciaReal { get; init; }
}

internal sealed record ResultadoDistribucionComida(
    string? Clave, int Orden, ModalidadDistribucionMacros Modalidad, decimal? PorcentajeGeneral, ValoresMacros Porcentajes,
    decimal? ObjetivoCaloricoKcal, decimal? CaloriasDerivadasKcal, decimal? SubtotalCaloriasDerivadasKcal,
    ValoresMacros Gramos, decimal? DiferenciaCaloricaKcal, bool EsCalculoAutomatico, EstadoDistribucionMacros Estado,
    IReadOnlyList<CampoDistribucionMacros> DatosFaltantes, IReadOnlyList<ErrorDistribucionMacros> Errores,
    IReadOnlyList<AdvertenciaDistribucionMacros> Advertencias);

internal sealed record ResultadoDistribucionMacros(
    ObjetivosDiariosDistribucionMacros ObjetivosDiariosOriginales, decimal? EnergiaDiariaDeMacrosKcal,
    decimal? DiferenciaEnergiaDiariaKcal, BalanceDistribucionMacros CaloriasAsignadas, BalanceDistribucionMacros CaloriasDerivadas,
    BalanceDistribucionMacros Proteinas, BalanceDistribucionMacros Carbohidratos, BalanceDistribucionMacros Grasas,
    AvanceDistribucionPorcentual? PorcentajeGeneral, AvanceDistribucionPorcentual? PorcentajeProteinas,
    AvanceDistribucionPorcentual? PorcentajeCarbohidratos, AvanceDistribucionPorcentual? PorcentajeGrasas,
    EstadoDistribucionMacros Estado, IReadOnlyList<ResultadoDistribucionComida> Comidas,
    IReadOnlyList<CampoDistribucionMacros> DatosFaltantes, IReadOnlyList<ErrorDistribucionMacros> Errores,
    IReadOnlyList<AdvertenciaDistribucionMacros> Advertencias);
