using NutriApp.Models.Usuarios;

namespace NutriApp.Models.Pagos;

public class CuotaPaciente
{
    public int Id { get; set; }

    public int PacienteId { get; set; }

    public Paciente Paciente { get; set; } = null!;

    public string Concepto { get; set; } = "Cuota mensual";

    public DateOnly Periodo { get; set; }

    public decimal Monto { get; set; }

    public DateOnly FechaVencimiento { get; set; }

    public string? Observaciones { get; set; }

    public bool Anulada { get; set; }

    public DateTime FechaCreacion { get; set; } = DateTime.UtcNow;

    public DateTime? FechaActualizacion { get; set; }

    public ICollection<PagoPaciente> Pagos { get; set; } = new List<PagoPaciente>();
}
