namespace NutriApi.DTOs.RegistroDiario;

public sealed record VigenciaObjetivoPasosDto(
    DateOnly FechaDesde, DateOnly? FechaHasta, int? ObjetivoPasos, bool SeguimientoHabilitado, DateTime FechaCreacionUtc);

public sealed record CumplimientoDiarioPasosDto(
    DateOnly Fecha, int? PasosRegistrados, int? ObjetivoPasos, bool? SeguimientoHabilitado, bool? CumplioObjetivo);

public sealed record CumplimientoPasosDto(
    IReadOnlyList<CumplimientoDiarioPasosDto> Dias,
    int DiasRegistrados,
    int DiasConObjetivoConocidoYHabilitado,
    int DiasEvaluables,
    int DiasCumplidos,
    decimal? PorcentajeCumplimiento,
    int DiasSinRegistro,
    int DiasSinObjetivoHistoricoConocido,
    int DiasSinVigenciaHistorica);
