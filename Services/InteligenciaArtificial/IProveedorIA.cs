using System.Text.Json;

namespace NutriApi.Services.InteligenciaArtificial;

public enum EstadoProveedorIA
{
    Exito = 0,
    Deshabilitado = 1,
    SolicitudInvalida = 2,
    LimiteAlcanzado = 3,
    ProveedorNoDisponible = 4,
    RespuestaInvalida = 5,
    Timeout = 6
}

public sealed record SolicitudProveedorIA(
    string Instrucciones,
    string Contexto,
    JsonElement EsquemaJson
);

public sealed record ResultadoProveedorIA(
    EstadoProveedorIA Estado,
    string? Contenido = null,
    int? TokensEntrada = null,
    int? TokensSalida = null
)
{
    public bool Exitoso => Estado == EstadoProveedorIA.Exito;

    // Solo se marca false cuando el adaptador puede asegurar que no inició el envío.
    public bool? SolicitudEnviada { get; init; }
}

public interface IProveedorIA
{
    EstadoProveedorIA DisponibilidadLocal => EstadoProveedorIA.Exito;

    Task<ResultadoProveedorIA> GenerarAsync(
        SolicitudProveedorIA solicitud,
        CancellationToken cancellationToken = default
    );
}
