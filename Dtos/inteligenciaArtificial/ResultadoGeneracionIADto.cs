namespace NutriApi.DTOs.InteligenciaArtificial;

public enum EstadoGeneracionIA
{
    Exito = 0,

    SolicitudInvalida = 1,

    PacienteNoEncontrado = 2,

    ContextoInvalido = 3,

    Deshabilitada = 4,

    LimiteAlcanzado = 5,

    ProveedorNoDisponible = 6,

    RespuestaInvalida = 7,

    Timeout = 8,

    SolicitudRepetida = 9,

    ConflictoIdempotencia = 10,

    GeneracionEnCurso = 11,

    ControlConsumoNoDisponible = 12
}

public sealed record ResultadoGeneracionIADto(
    EstadoGeneracionIA Estado,

    PropuestaDietaIADto? Propuesta = null,

    string? Error = null,

    int? TokensEntrada = null,

    int? TokensSalida = null,

    Guid? OperacionId = null
)
{
    public bool Exitoso =>
        Estado == EstadoGeneracionIA.Exito

        && Propuesta is not null;
}