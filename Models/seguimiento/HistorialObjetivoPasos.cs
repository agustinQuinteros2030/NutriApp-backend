using NutriApp.Models.Usuarios;

namespace NutriApp.Models.Seguimiento;

public sealed class HistorialObjetivoPasos
{
    public int PacienteId { get; set; }
    public DateOnly FechaDesde { get; set; }
    public int? ObjetivoPasos { get; set; }
    public bool SeguimientoHabilitado { get; set; }
    public DateTime FechaCreacionUtc { get; set; }
    public Paciente Paciente { get; set; } = null!;
}
