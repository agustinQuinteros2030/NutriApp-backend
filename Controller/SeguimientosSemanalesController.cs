using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NutriApi.DTOs.SeguimientoSemanal;
using NutriApi.Services.SeguimientoSemanal;

namespace NutriApi.Controllers;

[ApiController]
[Route("api")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class SeguimientosSemanalesController : ControllerBase
{
    private readonly ISeguimientoSemanalService _service;
    private readonly IResumenSeguimientoSemanalService _resumen;

    public SeguimientosSemanalesController(ISeguimientoSemanalService service, IResumenSeguimientoSemanalService resumen)
    {
        _service = service;
        _resumen = resumen;
    }

    [Authorize(Roles = Roles.Nutricionista)]
    [HttpGet("pacientes/{pacienteId:int}/seguimiento/resumen-integral-semanal")]
    public async Task<IActionResult> ObtenerResumenIntegral(int pacienteId, [FromQuery] DateOnly? fecha, CancellationToken token)
    {
        var nutricionistaId = ObtenerUsuarioId();
        if (!nutricionistaId.HasValue)
        {
            return Unauthorized();
        }

        return Responder(await _resumen.ObtenerAsync(nutricionistaId.Value, pacienteId, fecha, token));
    }

    // ==========================================
    // PACIENTE
    // ESTADO DEL SEGUIMIENTO ACTUAL
    // ==========================================

    [Authorize(Roles = Roles.Paciente)]
    [HttpGet("paciente/seguimiento-semanal/actual")]
    public async Task<IActionResult> ObtenerEstadoActual()
    {
        var pacienteId = ObtenerUsuarioId();

        if (!pacienteId.HasValue)
        {
            return Unauthorized();
        }

        var resultado = await _service.ObtenerEstadoActualAsync(pacienteId.Value);

        return Responder(resultado);
    }

    // ==========================================
    // PACIENTE
    // COMPLETAR SEGUIMIENTO DE LA SEMANA
    // ==========================================

    [Authorize(Roles = Roles.Paciente)]
    [HttpPost("paciente/seguimientos-semanales")]
    public async Task<IActionResult> CrearSeguimiento([FromBody] CrearSeguimientoSemanalDto dto)
    {
        var pacienteId = ObtenerUsuarioId();

        if (!pacienteId.HasValue)
        {
            return Unauthorized();
        }

        var resultado = await _service.CrearActualAsync(pacienteId.Value, dto);

        return Responder(resultado);
    }

    // ==========================================
    // PACIENTE
    // HISTORIAL PROPIO
    // ==========================================

    [Authorize(Roles = Roles.Paciente)]
    [HttpGet("paciente/seguimientos-semanales")]
    public async Task<IActionResult> ObtenerPropios()
    {
        var pacienteId = ObtenerUsuarioId();

        if (!pacienteId.HasValue)
        {
            return Unauthorized();
        }

        var resultado = await _service.ObtenerPropiosAsync(pacienteId.Value);

        return Responder(resultado);
    }

    // ==========================================
    // NUTRICIONISTA
    // HISTORIAL DE UN PACIENTE
    // ==========================================

    [Authorize(Roles = Roles.Nutricionista)]
    [HttpGet("pacientes/{pacienteId:int}/seguimientos-semanales")]
    public async Task<IActionResult> ObtenerSeguimientosPaciente(int pacienteId)
    {
        var nutricionistaId = ObtenerUsuarioId();

        if (!nutricionistaId.HasValue)
        {
            return Unauthorized();
        }

        var resultado = await _service.ObtenerPacienteAsync(nutricionistaId.Value, pacienteId);

        return Responder(resultado);
    }

    // ==========================================
    // NUTRICIONISTA
    // DETALLE DE UN SEGUIMIENTO
    // ==========================================

    [Authorize(Roles = Roles.Nutricionista)]
    [HttpGet("pacientes/{pacienteId:int}/seguimientos-semanales/{seguimientoId:int}")]
    public async Task<IActionResult> ObtenerDetalleSeguimiento(int pacienteId, int seguimientoId)
    {
        var nutricionistaId = ObtenerUsuarioId();

        if (!nutricionistaId.HasValue)
        {
            return Unauthorized();
        }

        var resultado = await _service.ObtenerDetallePacienteAsync(
            nutricionistaId.Value,
            pacienteId,
            seguimientoId
        );

        return Responder(resultado);
    }

    // ==========================================
    // NUTRICIONISTA
    // REVISAR SEGUIMIENTO
    // ==========================================

    [Authorize(Roles = Roles.Nutricionista)]
    [HttpPut("pacientes/{pacienteId:int}/seguimientos-semanales/{seguimientoId:int}/revision")]
    public async Task<IActionResult> RevisarSeguimiento(
        int pacienteId,
        int seguimientoId,
        [FromBody] RevisarSeguimientoSemanalDto dto
    )
    {
        var nutricionistaId = ObtenerUsuarioId();

        if (!nutricionistaId.HasValue)
        {
            return Unauthorized();
        }

        var resultado = await _service.RevisarAsync(
            nutricionistaId.Value,
            pacienteId,
            seguimientoId,
            dto
        );

        return Responder(resultado);
    }

    // ==========================================
    // USUARIO AUTENTICADO
    // ==========================================

    private int? ObtenerUsuarioId()
    {
        var claim = User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (!int.TryParse(claim, out var usuarioId))
        {
            return null;
        }

        return usuarioId;
    }

    // ==========================================
    // RESPUESTA GENÉRICA
    // ==========================================

    private IActionResult Responder<T>(ResultadoSeguimientoSemanal<T> resultado)
    {
        if (resultado.Exitoso)
        {
            return Ok(resultado.Datos);
        }

        return resultado.TipoError switch
        {
            TipoErrorSeguimientoSemanal.NoEncontrado => NotFound(new { error = resultado.Error }),

            TipoErrorSeguimientoSemanal.Validacion => BadRequest(new { error = resultado.Error }),

            TipoErrorSeguimientoSemanal.Conflicto => Conflict(new { error = resultado.Error }),

            _ => StatusCode(
                StatusCodes.Status500InternalServerError,
                new { error = "Ocurrió un error interno." }
            ),
        };
    }
}
