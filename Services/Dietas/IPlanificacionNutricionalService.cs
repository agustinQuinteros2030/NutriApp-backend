using NutriApi.DTOs.Dietas;

namespace NutriApi.Services.Dietas;

public sealed record ResultadoSolicitudPlanificacion(ResultadoPlanificacionNutricionalDto? Datos,
    IReadOnlyList<DiagnosticoPlanificacionDto> Errores);

public interface IPlanificacionNutricionalService
{
    Task<ContextoPlanificacionNutricionalDto?> ObtenerContextoAsync(int nutricionistaId, int pacienteId, CancellationToken token);
    Task<ResultadoSolicitudPlanificacion?> CalcularAsync(int nutricionistaId, int pacienteId,
        SolicitudPlanificacionNutricionalDto solicitud, CancellationToken token);
}
