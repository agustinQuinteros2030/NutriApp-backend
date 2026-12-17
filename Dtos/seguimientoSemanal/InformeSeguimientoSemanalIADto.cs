using System.Text.Json.Serialization;

namespace NutriApi.DTOs.SeguimientoSemanal;

public sealed record AnalizarSemanaSeguimientoIADto(DateOnly? Fecha);

public sealed record InformeSeguimientoSemanalIADto(
    PeriodoResumenSeguimientoDto PeriodoAnalizado,
    PeriodoResumenSeguimientoDto PeriodoComparacion,
    string VersionPrompt,
    string HuellaContexto,
    string ResumenGeneral,
    IReadOnlyList<string> IndicadoresResumen,
    IReadOnlyList<HallazgoSeguimientoIADto> Evolucion,
    IReadOnlyList<HallazgoSeguimientoIADto> AspectosPositivos,
    IReadOnlyList<HallazgoSeguimientoIADto> AspectosParaRevisar,
    IReadOnlyList<string> PreguntasSugeridas,
    IReadOnlyList<string> Limitaciones,
    IReadOnlyList<IndicadorInformeSeguimientoIADto> Indicadores
)
{
    public Guid InformeId { get; init; }
    public DateTime FechaGeneracion { get; init; }
    public bool Reutilizado { get; init; }
    public int VersionSemana { get; init; }
}

public sealed record InformeSeguimientoIAListadoDto(
    Guid InformeId, DateOnly InicioSemana, DateOnly HastaAnalizado, DateOnly DesdeComparacion, DateOnly HastaComparacion,
    DateTime FechaGeneracion, int VersionSemana, string VersionPrompt, string Modelo);

public sealed record HistorialSeguimientoIADto(
    int Pagina, int TamanoPagina, long Total, IReadOnlyList<InformeSeguimientoIAListadoDto> Informes);

public sealed record VentanaConsumoSeguimientoIADto(int Limite, int Consumido, int Restante, DateTime RenovacionUtc);

public sealed record ConsumoSeguimientoIADto(
    bool GeneracionHabilitada, bool DisponiblePorCuota,
    VentanaConsumoSeguimientoIADto Diario, VentanaConsumoSeguimientoIADto Mensual);

public sealed record HallazgoSeguimientoIADto(string Texto, IReadOnlyList<string> Indicadores);

public sealed record IndicadorInformeSeguimientoIADto(
    string Codigo,
    DatosIndicadorSeguimientoIADto Actual,
    DatosIndicadorSeguimientoIADto Anterior,
    IReadOnlyDictionary<string, decimal?>? Variaciones = null
);

public sealed record DatosIndicadorSeguimientoIADto(
    bool Disponible,
    IReadOnlyDictionary<string, decimal?> Valores,
    string? Categoria = null
)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<CumplimientoDiarioPasosIADto>? CumplimientoDiarioPasos { get; init; }
}

public sealed record CumplimientoDiarioPasosIADto(
    int DiaDelPeriodo, int? PasosRegistrados, int? ObjetivoPasos, bool? SeguimientoHabilitado, bool? CumplioObjetivo);
