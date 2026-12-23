using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NutriApi.DTOs.Dietas;
using NutriApi.Services.Dietas;

namespace NutriApi.Controllers;

[ApiController]
[Authorize(Roles = Roles.Nutricionista)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/pacientes/{pacienteId:int}/planificacion-nutricional")]
public sealed class PlanificacionNutricionalController(IPlanificacionNutricionalService servicio) : ControllerBase
{
    [HttpGet("contexto")]
    [ProducesResponseType<ContextoPlanificacionNutricionalDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Contexto(int pacienteId, CancellationToken token)
    {
        if (!ObtenerUsuario(out var id)) return Unauthorized();
        var contexto = await servicio.ObtenerContextoAsync(id, pacienteId, token);
        return contexto is null ? NotFound() : Ok(contexto);
    }

    [HttpPost("calcular")]
    [RequestSizeLimit(1048576)]
    [ProducesResponseType<ResultadoPlanificacionNutricionalDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorPlanificacionNutricionalDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Calcular(int pacienteId, [FromBody] SolicitudPlanificacionNutricionalDto solicitud, CancellationToken token)
    {
        if (!ObtenerUsuario(out var id)) return Unauthorized();
        var resultado = await servicio.CalcularAsync(id, pacienteId, solicitud, token);
        if (resultado is null) return NotFound();
        return resultado.Datos is { } datos ? Ok(datos) : BadRequest(new ErrorPlanificacionNutricionalDto(resultado.Errores));
    }

    private bool ObtenerUsuario(out int id) => int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out id) && id > 0;
}
