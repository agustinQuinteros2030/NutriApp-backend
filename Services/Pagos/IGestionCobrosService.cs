using NutriApi.DTOs.Pagos;

namespace NutriApi.Services.Pagos;

public interface IGestionCobrosService
{
    Task<ResultadoPago<DashboardCobrosDto>> ObtenerDashboardAsync(
        int nutricionistaId,
        DateOnly? periodo = null
    );

    Task<ResultadoPago<List<DeudorPacienteDto>>> ObtenerDeudoresAsync(
        int nutricionistaId,
        string? buscar = null,
        bool? activo = null
    );

    Task<ResultadoPago<List<CuotaPendienteCobroDto>>> ObtenerVencimientosAsync(
        int nutricionistaId,
        int dias = 7
    );

    Task<ResultadoPago<GestionMensualCobrosDto>> ObtenerPacientesMensualAsync(
        int nutricionistaId,
        DateOnly? periodo = null,
        string? buscar = null,
        bool? activo = null,
        string? estado = null
    );
}