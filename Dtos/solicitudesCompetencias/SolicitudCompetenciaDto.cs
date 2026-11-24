using NutriApp.Enums.Competencias;

namespace NutriApi.DTOs.SolicitudesCompetencias;

public class SolicitudCompetenciaDto
{
    public int Id { get; set; }

    public int PacienteId { get; set; }

    public string PacienteNombre { get; set; } = string.Empty;

    public string Nombre { get; set; } = string.Empty;

    public string Disciplina { get; set; } = string.Empty;

    public DateOnly FechaInicio { get; set; }

    public DateOnly? FechaFin { get; set; }

    public string? Lugar { get; set; }

    public string? ComentarioPaciente { get; set; }

    public EstadoSolicitudCompetencia Estado { get; set; }

    public string? MotivoRechazo { get; set; }

    public int? CompetenciaId { get; set; }

    public DateTime FechaSolicitud { get; set; }

    public DateTime? FechaResolucion { get; set; }
}
