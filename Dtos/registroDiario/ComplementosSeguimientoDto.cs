using System.Text.Json.Serialization;

namespace NutriApi.DTOs.RegistroDiario;

public sealed record CrearConsumoAguaDto([property: JsonRequired] DateOnly Fecha,
    [property: JsonRequired] int Mililitros, [property: JsonRequired] Guid ClaveIdempotencia);

public sealed record CorregirConsumoAguaDto([property: JsonRequired] int Mililitros);

public sealed record DeclararConsumoCeroDto([property: JsonRequired] DateOnly Fecha, [property: JsonRequired] bool ConsumoCero);

public sealed record RegistroHidratacionDto(Guid Id, DateOnly Fecha, int Mililitros,
    DateTime FechaCreacionUtc, DateTime? FechaActualizacionUtc);

public sealed record HidratacionDiaDto(DateOnly Fecha, long? TotalMililitros, int? ObjetivoMililitros, int? ObjetivoVasos,
    decimal? PorcentajeAlcanzado, long? MililitrosRestantes, bool? ObjetivoAlcanzado, int CantidadRegistros,
    bool ConsumoCeroDeclarado, IReadOnlyList<RegistroHidratacionDto> Registros);

public sealed record GuardarTomaSuplementoDto([property: JsonRequired] DateOnly Fecha, [property: JsonRequired] int DietaId,
    [property: JsonRequired] int ItemSuplementacionId, [property: JsonRequired] string Estado,
    DateTimeOffset? FechaEjecucionUtc = null, bool? Prevista = null);

public sealed record IndicacionSuplementoDto(int ItemSuplementacionId, string Nombre, decimal? Cantidad,
    string? Unidad, string? Momento, string? Indicaciones, int Orden);

public sealed record TomaSuplementoDto(IndicacionSuplementoDto Indicacion, bool Prevista, string Estado,
    DateOnly? FechaEjecucion, DateTime? FechaEjecucionUtc);

public sealed record SuplementacionDiaDto(DateOnly Fecha, bool PlanConocido, int? DietaId, int? VersionDieta,
    IReadOnlyList<TomaSuplementoDto> Tomas);

public sealed record HidratacionEfectivaDto(long? TotalMililitros, decimal? PromedioMililitrosConsumidos, int DiasConInformacion,
    int DiasEvaluables, int DiasConObjetivoAlcanzado, decimal? PorcentajeCumplimiento);

public sealed record SuplementacionEfectivaDto(int TomasPrevistasConocidas, int TomasRealizadas, int TomasOmitidas,
    int TomasSinInformar, int TomasEvaluables, decimal? PorcentajeCumplimiento, decimal? PorcentajeCobertura);
