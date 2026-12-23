namespace NutriApi.Calculos.PlanificacionNutricional;

internal enum SexoEcuacionEnergetica
{
    Desconocido,
    Masculino,
    Femenino
}

internal enum TipoEstimacionEnergetica
{
    GastoBasal,
    GastoEnReposo,
    DirectaPorKilogramo
}

internal enum DatoEnergetico
{
    PesoKg,
    AlturaCm,
    EdadAnios,
    Sexo,
    PorcentajeGrasa,
    FactorActividad,
    KcalPorKgPeso,
    KcalPorKgMasaLibreGrasa
}

internal enum MotivoIndisponibilidadEnergetica
{
    DatosFaltantes,
    DatosInvalidos,
    FactorActividadNoInformado,
    ResultadoNoPositivo,
    DesbordamientoDecimal,
    ResultadoInferiorALaPrecision
}

internal enum AdvertenciaEnergetica
{
    EdadNoInformada,
    CoeficienteSegunCriterioProfesional,
    FactorActividadNoAplica,
    GastoBaseInferiorALaPrecision
}

internal sealed record EntradaEnergetica(
    decimal? PesoKg = null,
    decimal? AlturaCm = null,
    int? EdadAnios = null,
    SexoEcuacionEnergetica? Sexo = null,
    decimal? PorcentajeGrasa = null,
    decimal? FactorActividad = null,
    decimal? KcalPorKgPeso = null,
    decimal? KcalPorKgMasaLibreGrasa = null);

internal sealed record ResultadoMasaLibreGrasa(
    decimal? MasaLibreGrasaKg,
    IReadOnlyList<DatoEnergetico> DatosFaltantes,
    IReadOnlyList<DatoEnergetico> DatosInvalidos,
    MotivoIndisponibilidadEnergetica? MotivoIndisponibilidad)
{
    internal bool Disponible => MasaLibreGrasaKg.HasValue;
}

internal sealed record ResultadoEstimacionEnergetica(
    string Id,
    string Nombre,
    string VersionEcuacion,
    TipoEstimacionEnergetica Tipo,
    decimal? GastoBaseKcalPorDia,
    decimal? FactorActividadAplicado,
    decimal? EstimacionDiariaKcal,
    decimal? CoeficienteKcalPorKgAplicado,
    IReadOnlyList<DatoEnergetico> DatosFaltantes,
    IReadOnlyList<DatoEnergetico> DatosInvalidos,
    MotivoIndisponibilidadEnergetica? MotivoIndisponibilidad,
    MotivoIndisponibilidadEnergetica? MotivoSinEstimacionDiaria,
    IReadOnlyList<AdvertenciaEnergetica> Advertencias)
{
    internal bool Disponible => GastoBaseKcalPorDia.HasValue || EstimacionDiariaKcal.HasValue;
    internal decimal? EstimacionDiariaSinRedondearKcal { get; init; }
}

internal sealed record ComparacionEnergetica(ResultadoMasaLibreGrasa MasaLibreGrasa, IReadOnlyList<ResultadoEstimacionEnergetica> Metodos);
