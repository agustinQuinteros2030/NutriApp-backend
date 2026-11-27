using NutriApi.DTOs.Pagos;

namespace NutriApi.Services.Pagos;

public interface IAvisoCobroPacienteService
{
    Task<ResultadoPago<AvisoCobroPacienteDto>> ObtenerAsync(
        int pacienteId,
        CancellationToken cancellationToken = default
    );
}
