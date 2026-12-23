using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NutriApi.Services.Dashboard;

namespace NutriApi.Controllers;

[ApiController]
[Route("api/nutricionista/dashboard")]
[Authorize(Roles = Roles.Nutricionista)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class DashboardNutricionistaController : ControllerBase
{
    private readonly IDashboardNutricionistaService _service;

    public DashboardNutricionistaController(IDashboardNutricionistaService service)
    {
        _service = service;
    }

    [HttpGet]
    public async Task<IActionResult> Obtener()
    {
        var nutricionistaId = ObtenerUsuarioId();

        if (!nutricionistaId.HasValue)
        {
            return Unauthorized();
        }

        var dashboard = await _service.ObtenerAsync(nutricionistaId.Value, HttpContext.RequestAborted);

        return Ok(dashboard);
    }

    private int? ObtenerUsuarioId()
    {
        var claim = User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (!int.TryParse(claim, out var id))
        {
            return null;
        }

        return id;
    }
}
