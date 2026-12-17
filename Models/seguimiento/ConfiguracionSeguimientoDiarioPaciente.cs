using NutriApp.Models.Usuarios;

namespace NutriApp.Models.Seguimiento;

public enum FrecuenciaPesaje
{
    Diaria = 1,
    Semanal = 2,
    DiasSeleccionados = 3
}

public class ConfiguracionSeguimientoDiarioPaciente
{
    public int PacienteId { get; set; }

    public int? ObjetivoDiarioPasos { get; set; }

    public bool SeguimientoPasosHabilitado { get; set; }

    public bool RecordatoriosPesoHabilitados { get; set; }

    public FrecuenciaPesaje? FrecuenciaPesaje { get; set; }

    // Cada bit representa un día ISO de lunes a domingo.
    public int DiasPesaje { get; set; }

    public Paciente Paciente { get; set; } = null!;
}
