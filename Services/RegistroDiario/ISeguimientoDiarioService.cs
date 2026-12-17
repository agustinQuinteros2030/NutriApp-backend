using NutriApi.DTOs.RegistroDiario;

namespace NutriApi.Services.RegistroDiario;

public interface ISeguimientoDiarioService
{
    Task<ResultadoRegistroDiario<PesoDiarioDto>> GuardarPesoAsync(
        int pacienteId, GuardarPesoDiarioDto dto, CancellationToken token);

    Task<ResultadoRegistroDiario<PasosDiariosDto>> GuardarPasosAsync(
        int pacienteId, GuardarPasosDiariosDto dto, CancellationToken token);

    Task<ResultadoRegistroDiario<IReadOnlyList<PesoDiarioDto>>> ObtenerPesosAsync(
        int pacienteId, int? nutricionistaId, DateOnly? desde, DateOnly? hasta, CancellationToken token);

    Task<ResultadoRegistroDiario<IReadOnlyList<PasosDiariosDto>>> ObtenerPasosAsync(
        int pacienteId, int? nutricionistaId, DateOnly? desde, DateOnly? hasta, CancellationToken token);

    Task<ResultadoRegistroDiario<IReadOnlyList<VigenciaObjetivoPasosDto>>> ObtenerObjetivosPasosAsync(
        int pacienteId, int? nutricionistaId, DateOnly? desde, DateOnly? hasta, CancellationToken token);

    Task<ResultadoRegistroDiario<ConfiguracionSeguimientoDiarioDto>> ObtenerConfiguracionAsync(
        int pacienteId, int nutricionistaId, CancellationToken token);

    Task<ResultadoRegistroDiario<ConfiguracionSeguimientoDiarioDto>> GuardarConfiguracionAsync(
        int pacienteId, int nutricionistaId, ConfiguracionSeguimientoDiarioDto dto, CancellationToken token);

    Task<ResultadoRegistroDiario<RecordatoriosSeguimientoDiarioDto>> ObtenerRecordatoriosAsync(
        int pacienteId, CancellationToken token);

    Task<ResultadoRegistroDiario<ResumenSemanalSeguimientoDiarioDto>> ObtenerResumenAsync(
        int pacienteId, int? nutricionistaId, DateOnly? fecha, CancellationToken token);

    Task<ResultadoRegistroDiario<BienestarDiarioDto>> GuardarBienestarAsync(
        int pacienteId, GuardarBienestarDiarioDto dto, CancellationToken token);

    Task<ResultadoRegistroDiario<ResumenBienestarDiarioDto>> ObtenerBienestarAsync(
        int pacienteId, int? nutricionistaId, DateOnly? desde, DateOnly? hasta, CancellationToken token);

    Task<ResultadoRegistroDiario<ResumenBienestarDiarioDto>> ObtenerResumenSemanalBienestarAsync(
        int pacienteId, int? nutricionistaId, DateOnly? fecha, CancellationToken token);
}
