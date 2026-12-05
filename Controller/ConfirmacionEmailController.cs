using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using NutriApi.DTOs.ConfirmacionEmail;
using NutriApi.Services.ConfirmacionEmail;

namespace NutriApi.Controllers;

[ApiController]
[Route("api/auth/email")]
[Authorize(
    Roles = Roles.Paciente + "," + Roles.Nutricionista
)]
[ResponseCache(
    NoStore = true,
    Location = ResponseCacheLocation.None
)]
public class ConfirmacionEmailController
    : ControllerBase
{
    private readonly IConfirmacionEmailService
        _service;

    public ConfirmacionEmailController(
        IConfirmacionEmailService service
    )
    {
        _service = service;
    }

    // ==========================================
    // ESTADO DEL CORREO
    // ==========================================

    [HttpGet("estado")]
    public async Task<IActionResult> ObtenerEstado()
    {
        var usuarioId = ObtenerUsuarioId();

        if (!usuarioId.HasValue)
        {
            return Unauthorized();
        }

        var estado =
            await _service.ObtenerEstadoAsync(
                usuarioId.Value
            );

        if (estado is null)
        {
            return NotFound(
                new
                {
                    error = "Usuario no encontrado."
                }
            );
        }

        return Ok(estado);
    }

    // ==========================================
    // SOLICITAR CONFIRMACIÓN
    // ==========================================

    [EnableRateLimiting("AuthSensitive")]
    [HttpPost("solicitar-confirmacion")]
    public async Task<IActionResult>
        SolicitarConfirmacion(
            CancellationToken cancellationToken
        )
    {
        var usuarioId = ObtenerUsuarioId();

        if (!usuarioId.HasValue)
        {
            return Unauthorized();
        }

        var resultado =
            await _service.SolicitarAsync(
                usuarioId.Value,
                cancellationToken
            );

        return Responder(resultado);
    }

    // ==========================================
    // CONFIRMAR EMAIL
    // ==========================================

    [EnableRateLimiting("AuthSensitive")]
    [HttpPost("confirmar")]
    public async Task<IActionResult> Confirmar(
        [FromBody] ConfirmarEmailDto dto
    )
    {
        var usuarioId = ObtenerUsuarioId();

        if (!usuarioId.HasValue)
        {
            return Unauthorized();
        }

        var resultado =
            await _service.ConfirmarAsync(
                usuarioId.Value,
                dto.Token
            );

        return Responder(resultado);
    }

    // ==========================================
    // RESPUESTAS
    // ==========================================

    private IActionResult Responder(
        ResultadoConfirmacionEmail resultado
    )
    {
        return resultado switch
        {
            ResultadoConfirmacionEmail.Aceptado =>
                Ok(new
                {
                    codigo = "Aceptado",

                    mensaje =
                        "El correo de confirmación fue "
                        + "aceptado para su envío."
                }),

            ResultadoConfirmacionEmail.Confirmado =>
                Ok(new
                {
                    codigo = "Confirmado",

                    mensaje =
                        "Tu correo electrónico fue "
                        + "confirmado correctamente."
                }),

            ResultadoConfirmacionEmail.YaConfirmado =>
                Ok(new
                {
                    codigo = "YaConfirmado",

                    mensaje =
                        "Tu correo electrónico ya "
                        + "se encuentra confirmado."
                }),

            ResultadoConfirmacionEmail.NoEncontrado =>
                NotFound(new
                {
                    codigo = "NoEncontrado",

                    error = "Usuario no encontrado."
                }),

            ResultadoConfirmacionEmail.Validacion =>
                BadRequest(new
                {
                    codigo = "Validacion",

                    error =
                        "No existe un correo electrónico "
                        + "válido asociado a tu cuenta."
                }),

            ResultadoConfirmacionEmail.TokenInvalido =>
                BadRequest(new
                {
                    codigo = "TokenInvalido",

                    error =
                        "El enlace de confirmación no "
                        + "es válido o ya venció."
                }),

            ResultadoConfirmacionEmail.LimiteAlcanzado =>
                StatusCode(
                    StatusCodes.Status429TooManyRequests,
                    new
                    {
                        codigo = "LimiteAlcanzado",

                        error =
                            "Se alcanzó el límite de "
                            + "solicitudes. Intentá "
                            + "nuevamente más adelante."
                    }
                ),

            ResultadoConfirmacionEmail.NoConfigurado =>
                StatusCode(
                    StatusCodes.Status503ServiceUnavailable,
                    new
                    {
                        codigo = "NoConfigurado",

                        error =
                            "El servicio de correo "
                            + "no está disponible."
                    }
                ),

            ResultadoConfirmacionEmail.Rechazado =>
                StatusCode(
                    StatusCodes.Status502BadGateway,
                    new
                    {
                        codigo = "Rechazado",

                        error =
                            "No se pudo enviar el "
                            + "correo de confirmación."
                    }
                ),

            ResultadoConfirmacionEmail.Incierto =>
                StatusCode(
                    StatusCodes.Status503ServiceUnavailable,
                    new
                    {
                        codigo = "Incierto",

                        error =
                            "No pudimos confirmar el envío. "
                            + "Revisá tu bandeja de entrada "
                            + "antes de volver a solicitarlo."
                    }
                ),

            _ =>
                StatusCode(
                    StatusCodes.Status500InternalServerError,
                    new
                    {
                        codigo = "ErrorInterno",

                        error =
                            "Ocurrió un error interno."
                    }
                )
        };
    }

    // ==========================================
    // USUARIO AUTENTICADO
    // ==========================================

    private int? ObtenerUsuarioId()
    {
        var claim =
            User.FindFirstValue(
                ClaimTypes.NameIdentifier
            );

        if (
            !int.TryParse(claim, out var id)
            || id <= 0
        )
        {
            return null;
        }

        return id;
    }
}