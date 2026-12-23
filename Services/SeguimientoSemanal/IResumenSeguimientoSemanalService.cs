using NutriApi.DTOs.SeguimientoSemanal;

namespace NutriApi.Services.SeguimientoSemanal;

public interface IResumenSeguimientoSemanalService
{
    Task<ResultadoSeguimientoSemanal<ResumenSeguimientoSemanalDto>> ObtenerAsync(
        int nutricionistaId, int pacienteId, DateOnly? fecha, CancellationToken token);

    internal Task<ResultadoSeguimientoSemanal<ResumenSeguimientoSemanalDto>> ObtenerParaAnalisisAsync(
        int nutricionistaId, int pacienteId, DateOnly? fecha, CancellationToken token) =>
        ObtenerAsync(nutricionistaId, pacienteId, fecha, token);
}
