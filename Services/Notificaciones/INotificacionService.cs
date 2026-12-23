using NutriApi.DTOs.Notificaciones;
using NutriApp.Enums.Notificaciones;

namespace NutriApi.Services.Notificaciones;

public interface INotificacionService
{
    Task<List<NotificacionDto>> ObtenerAsync(
        int usuarioId,
        CancellationToken cancellationToken = default,
        PaginacionOpcional? paginacion = null
    );

    Task<ResumenNotificacionesDto> ObtenerResumenAsync(
        int usuarioId,
        CancellationToken cancellationToken = default
    );

    Task<bool> MarcarComoLeidaAsync(int usuarioId, int notificacionId);

    Task<int> MarcarTodasComoLeidasAsync(int usuarioId);

    Task<int> EliminarTodasAsync(int usuarioId);

    Task CrearAsync(
        int usuarioId,
        TipoNotificacion tipo,
        string titulo,
        string mensaje,
        string? recursoTipo = null,
        int? recursoId = null,
        int? emisorNutricionistaId = null
    );

    Task<int> MarcarComoLeidaPorRecursoAsync(int usuarioId, string recursoTipo, int recursoId);

    Task<int> EliminarPorRecursoAsync(int usuarioId, string recursoTipo, int recursoId);

    Task<int> ActualizarContenidoPorRecursoAsync(
        int usuarioId,
        string recursoTipo,
        int recursoId,
        string titulo,
        string mensaje
    );
}
