using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace NutriApi.DTOs.RegistroDiario;

public sealed record GuardarBienestarDiarioDto(
    [property: JsonRequired] DateOnly Fecha,
    [Range(typeof(decimal), "0", "24")] decimal? HorasSueno,
    [Range(1, 5)] int? CalidadSueno,
    [Range(1, 5)] int? Energia,
    [Range(1, 5)] int? Estres,
    [Range(1, 5)] int? RecuperacionFisica,
    [Range(1, 5)] int? RendimientoDeportivo,
    [MaxLength(1000)] string? Observaciones
);

public sealed record BienestarDiarioDto(
    DateOnly Fecha,
    decimal? HorasSueno,
    int? CalidadSueno,
    int? Energia,
    int? Estres,
    int? RecuperacionFisica,
    int? RendimientoDeportivo,
    string? Observaciones
);

public sealed record PromediosBienestarDiarioDto(
    decimal? HorasSueno,
    decimal? CalidadSueno,
    decimal? Energia,
    decimal? Estres,
    decimal? RecuperacionFisica,
    decimal? RendimientoDeportivo
);

public sealed record ResumenBienestarDiarioDto(
    DateOnly Desde,
    DateOnly Hasta,
    IReadOnlyList<BienestarDiarioDto> Registros,
    int DiasRegistrados,
    PromediosBienestarDiarioDto Promedios
);
