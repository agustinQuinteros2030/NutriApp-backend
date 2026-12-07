using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using NutriApi.DTOs.RecuperacionPassword;
using NutriApi.Services.RecuperacionPassword;

namespace NutriApi.Controllers;

[ApiController]
[Route("api/auth")]
[ResponseCache(
    NoStore = true,
    Location = ResponseCacheLocation.None
)]
public class RecuperacionPasswordController
    : ControllerBase
{
    private readonly IRecuperacionPasswordService _service;

    public RecuperacionPasswordController(
        IRecuperacionPasswordService service
    )
    {
        _service = service;
    }

    // ==========================================
    // SOLICITAR RECUPERACIÓN
    // PÚBLICO
    // ==========================================

    [AllowAnonymous]
    [EnableRateLimiting("AuthSensitive")]
    [HttpPost("solicitar-recuperacion")]
    public async Task<IActionResult>
        SolicitarRecuperacion(
            [FromBody] SolicitarRecuperacionPasswordDto dto
        )
    {
        var resultado =
            await _service.SolicitarAsync(dto.Email);

        if (!resultado.Exitoso)
        {
            return resultado.TipoError switch
            {
                TipoErrorRecuperacionPassword.Validacion =>
                    BadRequest(
                        new
                        {
                            error = resultado.Error
                        }
                    ),

                _ => StatusCode(
                    StatusCodes.Status500InternalServerError,
                    new
                    {
                        error = "Ocurrió un error interno."
                    }
                )
            };
        }

        return Ok(
            new MensajeRecuperacionPasswordDto
            {
                Mensaje =
                    "Si existe una cuenta habilitada asociada "
                    + "a ese correo electrónico, recibirás "
                    + "las instrucciones para recuperar "
                    + "tu contraseña. Recordá revisar "
                    + "la carpeta de spam."
            }
        );
    }

    // ==========================================
    // GENERAR RECUPERACIÓN PARA PACIENTE
    // NUTRICIONISTA
    // ==========================================

    [Authorize(Roles = Roles.Nutricionista)]
    [EnableRateLimiting("AuthSensitive")]
    [HttpPost(
    "~/api/pacientes/{pacienteId:int}/recuperacion-password"
)]
    public async Task<IActionResult> GenerarRecuperacionPaciente(
    int pacienteId
)
    {
        var nutricionistaId = ObtenerUsuarioId();

        if (!nutricionistaId.HasValue)
        {
            return Unauthorized();
        }

        var resultado =
            await _service.GenerarParaPacienteAsync(
                nutricionistaId.Value,
                pacienteId
            );

        if (resultado.Exitoso)
        {
            return Ok(resultado.Datos);
        }

        return resultado.TipoError switch
        {
            TipoErrorRecuperacionPassword.NoEncontrado =>
                NotFound(
                    new
                    {
                        error = resultado.Error
                    }
                ),

            TipoErrorRecuperacionPassword.Validacion =>
                BadRequest(
                    new
                    {
                        error = resultado.Error
                    }
                ),

            _ => StatusCode(
                StatusCodes.Status500InternalServerError,
                new
                {
                    error = "Ocurrió un error interno."
                }
            )
        };
    }
    // ==========================================
    // RESTABLECER CONTRASEÑA
    // PÚBLICO
    // ==========================================

    [AllowAnonymous]
    [EnableRateLimiting("AuthSensitive")]
    [HttpPost("restablecer-password")]
    public async Task<IActionResult>
        RestablecerPassword(
            [FromBody] RestablecerPasswordDto dto
        )
    {
        var resultado =
            await _service.RestablecerAsync(dto);

        if (resultado.Exitoso)
        {
            return Ok(
                new MensajeRecuperacionPasswordDto
                {
                    Mensaje =
                        "La contraseña fue actualizada correctamente."
                }
            );
        }

        return resultado.TipoError switch
        {
            TipoErrorRecuperacionPassword.TokenInvalido =>
                BadRequest(
                    new
                    {
                        error = resultado.Error
                    }
                ),

            TipoErrorRecuperacionPassword.Validacion =>
                BadRequest(
                    new
                    {
                        error = resultado.Error
                    }
                ),

            _ => StatusCode(
                StatusCodes.Status500InternalServerError,
                new
                {
                    error = "Ocurrió un error interno."
                }
            )
        };
    }

    // ==========================================
    // ID JWT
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