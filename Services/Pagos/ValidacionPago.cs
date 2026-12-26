namespace NutriApi.Services.Pagos;

internal static class ValidacionPago
{
    internal static string? Fecha(DateOnly fechaPago, DateOnly hoy)
    {
        if (fechaPago == default)
            return "La fecha de pago es obligatoria.";

        return fechaPago > hoy ? "La fecha de pago no puede ser futura." : null;
    }

    internal static bool TienePrecisionValida(decimal monto) =>
        decimal.Round(monto, 2) == monto;
}
