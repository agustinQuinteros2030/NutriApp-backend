namespace NutriApi.DTOs.Pacientes;

public sealed class DesactivarPacienteDto
{
    public bool CancelarTurnosFuturos { get; init; }
}

public sealed record ImpactoDesactivacionPacienteDto(
    int PacienteId, bool Activo, int TurnosFuturosProgramados, DateTime? ProximoTurno);
