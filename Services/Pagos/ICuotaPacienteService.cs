using NutriApi.DTOs.Pagos;

namespace NutriApi.Services.Pagos;

public interface ICuotaPacienteService
{
    Task<ResultadoPago<CuotaPacienteDto>> CrearAsync(
        int nutricionistaId,
        int pacienteId,
        GuardarCuotaPacienteDto dto
    );

    Task<ResultadoPago<List<CuotaPacienteDto>>> ObtenerTodasAsync(
        int nutricionistaId,
        int pacienteId,
        CancellationToken cancellationToken = default,
        PaginacionOpcional? paginacion = null
    );

    Task<ResultadoPago<CuotaPacienteDto>> ObtenerPorIdAsync(
        int nutricionistaId,
        int pacienteId,
        int cuotaId,
        CancellationToken cancellationToken = default
    );

    Task<ResultadoPago<CuotaPacienteDto>> EditarAsync(
        int nutricionistaId,
        int pacienteId,
        int cuotaId,
        GuardarCuotaPacienteDto dto
    );

    Task<ResultadoPago<CuotaPacienteDto>> AnularAsync(
        int nutricionistaId,
        int pacienteId,
        int cuotaId
    );

    Task<ResultadoPago<CuotaPacienteDto>> RegistrarPagoAsync(
        int nutricionistaId,
        int pacienteId,
        int cuotaId,
        RegistrarPagoCuotaDto dto
    );

    Task<ResultadoPago<ResultadoGeneracionCuotasDto>> GenerarMasivasAsync(
        int nutricionistaId,
        GenerarCuotasMasivasDto dto
    );
}
