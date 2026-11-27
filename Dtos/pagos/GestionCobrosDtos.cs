namespace NutriApi.DTOs.Pagos;

public class DashboardCobrosDto
{
    public DateOnly Periodo { get; set; }
    public DateOnly FechaCorte { get; set; }
    public decimal TotalCobradoPeriodo { get; set; }
    public int CantidadPagosPeriodo { get; set; }
    public int PagosSinMontoPeriodo { get; set; }
    public decimal TotalCuotasEmitidasPeriodo { get; set; }
    public decimal TotalPendiente { get; set; }
    public decimal TotalVencido { get; set; }
    public int CantidadPacientesDeudores { get; set; }
    public int CantidadCuotasVencidas { get; set; }
    public int CantidadCuotasPorVencer { get; set; }
    public decimal TotalPorVencer { get; set; }
    public List<IngresoMensualDto> IngresosMensuales { get; set; } = new();
}

public class IngresoMensualDto
{
    public DateOnly Periodo { get; set; }
    public decimal TotalCobrado { get; set; }
    public int CantidadPagos { get; set; }
    public int PagosSinMonto { get; set; }
}

public class DeudorPacienteDto
{
    public int PacienteId { get; set; }
    public string Nombre { get; set; } = string.Empty;
    public string Apellido { get; set; } = string.Empty;
    public string? Telefono { get; set; }
    public bool Activo { get; set; }
    public decimal TotalVencido { get; set; }
    public decimal TotalPendiente { get; set; }
    public int CantidadCuotasVencidas { get; set; }
    public DateOnly VencimientoMasAntiguo { get; set; }
    public int DiasVencido { get; set; }
    public List<CuotaPendienteCobroDto> CuotasVencidas { get; set; } = new();
}

public class CuotaPendienteCobroDto
{
    public int CuotaId { get; set; }
    public int PacienteId { get; set; }
    public string Nombre { get; set; } = string.Empty;
    public string Apellido { get; set; } = string.Empty;
    public bool PacienteActivo { get; set; }
    public string Concepto { get; set; } = string.Empty;
    public DateOnly Periodo { get; set; }
    public DateOnly FechaVencimiento { get; set; }
    public decimal Monto { get; set; }
    public decimal MontoAbonado { get; set; }
    public decimal SaldoPendiente { get; set; }
}
