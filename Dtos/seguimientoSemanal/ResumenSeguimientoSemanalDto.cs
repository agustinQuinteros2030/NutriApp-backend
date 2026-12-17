using NutriApi.DTOs.RegistroDiario;

namespace NutriApi.DTOs.SeguimientoSemanal;

public sealed record ResumenSeguimientoSemanalDto(
    DateOnly FechaLocalConsulta,
    PeriodoResumenSeguimientoDto PeriodoAnalizado,
    PeriodoResumenSeguimientoDto PeriodoComparacion,
    ComparacionPesoSeguimientoDto Peso,
    ComparacionPasosSeguimientoDto Pasos,
    ComparacionAlimentacionSeguimientoDto Alimentacion,
    ComparacionHidratacionSeguimientoDto Hidratacion,
    ComparacionSuplementacionSeguimientoDto Suplementacion,
    ComparacionBienestarSeguimientoDto Bienestar,
    ComparacionAntropometriaSeguimientoDto Antropometria,
    DisponibilidadResumenSeguimientoDto Disponibilidad
);

public sealed record PeriodoResumenSeguimientoDto(
    DateOnly Desde, DateOnly Hasta, DateOnly FinSemana, int DiasIncluidos, bool EsParcial, bool SemanaEnCurso);

public sealed record ComparacionPesoSeguimientoDto(
    PesoPeriodoSeguimientoDto Actual, PesoPeriodoSeguimientoDto Anterior,
    decimal? VariacionAbsolutaKg, decimal? VariacionPorcentual);

public sealed record PesoPeriodoSeguimientoDto(
    PesoDiarioDto? PrimerPeso, PesoDiarioDto? UltimoPeso, decimal? PromedioKg, int DiasRegistrados);

public sealed record ComparacionPasosSeguimientoDto(
    PasosPeriodoSeguimientoDto Actual, PasosPeriodoSeguimientoDto Anterior, int? ObjetivoDiarioConfiguradoActual,
    long? VariacionTotalPasos, decimal? VariacionPromedioDiario);

public sealed record PasosPeriodoSeguimientoDto(
    long? TotalPasos, decimal? PromedioDiario, int DiasRegistrados, int? DiasConObjetivoCumplido,
    int DiasRegistradosConObjetivoVerificable, decimal? PorcentajeCumplimiento)
{
    public CumplimientoPasosDto? Cumplimiento { get; init; }
}

public sealed record ComparacionAlimentacionSeguimientoDto(
    AlimentacionPeriodoSeguimientoDto Actual, AlimentacionPeriodoSeguimientoDto Anterior,
    PlanNutricionalActualSeguimientoDto? PlanActivoActual);

public sealed record AlimentacionPeriodoSeguimientoDto(
    int DiasConAdherenciaDeclarada, int DiasConCumplimientoDeclarado, decimal? PorcentajeDiasDeclaradosCumplidos,
    AdherenciaSemanalInformadaDto? AdherenciaSemanalInformada, int? ComidasRegistradas, int? ComidasCumplidas);

public sealed record AdherenciaSemanalInformadaDto(DateOnly FechaRespuesta, int PuntajeSobreDiez);

public sealed record PlanNutricionalActualSeguimientoDto(
    DateOnly FechaInicio, DateOnly? FechaFin, int ComidasPlanificadas,
    decimal? ObjetivoCalorias, decimal? ObjetivoProteinas, decimal? ObjetivoCarbohidratos, decimal? ObjetivoGrasas);

public sealed record ComparacionHidratacionSeguimientoDto(
    HidratacionPeriodoSeguimientoDto Actual, HidratacionPeriodoSeguimientoDto Anterior,
    ObjetivoHidratacionActualSeguimientoDto? ObjetivoPlanActivoActual);

public sealed record HidratacionPeriodoSeguimientoDto(
    HidratacionSemanalInformadaDto? CumplimientoSemanalInformado, int DiasConConsumoMedido, decimal? PromedioMililitrosConsumidos)
{
    public HidratacionEfectivaDto? ConsumoEfectivo { get; init; }
}

public sealed record HidratacionSemanalInformadaDto(DateOnly FechaRespuesta, string Categoria);

public sealed record ObjetivoHidratacionActualSeguimientoDto(int? MililitrosDiarios, int? VasosDiarios);

public sealed record ComparacionSuplementacionSeguimientoDto(
    SuplementacionPeriodoSeguimientoDto Actual, SuplementacionPeriodoSeguimientoDto Anterior,
    int? ItemsIndicadosPlanActivoActual);

public sealed record SuplementacionPeriodoSeguimientoDto(int? TomasRegistradas, decimal? PorcentajeCumplimiento)
{
    public SuplementacionEfectivaDto? Ejecucion { get; init; }
}

public sealed record ComparacionBienestarSeguimientoDto(
    ComparacionIndicadorBienestarDto HorasSueno, ComparacionIndicadorBienestarDto CalidadSueno,
    ComparacionIndicadorBienestarDto Energia, ComparacionIndicadorBienestarDto Estres,
    ComparacionIndicadorBienestarDto RecuperacionFisica, ComparacionIndicadorBienestarDto RendimientoDeportivo);

public sealed record ComparacionIndicadorBienestarDto(
    IndicadorBienestarPeriodoDto Actual, IndicadorBienestarPeriodoDto Anterior, decimal? VariacionPromedio);

public sealed record IndicadorBienestarPeriodoDto(decimal? Promedio, int DiasRegistrados);

public sealed record ComparacionAntropometriaSeguimientoDto(
    AntropometriaPeriodoSeguimientoDto Actual, AntropometriaPeriodoSeguimientoDto Anterior);

public sealed record AntropometriaPeriodoSeguimientoDto(
    IReadOnlyList<MedicionAntropometricaSeguimientoDto> Mediciones,
    int DiasConCintura, int DiasConCadera, int DiasConGemelo, int DiasConCuello);

public sealed record MedicionAntropometricaSeguimientoDto(
    DateOnly Fecha, decimal? CinturaCm, decimal? CaderaCm, decimal? GemeloCm, decimal? CuelloCm);

public sealed record DisponibilidadResumenSeguimientoDto(
    bool HistorialObjetivosPasos, bool ConsumoPorComida, bool HidratacionCuantitativa, bool RegistroTomasSuplementos);
