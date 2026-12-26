using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NutriApi.DTOs.Dietas;
using NutriApi.Services.Dietas;

namespace NutriApi.Controllers;

[ApiController]
[Route(
    "api/pacientes/{pacienteId:int}/dietas/{dietaId:int}/comidas/{comidaId:int}/secciones/{seccionId:int}/opciones"
)]
[Authorize(Roles = Roles.Nutricionista)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class OpcionesComidaController : ControllerBase
{
    private readonly IOpcionComidaService _opcionService;

    public OpcionesComidaController(IOpcionComidaService opcionService)
    {
        _opcionService = opcionService;
    }

    // ==========================================
    // OPCIONES
    // ==========================================

    [HttpPost]
    public async Task<IActionResult> CrearOpcion(
        int pacienteId,
        int dietaId,
        int comidaId,
        int seccionId,
        CrearOpcionSeccionComidaDto dto
    )
    {
        var resultado = await _opcionService.CrearOpcionAsync(
            ObtenerUsuarioIdActual(),
            pacienteId,
            dietaId,
            comidaId,
            seccionId,
            dto
        );

        return this.ResponderConMensaje(resultado);
    }

    [HttpGet]
    public async Task<IActionResult> ObtenerOpciones(
        int pacienteId,
        int dietaId,
        int comidaId,
        int seccionId
    )
    {
        var resultado = await _opcionService.ObtenerOpcionesAsync(
            ObtenerUsuarioIdActual(),
            pacienteId,
            dietaId,
            comidaId,
            seccionId
        );

        return this.ResponderConMensaje(resultado);
    }

    [HttpGet("{opcionId:int}")]
    public async Task<IActionResult> ObtenerOpcion(
        int pacienteId,
        int dietaId,
        int comidaId,
        int seccionId,
        int opcionId
    )
    {
        var resultado = await _opcionService.ObtenerOpcionAsync(
            ObtenerUsuarioIdActual(),
            pacienteId,
            dietaId,
            comidaId,
            seccionId,
            opcionId
        );

        return this.ResponderConMensaje(resultado);
    }

    [HttpPut("{opcionId:int}")]
    public async Task<IActionResult> EditarOpcion(
        int pacienteId,
        int dietaId,
        int comidaId,
        int seccionId,
        int opcionId,
        EditarOpcionSeccionComidaDto dto
    )
    {
        var resultado = await _opcionService.EditarOpcionAsync(
            ObtenerUsuarioIdActual(),
            pacienteId,
            dietaId,
            comidaId,
            seccionId,
            opcionId,
            dto
        );

        return this.ResponderConMensaje(resultado);
    }

    [HttpDelete("{opcionId:int}")]
    public async Task<IActionResult> EliminarOpcion(
        int pacienteId,
        int dietaId,
        int comidaId,
        int seccionId,
        int opcionId
    )
    {
        var resultado = await _opcionService.EliminarOpcionAsync(
            ObtenerUsuarioIdActual(),
            pacienteId,
            dietaId,
            comidaId,
            seccionId,
            opcionId
        );

        return this.ResponderConMensaje(resultado);
    }

    // ==========================================
    // ITEMS
    // ==========================================

    [HttpPost("{opcionId:int}/items")]
    public async Task<IActionResult> CrearItem(
        int pacienteId,
        int dietaId,
        int comidaId,
        int seccionId,
        int opcionId,
        CrearItemOpcionComidaDto dto
    )
    {
        var resultado = await _opcionService.CrearItemAsync(
            ObtenerUsuarioIdActual(),
            pacienteId,
            dietaId,
            comidaId,
            seccionId,
            opcionId,
            dto
        );

        return this.ResponderConMensaje(resultado);
    }

    [HttpPut("{opcionId:int}/items/{itemId:int}")]
    public async Task<IActionResult> EditarItem(
        int pacienteId,
        int dietaId,
        int comidaId,
        int seccionId,
        int opcionId,
        int itemId,
        EditarItemOpcionComidaDto dto
    )
    {
        var resultado = await _opcionService.EditarItemAsync(
            ObtenerUsuarioIdActual(),
            pacienteId,
            dietaId,
            comidaId,
            seccionId,
            opcionId,
            itemId,
            dto
        );

        return this.ResponderConMensaje(resultado);
    }

    [HttpDelete("{opcionId:int}/items/{itemId:int}")]
    public async Task<IActionResult> EliminarItem(
        int pacienteId,
        int dietaId,
        int comidaId,
        int seccionId,
        int opcionId,
        int itemId
    )
    {
        var resultado = await _opcionService.EliminarItemAsync(
            ObtenerUsuarioIdActual(),
            pacienteId,
            dietaId,
            comidaId,
            seccionId,
            opcionId,
            itemId
        );

        return this.ResponderConMensaje(resultado);
    }

    // ==========================================
    // JWT
    // ==========================================

    private int ObtenerUsuarioIdActual()
    {
        var claim = User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (!int.TryParse(claim, out var id))
        {
            throw new UnauthorizedAccessException("Usuario no válido.");
        }

        return id;
    }
}
