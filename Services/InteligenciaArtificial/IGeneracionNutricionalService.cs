using NutriApi.DTOs.InteligenciaArtificial;

namespace NutriApi.Services.InteligenciaArtificial;

public interface IGeneracionNutricionalService
{
    Task<ResultadoGeneracionIADto> GenerarAsync(
        int nutricionistaId,

        int pacienteId,

        GenerarDietaIADto dto,

        CancellationToken cancellationToken = default
    );
}