using NutriApi.DTOs.Pacientes;

namespace NutriApi.Services.Pacientes;

public interface IPacienteService
{
    Task<ResultadoPaciente<PacienteDetalleDto>>
        CrearAsync(
            int nutricionistaId,
            CrearPacienteDto dto
        );

    Task<List<PacienteListadoDto>>
        ObtenerTodosAsync(
            int nutricionistaId,
            string? buscar,
            CancellationToken cancellationToken = default,
            PaginacionOpcional? paginacion = null
        );

    Task<ResultadoPaciente<PacienteDetalleDto>>
        ObtenerPorIdAsync(
            int nutricionistaId,
            int pacienteId,
            CancellationToken cancellationToken = default
        );

    Task<ResultadoPaciente<PacienteDetalleDto>>
        EditarAsync(
            int nutricionistaId,
            int pacienteId,
            EditarPacienteDto dto
        );

    Task<ResultadoPaciente<ImpactoDesactivacionPacienteDto>> ObtenerImpactoDesactivacionAsync(
        int nutricionistaId, int pacienteId, CancellationToken cancellationToken = default);

    Task<ResultadoPaciente<bool>>
        CambiarEstadoAsync(
            int nutricionistaId,
            int pacienteId,
            bool activo,
            bool cancelarTurnosFuturos = false
        );
}
