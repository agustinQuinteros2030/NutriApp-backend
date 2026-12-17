using NutriApi.DTOs.SeguimientoSemanal;

namespace NutriApi.Services.SeguimientoIA;

public enum EstadoAnalisisSeguimientoIA
{
    Exito,
    FechaInvalida,
    PacienteNoEncontrado,
    SinDatos,
    ContextoDemasiadoGrande,
    Deshabilitado,
    SolicitudRepetida,
    LimiteAlcanzado,
    ProveedorNoDisponible,
    RespuestaInvalida,
    Timeout,
    ResultadoIncierto,
    PersistenciaNoDisponible,
    FiltrosInvalidos,
    InformeNoEncontrado
}

public sealed record ResultadoAnalisisSeguimientoIA(EstadoAnalisisSeguimientoIA Estado, InformeSeguimientoSemanalIADto? Informe = null);

public interface IAnalisisSeguimientoIAService
{
    Task<ResultadoAnalisisSeguimientoIA> AnalizarAsync(int nutricionistaId, int pacienteId, DateOnly? fecha, CancellationToken token);
}

public sealed record ResultadoConsultaSeguimientoIA<T>(EstadoAnalisisSeguimientoIA Estado, T? Datos = default);

public interface IHistorialSeguimientoIAService
{
    Task<ResultadoConsultaSeguimientoIA<HistorialSeguimientoIADto>> ListarAsync(int nutricionistaId, int pacienteId,
        DateOnly? desde, DateOnly? hasta, int pagina, int tamanoPagina, CancellationToken token);

    Task<ResultadoAnalisisSeguimientoIA> ObtenerAsync(int nutricionistaId, int pacienteId, Guid informeId, CancellationToken token);

    Task<ResultadoConsultaSeguimientoIA<ConsumoSeguimientoIADto>> ObtenerConsumoAsync(int nutricionistaId, CancellationToken token);
}
