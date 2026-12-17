using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NutriApi.DTOs.Alimentos;
using NutriApi.Services.Alimentos;

namespace NutriApi.Controllers;

[ApiController]
[Route("api/grupos-nutricionales")]
[Authorize(Roles = Roles.Nutricionista)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class GruposNutricionalesController(GrupoNutricionalService servicio) : ControllerBase
{
    [HttpGet]
    public Task<List<GrupoNutricionalDto>> ObtenerTodos(
        CancellationToken cancellationToken, [FromQuery] bool incluirInactivos = false
    ) => servicio.ObtenerTodosAsync(NutricionistaId(), incluirInactivos, cancellationToken);

    [HttpPost]
    public async Task<IActionResult> Crear(GuardarGrupoNutricionalDto dto, CancellationToken cancellationToken) =>
        Responder(await servicio.GuardarAsync(NutricionistaId(), null, dto, cancellationToken), StatusCodes.Status201Created);

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Editar(int id, GuardarGrupoNutricionalDto dto, CancellationToken cancellationToken) =>
        Responder(await servicio.GuardarAsync(NutricionistaId(), id, dto, cancellationToken));

    [HttpPatch("{id:int}/activar")]
    public async Task<IActionResult> Activar(int id, CancellationToken cancellationToken) =>
        Responder(await servicio.CambiarEstadoAsync(NutricionistaId(), id, true, cancellationToken));

    [HttpPatch("{id:int}/desactivar")]
    public async Task<IActionResult> Desactivar(int id, CancellationToken cancellationToken) =>
        Responder(await servicio.CambiarEstadoAsync(NutricionistaId(), id, false, cancellationToken));

    [HttpPut("/api/alimentos/{id:int}/grupo-nutricional")]
    public async Task<IActionResult> Asignar(int id, AsignarGrupoNutricionalDto dto, CancellationToken cancellationToken) =>
        Responder(await servicio.AsignarAsync(NutricionistaId(), id, dto.GrupoNutricionalId, cancellationToken));

    private int NutricionistaId() =>
        int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
            ? id
            : throw new UnauthorizedAccessException("Usuario no válido.");

    private IActionResult Responder<T>(ResultadoAlimento<T> resultado, int exito = StatusCodes.Status200OK) =>
        resultado.Exitoso
            ? StatusCode(exito, resultado.Datos)
            : resultado.TipoError switch
            {
                TipoErrorAlimento.Validacion => BadRequest(new { mensaje = resultado.Error }),
                TipoErrorAlimento.NoEncontrado => NotFound(new { mensaje = resultado.Error }),
                _ => StatusCode(500, new { mensaje = "Ocurrió un error interno." })
            };
}
