using NutriApp.Models.Usuarios;

namespace NutriApp.Models.Seguimiento;

public class RegistroPasosPaciente
{
    public int PacienteId { get; set; }

    public DateOnly Fecha { get; set; }

    public int Pasos { get; set; }

    public DateTime FechaCreacion { get; set; }

    public DateTime? FechaActualizacion { get; set; }

    public Paciente Paciente { get; set; } = null!;
}
