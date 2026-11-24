using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NutriApi.DTOs.SolicitudesCompetencias;
using NutriApi.Services.SolicitudesCompetencias;
using NutriApp.Enums.Competencias;

namespace NutriApi.Controllers;

[ApiController]
[Route("api")]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class SolicitudesCompetenciasController : ControllerBase
{
    private readonly ISolicitudCompetenciaService _solicitudService;

    public SolicitudesCompetenciasController(ISolicitudCompetenciaService solicitudService)
    {
        _solicitudService = solicitudService;
    }

    // ==========================================
    // PACIENTE - CREAR SOLICITUD
    // ==========================================

    [Authorize(Roles = "Paciente")]
    [HttpPost("paciente/solicitudes-competencias")]
    public async Task<IActionResult> Crear([FromBody] CrearSolicitudCompetenciaDto dto)
    {
        var pacienteId = ObtenerUsuarioId();

        if (!pacienteId.HasValue)
        {
            return Unauthorized();
        }

        var resultado = await _solicitudService.CrearAsync(pacienteId.Value, dto);

        if (!resultado.Exitoso)
        {
            return ResponderError(resultado);
        }

        return StatusCode(StatusCodes.Status201Created, resultado.Datos);
    }

    // ==========================================
    // PACIENTE - MIS SOLICITUDES
    // ==========================================

    [Authorize(Roles = "Paciente")]
    [HttpGet("paciente/solicitudes-competencias")]
    public async Task<IActionResult> ObtenerPropias()
    {
        var pacienteId = ObtenerUsuarioId();

        if (!pacienteId.HasValue)
        {
            return Unauthorized();
        }

        var resultado = await _solicitudService.ObtenerPropiasAsync(pacienteId.Value);

        if (!resultado.Exitoso)
        {
            return ResponderError(resultado);
        }

        return Ok(resultado.Datos);
    }

    // ==========================================
    // NUTRICIONISTA - SOLICITUDES RECIBIDAS
    // ==========================================

    [Authorize(Roles = "Nutricionista")]
    [HttpGet("nutricionista/solicitudes-competencias")]
    public async Task<IActionResult> ObtenerRecibidas(
        [FromQuery] EstadoSolicitudCompetencia? estado = null
    )
    {
        var nutricionistaId = ObtenerUsuarioId();

        if (!nutricionistaId.HasValue)
        {
            return Unauthorized();
        }

        var resultado = await _solicitudService.ObtenerNutricionistaAsync(
            nutricionistaId.Value,
            estado
        );

        if (!resultado.Exitoso)
        {
            return ResponderError(resultado);
        }

        return Ok(resultado.Datos);
    }

    // ==========================================
    // NUTRICIONISTA - APROBAR SOLICITUD
    // ==========================================

    [Authorize(Roles = "Nutricionista")]
    [HttpPut("nutricionista/solicitudes-competencias/{solicitudId:int}/aprobar")]
    public async Task<IActionResult> Aprobar(int solicitudId)
    {
        var nutricionistaId = ObtenerUsuarioId();

        if (!nutricionistaId.HasValue)
        {
            return Unauthorized();
        }

        var resultado = await _solicitudService.AprobarAsync(nutricionistaId.Value, solicitudId);

        if (!resultado.Exitoso)
        {
            return ResponderError(resultado);
        }

        return Ok(resultado.Datos);
    }

    // ==========================================
    // NUTRICIONISTA - RECHAZAR SOLICITUD
    // ==========================================

    [Authorize(Roles = "Nutricionista")]
    [HttpPut("nutricionista/solicitudes-competencias/{solicitudId:int}/rechazar")]
    public async Task<IActionResult> Rechazar(
        int solicitudId,
        [FromBody] RechazarSolicitudCompetenciaDto dto
    )
    {
        var nutricionistaId = ObtenerUsuarioId();

        if (!nutricionistaId.HasValue)
        {
            return Unauthorized();
        }

        var resultado = await _solicitudService.RechazarAsync(
            nutricionistaId.Value,
            solicitudId,
            dto
        );

        if (!resultado.Exitoso)
        {
            return ResponderError(resultado);
        }

        return Ok(resultado.Datos);
    }

    // ==========================================
    // OBTENER ID DEL JWT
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
    // RESPUESTAS DE ERROR
    // ==========================================

    private IActionResult ResponderError<T>(ResultadoSolicitudCompetencia<T> resultado)
    {
        return resultado.TipoError switch
        {
            TipoErrorSolicitudCompetencia.Validacion => BadRequest(new { error = resultado.Error }),

            TipoErrorSolicitudCompetencia.NoEncontrado => NotFound(new { error = resultado.Error }),

            TipoErrorSolicitudCompetencia.Conflicto => Conflict(new { error = resultado.Error }),

            _ => StatusCode(
                StatusCodes.Status500InternalServerError,
                new { error = "Ocurrió un error interno." }
            ),
        };
    }
}
