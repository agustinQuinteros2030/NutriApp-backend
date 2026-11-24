using NutriApi.DTOs.SolicitudesCompetencias;
using NutriApp.Enums.Competencias;

namespace NutriApi.Services.SolicitudesCompetencias;

public interface ISolicitudCompetenciaService
{
    Task<ResultadoSolicitudCompetencia<SolicitudCompetenciaDto>> CrearAsync(
        int pacienteId,
        CrearSolicitudCompetenciaDto dto
    );

    Task<ResultadoSolicitudCompetencia<List<SolicitudCompetenciaDto>>> ObtenerPropiasAsync(
        int pacienteId
    );

    Task<ResultadoSolicitudCompetencia<List<SolicitudCompetenciaDto>>> ObtenerNutricionistaAsync(
        int nutricionistaId,
        EstadoSolicitudCompetencia? estado = null
    );

    Task<ResultadoSolicitudCompetencia<SolicitudCompetenciaDto>> AprobarAsync(
        int nutricionistaId,
        int solicitudId
    );

    Task<ResultadoSolicitudCompetencia<SolicitudCompetenciaDto>> RechazarAsync(
        int nutricionistaId,
        int solicitudId,
        RechazarSolicitudCompetenciaDto dto
    );
}