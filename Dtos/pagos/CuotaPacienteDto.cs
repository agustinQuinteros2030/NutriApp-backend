using NutriApp.Enums.Pagos;

namespace NutriApi.DTOs.Pagos;

public class CuotaPacienteDto
{
    public int Id { get; set; }

    public int PacienteId { get; set; }

    public string Concepto { get; set; } = string.Empty;

    public DateOnly Periodo { get; set; }

    public decimal Monto { get; set; }

    public decimal MontoAbonado { get; set; }

    public decimal SaldoPendiente { get; set; }

    public DateOnly FechaVencimiento { get; set; }

    public EstadoCuotaPaciente Estado { get; set; }

    public bool Vencida { get; set; }

    public int DiasVencida { get; set; }

    public int CantidadPagos { get; set; }

    public string? Observaciones { get; set; }

    public DateTime FechaCreacion { get; set; }

    public DateTime? FechaActualizacion { get; set; }
}
