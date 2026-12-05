using NutriApi.DTOs.ConfirmacionEmail;

namespace NutriApi.Services.ConfirmacionEmail;

public interface IConfirmacionEmailService
{
    Task<EstadoConfirmacionEmailDto?>
        ObtenerEstadoAsync(
            int usuarioId
        );

    Task<ResultadoConfirmacionEmail>
        SolicitarAsync(
            int usuarioId,
            CancellationToken cancellationToken = default
        );

    Task<ResultadoConfirmacionEmail>
        ConfirmarAsync(
            int usuarioId,
            string token
        );
}