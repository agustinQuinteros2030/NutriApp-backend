using System.Text.Json.Serialization;

namespace NutriApi.DTOs.RegistroDiario;

public sealed record GuardarPesoDiarioDto(
    [property: JsonRequired] DateOnly Fecha,
    [property: JsonRequired] decimal PesoKg
);

public sealed record GuardarPasosDiariosDto(
    [property: JsonRequired] DateOnly Fecha,
    [property: JsonRequired] int Pasos
);

public sealed record PesoDiarioDto(DateOnly Fecha, decimal PesoKg, string Origen);

public sealed record PasosDiariosDto(
    int PacienteId, DateOnly Fecha, int Pasos, DateTime FechaCreacion, DateTime? FechaActualizacion
);

public sealed record ConfiguracionSeguimientoDiarioDto(
    int? ObjetivoDiarioPasos,
    [property: JsonRequired] bool SeguimientoPasosHabilitado,
    [property: JsonRequired] bool RecordatoriosPesoHabilitados,
    string? FrecuenciaPesaje,
    IReadOnlyList<int>? DiasPesaje
);

public sealed record RecordatoriosSeguimientoDiarioDto(
    DateOnly Fecha,
    bool CorrespondeRegistrarPeso,
    bool PesoRegistrado,
    bool FaltaRegistrarPeso,
    bool FaltaRegistrarPasos,
    ConfiguracionSeguimientoDiarioDto Configuracion
);

public sealed record EvolucionPesoSemanalDto(
    DateOnly PrimeraFecha, decimal PrimerPesoKg,
    DateOnly UltimaFecha, decimal UltimoPesoKg, decimal VariacionKg
);

public sealed record ResumenSemanalSeguimientoDiarioDto(
    DateOnly Desde,
    DateOnly Hasta,
    IReadOnlyList<PesoDiarioDto> Pesos,
    IReadOnlyList<PasosDiariosDto> Pasos,
    decimal? PromedioPasos,
    long TotalPasos,
    int DiasConPasos,
    int? ObjetivoDiarioPasos,
    int? DiasQueAlcanzaronObjetivo,
    EvolucionPesoSemanalDto? EvolucionPeso,
    decimal? PesoInicialProfesionalKg
)
{
    public CumplimientoPasosDto? CumplimientoPasos { get; init; }
    public HidratacionEfectivaDto? Hidratacion { get; init; }
    public SuplementacionEfectivaDto? Suplementacion { get; init; }
    public ComplementosSemanaAnteriorDto? ComplementosSemanaAnterior { get; init; }
}

public sealed record ComplementosSemanaAnteriorDto(DateOnly Desde, DateOnly Hasta,
    HidratacionEfectivaDto Hidratacion, SuplementacionEfectivaDto Suplementacion);
