using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using NutriApi.Configuracion;
using NutriApi.DTOs.InteligenciaArtificial;
using NutriApi.Services.Dietas;
using NutriApi.Services.InteligenciaArtificial;

namespace NutriApi.Controllers;

[ApiController]
[Route("api/pacientes/{pacienteId:int}/dietas/ia")]
[Authorize(Roles = "Nutricionista")]
[ResponseCache(
    NoStore = true,
    Location = ResponseCacheLocation.None
)]
public sealed class DietasIAController : ControllerBase
{
    private readonly GeneracionNutricionalProtegidaService
        _generador;

    private readonly CreadorDietaDesdeContenido
        _creador;

    private readonly InteligenciaArtificialOpciones
        _opciones;

    public DietasIAController(
        GeneracionNutricionalProtegidaService generador,

        CreadorDietaDesdeContenido creador,

        IOptions<InteligenciaArtificialOpciones> opciones
    )
    {
        _generador = generador;

        _creador = creador;

        _opciones = opciones.Value;
    }

    // ==========================================
    // GENERAR PROPUESTA NUTRICIONAL
    // ==========================================

    [HttpPost("generar")]
    [EnableRateLimiting("IAGeneracion")]
    [RequestSizeLimit(16384)]
    public async Task<IActionResult> Generar(
        int pacienteId,

        [FromBody] GenerarDietaIADto dto,

        CancellationToken cancellationToken
    )
    {
        if (!IntentarObtenerNutricionistaId(
            out var nutricionistaId))
        {
            return Unauthorized();
        }

        if (pacienteId <= 0 || dto is null)
        {
            return BadRequest(new
            {
                codigo = "SolicitudInvalida",

                mensaje = "La solicitud no es válida."
            });
        }

        // ======================================
        // VALIDAR CLAVE DE IDEMPOTENCIA
        // ======================================

        if (!IntentarObtenerClaveIdempotencia(
            out var claveIdempotencia))
        {
            return BadRequest(new
            {
                codigo = "ClaveIdempotenciaInvalida",

                mensaje =
                    "Debe proporcionar una clave "
                    + "Idempotency-Key válida."
            });
        }

        // ======================================
        // GENERAR MEDIANTE SERVICIO PROTEGIDO
        // ======================================

        var resultado =
            await _generador.GenerarAsync(
                nutricionistaId,

                pacienteId,

                claveIdempotencia,

                dto,

                cancellationToken
            );

        return ConvertirGeneracion(resultado);
    }

    // ==========================================
    // CONFIRMAR PROPUESTA NUTRICIONAL
    // ==========================================

    [HttpPost("confirmar")]
    [EnableRateLimiting("IAConfirmacion")]
    [RequestSizeLimit(131072)]
    public async Task<IActionResult> Confirmar(
        int pacienteId,

        [FromBody] ConfirmarDietaIADto dto,

        CancellationToken cancellationToken
    )
    {
        if (!IntentarObtenerNutricionistaId(
            out var nutricionistaId))
        {
            return Unauthorized();
        }

        if (pacienteId <= 0

            || dto is null

            || dto.OperacionId == Guid.Empty

            || dto.Dieta is null)
        {
            return BadRequest(new
            {
                codigo = "SolicitudInvalida",

                mensaje =
                    "La propuesta que se desea "
                    + "confirmar no es válida."
            });
        }

        // ======================================
        // VERIFICAR FUNCIONALIDAD
        // ======================================

        if (!_opciones.Habilitada)
        {
            return StatusCode(
                StatusCodes.Status503ServiceUnavailable,

                new
                {
                    codigo = "Deshabilitada",

                    mensaje =
                        "La inteligencia artificial "
                        + "está deshabilitada."
                }
            );
        }

        // ======================================
        // CONFIRMAR TRANSACCIONALMENTE
        // ======================================

        var resultado =
            await _creador.ConfirmarGeneracionAsync(
                nutricionistaId,

                pacienteId,

                dto.OperacionId,

                dto.Dieta,

                cancellationToken
            );

        if (resultado.Exitoso
            && resultado.Datos is not null)
        {
            // La primera confirmación y una
            // confirmación repetida devuelven 200.

            return Ok(resultado.Datos);
        }

        // ======================================
        // MAPEAR ERRORES DE CONFIRMACION
        // ======================================

        var error = new
        {
            codigo = resultado.TipoError.ToString(),

            mensaje = resultado.TipoError
                == TipoErrorDieta.ErrorInterno

                ? "No se pudo confirmar la dieta."

                : resultado.Error
                    ?? "No se pudo confirmar la dieta."
        };

        return resultado.TipoError switch
        {
            TipoErrorDieta.Validacion =>
                BadRequest(error),

            TipoErrorDieta.NoEncontrado =>
                NotFound(error),

            TipoErrorDieta.Conflicto =>
                Conflict(error),

            _ => StatusCode(
                StatusCodes.Status500InternalServerError,

                new
                {
                    codigo = "ErrorInterno",

                    mensaje =
                        "No se pudo confirmar la dieta."
                }
            )
        };
    }

    // ==========================================
    // MAPEAR RESULTADO DE GENERACION
    // ==========================================

    private IActionResult ConvertirGeneracion(
        ResultadoGeneracionIADto resultado
    )
    {
        if (resultado.Exitoso

            && resultado.OperacionId.HasValue

            && resultado.OperacionId.Value != Guid.Empty)
        {
            return Ok(new
            {
                estado = resultado.Estado.ToString(),

                operacionId = resultado.OperacionId,

                propuesta = resultado.Propuesta,

                tokensEntrada = resultado.TokensEntrada,

                tokensSalida = resultado.TokensSalida
            });
        }

        if (resultado.Estado == EstadoGeneracionIA.Exito)
        {
            return StatusCode(
                StatusCodes.Status503ServiceUnavailable,

                new
                {
                    codigo = "ControlConsumoNoDisponible",

                    mensaje =
                        "La propuesta no pudo registrarse "
                        + "de manera segura."
                }
            );
        }

        var error = new
        {
            codigo = resultado.Estado.ToString(),

            mensaje = resultado.Error
                ?? "No se pudo generar la dieta.",

            operacionId = resultado.OperacionId
        };

        return resultado.Estado switch
        {
            EstadoGeneracionIA.SolicitudInvalida =>
                BadRequest(error),

            EstadoGeneracionIA.PacienteNoEncontrado =>
                NotFound(error),

            EstadoGeneracionIA.ContextoInvalido =>
                UnprocessableEntity(error),

            EstadoGeneracionIA.SolicitudRepetida =>
                Conflict(error),

            EstadoGeneracionIA.ConflictoIdempotencia =>
                Conflict(error),

            EstadoGeneracionIA.GeneracionEnCurso =>
                Conflict(error),

            EstadoGeneracionIA.LimiteAlcanzado =>
                StatusCode(
                    StatusCodes.Status429TooManyRequests,
                    error
                ),

            EstadoGeneracionIA.Deshabilitada =>
                StatusCode(
                    StatusCodes.Status503ServiceUnavailable,
                    error
                ),

            EstadoGeneracionIA.ControlConsumoNoDisponible =>
                StatusCode(
                    StatusCodes.Status503ServiceUnavailable,
                    error
                ),

            EstadoGeneracionIA.ProveedorNoDisponible =>
                StatusCode(
                    StatusCodes.Status503ServiceUnavailable,
                    error
                ),

            EstadoGeneracionIA.RespuestaInvalida =>
                StatusCode(
                    StatusCodes.Status502BadGateway,
                    error
                ),

            EstadoGeneracionIA.Timeout =>
                StatusCode(
                    StatusCodes.Status504GatewayTimeout,
                    error
                ),

            _ => StatusCode(
                StatusCodes.Status500InternalServerError,

                new
                {
                    codigo = "ErrorInterno",

                    mensaje =
                        "No se pudo generar la dieta."
                }
            )
        };
    }

    // ==========================================
    // USUARIO AUTENTICADO
    // ==========================================

    private bool IntentarObtenerNutricionistaId(
        out int nutricionistaId
    )
    {
        var claim =
            User.FindFirstValue(
                ClaimTypes.NameIdentifier
            );

        return int.TryParse(
            claim,

            out nutricionistaId
        )
        && nutricionistaId > 0;
    }

    // ==========================================
    // CLAVE DE IDEMPOTENCIA
    // ==========================================

    private bool IntentarObtenerClaveIdempotencia(
        out Guid clave
    )
    {
        clave = Guid.Empty;

        if (!Request.Headers.TryGetValue(
            "Idempotency-Key",

            out var valores))
        {
            return false;
        }

        // Rechazamos encabezados repetidos
        // o con múltiples valores.

        if (valores.Count != 1)
        {
            return false;
        }

        return Guid.TryParseExact(
            valores[0],

            "D",

            out clave
        )
        && clave != Guid.Empty;
    }
}