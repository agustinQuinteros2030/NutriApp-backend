using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NutriApi.DTOs.Pagos;
using NutriApi.Services.Pagos;

namespace NutriApi.Controllers;

[ApiController]
[Route("api/pacientes/{pacienteId:int}/cuotas")]
[Authorize(Roles = "Nutricionista")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class CuotasPacientesController : ControllerBase
{
    private readonly ICuotaPacienteService _cuotaService;

    public CuotasPacientesController(ICuotaPacienteService cuotaService)
    {
        _cuotaService = cuotaService;
    }

    // ==========================================
    // CREAR CUOTA
    // ==========================================

    [HttpPost]
    public Task<IActionResult> Crear(int pacienteId, [FromBody] GuardarCuotaPacienteDto dto)
    {
        return EjecutarAsync(nutricionistaId =>
            _cuotaService.CrearAsync(nutricionistaId, pacienteId, dto)
        );
    }

    // ==========================================
    // LISTAR CUOTAS
    // ==========================================

    [HttpGet]
    public Task<IActionResult> ObtenerTodas(
        int pacienteId,
        [FromQuery] PaginacionOpcional? paginacion = null
    )
    {
        return EjecutarAsync(nutricionistaId =>
            _cuotaService.ObtenerTodasAsync(nutricionistaId, pacienteId, HttpContext.RequestAborted, paginacion)
        );
    }

    // ==========================================
    // DETALLE
    // ==========================================

    [HttpGet("{cuotaId:int}")]
    public Task<IActionResult> ObtenerPorId(int pacienteId, int cuotaId)
    {
        return EjecutarAsync(nutricionistaId =>
            _cuotaService.ObtenerPorIdAsync(nutricionistaId, pacienteId, cuotaId, HttpContext.RequestAborted)
        );
    }

    // ==========================================
    // EDITAR CUOTA
    // ==========================================

    [HttpPut("{cuotaId:int}")]
    public Task<IActionResult> Editar(
        int pacienteId,
        int cuotaId,
        [FromBody] GuardarCuotaPacienteDto dto
    )
    {
        return EjecutarAsync(nutricionistaId =>
            _cuotaService.EditarAsync(nutricionistaId, pacienteId, cuotaId, dto)
        );
    }

    // ==========================================
    // ANULAR CUOTA
    // ==========================================

    [HttpPatch("{cuotaId:int}/anular")]
    public Task<IActionResult> Anular(int pacienteId, int cuotaId)
    {
        return EjecutarAsync(nutricionistaId =>
            _cuotaService.AnularAsync(nutricionistaId, pacienteId, cuotaId)
        );
    }

    // ==========================================
    // REGISTRAR PAGO
    // ==========================================

    [HttpPost("{cuotaId:int}/pagos")]
    public Task<IActionResult> RegistrarPago(
        int pacienteId,
        int cuotaId,
        [FromBody] RegistrarPagoCuotaDto dto
    )
    {
        return EjecutarAsync(nutricionistaId =>
            _cuotaService.RegistrarPagoAsync(nutricionistaId, pacienteId, cuotaId, dto)
        );
    }

    // ==========================================
    // EJECUCIÓN COMPARTIDA
    // ==========================================

    private async Task<IActionResult> EjecutarAsync<T>(Func<int, Task<ResultadoPago<T>>> operacion)
    {
        var claim = User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (!int.TryParse(claim, out var nutricionistaId) || nutricionistaId <= 0)
        {
            return Unauthorized(new { error = "No se pudo identificar al usuario autenticado." });
        }

        var resultado = await operacion(nutricionistaId);

        return ConvertirResultado(resultado);
    }

    private IActionResult ConvertirResultado<T>(ResultadoPago<T> resultado)
    {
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
                new { error = "Ocurrió un error al procesar la operación." }
            ),
        };
    }
}
