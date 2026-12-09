using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NutriApi.Services.PlantillasIniciales;

namespace NutriApi.Controllers;

[ApiController]
[Route("api/plantillas-iniciales")]
[Authorize(Roles = Roles.Nutricionista)]
[ResponseCache(
    NoStore = true,
    Location = ResponseCacheLocation.None
)]
public sealed class PlantillasInicialesController
    : ControllerBase
{
    private readonly IPlantillasInicialesService _servicio;

    public PlantillasInicialesController(
        IPlantillasInicialesService servicio
    )
    {
        _servicio = servicio;
    }

    [HttpPost("inicializar")]
    public async Task<IActionResult> Inicializar(
        CancellationToken cancellationToken
    )
    {
        var claim = User.FindFirstValue(
            ClaimTypes.NameIdentifier
        );

        if (!int.TryParse(claim, out var nutricionistaId))
        {
            return Unauthorized(new
            {
                mensaje = "Usuario no válido."
            });
        }

        var resultado = await _servicio.InicializarAsync(
            nutricionistaId,
            cancellationToken
        );

        return resultado.Estado switch
        {
            EstadoCargaPlantillas.Importadas =>
                Ok(resultado),

            EstadoCargaPlantillas.YaInicializadas =>
                Ok(resultado),

            EstadoCargaPlantillas.CatalogoNoCompatible =>
                Conflict(resultado),

            EstadoCargaPlantillas.NutricionistaNoEncontrado =>
                NotFound(resultado),

            _ => StatusCode(500, new
            {
                mensaje = "Error de inicialización."
            })
        };
    }
}