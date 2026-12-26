using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NutriApi.DTOs.Dietas;
using NutriApi.Services.SustitucionesNutricionales;

namespace NutriApi.Controllers;

[ApiController]
[Route(
    "api/pacientes/{pacienteId:int}/dietas/{dietaId:int}/"
        + "comidas/{comidaId:int}/sustituciones-nutricionales"
)]
[Authorize(Roles = Roles.Nutricionista)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class SustitucionesNutricionalesController : ControllerBase
{
    private readonly ISustitucionNutricionalService _service;

    public SustitucionesNutricionalesController(ISustitucionNutricionalService service)
    {
        _service = service;
    }

    [HttpGet]
    public async Task<IActionResult> Simular(
        int pacienteId,
        int dietaId,
        int comidaId,
        CancellationToken cancellationToken
    )
    {
        var claim = User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (!int.TryParse(claim, out var nutricionistaId))
        {
            return Unauthorized(new { mensaje = "Usuario no válido." });
        }

        var resultado = await _service.SimularAsync(
            nutricionistaId,
            pacienteId,
            dietaId,
            comidaId,
            cancellationToken
        );

        return this.ResponderConMensaje(resultado);
    }
}
