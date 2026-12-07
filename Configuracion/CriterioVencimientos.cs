namespace NutriApi.Configuracion;

public static class CriterioVencimientos
{
    public const int DiasProximosVencimientos = 7;

    public const int DiasAvisoPaciente = 7;

    public const int DiasRecordatorioCorreo = 3;

    public static DateTime ObtenerFechaLocal()
    {
        return ConvertirFechaLocal(DateTime.UtcNow);
    }

    public static DateTime ConvertirFechaLocal(DateTime fechaUtc)
    {
        var zonaHoraria = TimeZoneInfo.FindSystemTimeZoneById(
            ConfiguracionSeguimientoSemanal.ZonaHorariaId
        );

        return TimeZoneInfo.ConvertTimeFromUtc(
            fechaUtc,
            zonaHoraria
        );
    }

    public static DateOnly ObtenerHoy()
    {
        return DateOnly.FromDateTime(ObtenerFechaLocal());
    }

    public static int DiferenciaDias(
        DateOnly vencimiento,
        DateOnly hoy
    )
    {
        return vencimiento.DayNumber - hoy.DayNumber;
    }

    public static bool EstaVencido(
        DateOnly vencimiento,
        DateOnly hoy
    )
    {
        return DiferenciaDias(vencimiento, hoy) < 0;
    }

    public static bool VenceHoy(
        DateOnly vencimiento,
        DateOnly hoy
    )
    {
        return DiferenciaDias(vencimiento, hoy) == 0;
    }

    public static int DiasParaVencer(
        DateOnly vencimiento,
        DateOnly hoy
    )
    {
        return Math.Max(0, DiferenciaDias(vencimiento, hoy));
    }

    public static int DiasVencido(
        DateOnly vencimiento,
        DateOnly hoy
    )
    {
        return Math.Max(0, -DiferenciaDias(vencimiento, hoy));
    }
}