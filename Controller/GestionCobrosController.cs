using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NutriApi.DTOs.Pagos;
using NutriApi.Services.Pagos;

namespace NutriApi.Controllers;

[ApiController]
[Route("api/nutricionista/cobros")]
[Authorize(Roles = "Nutricionista")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class GestionCobrosController : ControllerBase
{
    private readonly IGestionCobrosService _service;
    private readonly ICuotaPacienteService _cuotas;

    public GestionCobrosController(IGestionCobrosService service, ICuotaPacienteService cuotas)
    {
        _service = service;
        _cuotas = cuotas;
    }

    // ==========================================
    // DASHBOARD FINANCIERO
    // ==========================================

    [HttpGet("dashboard")]
    public Task<IActionResult> ObtenerDashboard([FromQuery] DateOnly? periodo = null)
    {
        return EjecutarAsync(id => _service.ObtenerDashboardAsync(id, periodo, HttpContext.RequestAborted));
    }

    // ==========================================
    // DEUDORES
    // ==========================================

    [HttpGet("deudores")]
    public Task<IActionResult> ObtenerDeudores(
        [FromQuery] string? buscar = null,
        [FromQuery] bool? activo = null
    )
    {
        return EjecutarAsync(id => _service.ObtenerDeudoresAsync(id, buscar, activo, HttpContext.RequestAborted));
    }

    // ==========================================
    // PRÓXIMOS VENCIMIENTOS
    // ==========================================

    [HttpGet("vencimientos")]
    public Task<IActionResult> ObtenerVencimientos([FromQuery] int dias = 7)
    {
        return EjecutarAsync(id => _service.ObtenerVencimientosAsync(id, dias, HttpContext.RequestAborted));
    }

    // ==========================================
    // GESTIÓN MENSUAL DE PACIENTES
    // ==========================================

    [HttpGet("pacientes")]
    public Task<IActionResult> ObtenerPacientes(
        [FromQuery] DateOnly? periodo = null,
        [FromQuery] string? buscar = null,
        [FromQuery] bool? activo = null,
        [FromQuery] string? estado = null
    )
    {
        return EjecutarAsync(id =>
            _service.ObtenerPacientesMensualAsync(id, periodo, buscar, activo, estado, HttpContext.RequestAborted)
        );
    }

    // ==========================================
    // GENERACIÓN MASIVA
    // ==========================================

    [HttpPost("cuotas/generar")]
    public Task<IActionResult> GenerarCuotas([FromBody] GenerarCuotasMasivasDto dto)
    {
        return EjecutarAsync(id => _cuotas.GenerarMasivasAsync(id, dto));
    }

    // ==========================================
    // RESPUESTAS Y AUTENTICACIÓN
    // ==========================================

    private async Task<IActionResult> EjecutarAsync<T>(Func<int, Task<ResultadoPago<T>>> operacion)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) || id <= 0)
        {
            return Unauthorized(new { error = "No se pudo identificar al usuario autenticado." });
        }

        var resultado = await operacion(id);

        if (resultado.Exitoso)
        {
            return Ok(resultado.Datos);
        }

        return resultado.TipoError switch
        {
            TipoErrorPago.Validacion => BadRequest(new { error = resultado.Error }),

            TipoErrorPago.NoEncontrado => NotFound(new { error = resultado.Error }),

            _ => StatusCode(
                StatusCodes.Status500InternalServerError,
                new { error = "Ocurrió un error al procesar la consulta." }
            ),
        };
    }
}
