using NutriApi.Configuracion;

namespace NutriApi.Utilidades;

internal static class CalendarioSeguimiento
{
    private static readonly TimeZoneInfo ZonaSeguimiento =
        TimeZoneInfo.FindSystemTimeZoneById(ConfiguracionSeguimientoSemanal.ZonaHorariaId);

    internal static DateOnly FechaLocal(DateTime utc) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(utc, ZonaSeguimiento));

    internal static DateTime InicioDiaUtc(DateOnly fecha) =>
        TimeZoneInfo.ConvertTimeToUtc(fecha.ToDateTime(TimeOnly.MinValue), ZonaSeguimiento);

    internal static int DiaIso(DateOnly fecha) => ((int)fecha.DayOfWeek + 6) % 7 + 1;

    internal static (DateOnly Lunes, DateOnly Domingo) LimitesSemanaSeguimiento(DateOnly fecha)
    {
        var lunes = fecha.AddDays(1 - DiaIso(fecha));
        return (lunes, lunes.AddDays(6));
    }
}
