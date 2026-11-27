using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NutriApi.DTOs.Pagos;
using NutriApi.Services.Pagos;

namespace NutriApi.Controllers;

[ApiController]
[Route("api/paciente/cobros")]
[Authorize(Roles = "Paciente")]
public class CobrosPacienteController : ControllerBase
{
    private readonly IAvisoCobroPacienteService _service;

    public CobrosPacienteController(IAvisoCobroPacienteService service)
    {
        _service = service;
    }

    // ==========================================
    // OBTENER ESTADO FINANCIERO
    // ==========================================

    [HttpGet("estado")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> ObtenerEstado(CancellationToken cancellationToken)
    {
        var claim = User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (!int.TryParse(claim, out var pacienteId) || pacienteId <= 0)
        {
            return Unauthorized();
        }

        var resultado = await _service.ObtenerAsync(pacienteId, cancellationToken);

        if (resultado.Exitoso)
        {
            return Ok(resultado.Datos);
        }

        return resultado.TipoError switch
        {
            TipoErrorPago.NoEncontrado => NotFound(new { error = resultado.Error }),

            _ => StatusCode(
                StatusCodes.Status500InternalServerError,
                new { error = "No se pudo consultar el estado financiero." }
            ),
        };
    }
}
