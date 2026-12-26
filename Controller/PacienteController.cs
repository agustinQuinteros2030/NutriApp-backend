using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;


using NutriApi.DTOs.Pacientes;
using NutriApi.Services.Pacientes;

using System.Security.Claims;

namespace NutriApi.Controllers;


[ApiController]
[Route("api/pacientes")]
[Authorize(Roles = Roles.Nutricionista)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class PacientesController : ControllerBase
{
    private readonly IPacienteService _pacienteService;


    public PacientesController(
        IPacienteService pacienteService)
    {
        _pacienteService = pacienteService;
    }


    // ========================================
    // CREAR
    // ========================================

    [HttpPost]
    public async Task<IActionResult> Crear(
        CrearPacienteDto dto)
    {
        var nutricionistaId =
            ObtenerUsuarioIdActual();


        var resultado =
            await _pacienteService
                .CrearAsync(
                    nutricionistaId,
                    dto
                );


        return ConvertirResultado(resultado);
    }


    // ========================================
    // LISTAR / BUSCAR
    // ========================================

    [HttpGet]
    public async Task<IActionResult> ObtenerTodos(
        [FromQuery] string? buscar,
        [FromQuery] PaginacionOpcional? paginacion = null
    )
    {
        var nutricionistaId =
            ObtenerUsuarioIdActual();


        var pacientes =
            await _pacienteService
                .ObtenerTodosAsync(
                    nutricionistaId,
                    buscar,
                    HttpContext.RequestAborted, paginacion
                );


        return Ok(pacientes);
    }


    // ========================================
    // DETALLE
    // ========================================

    [HttpGet("{id:int}")]
    public async Task<IActionResult> ObtenerPorId(
        int id)
    {
        var resultado =
            await _pacienteService
                .ObtenerPorIdAsync(
                    ObtenerUsuarioIdActual(),
                    id,
                    HttpContext.RequestAborted
                );


        return ConvertirResultado(resultado);
    }


    // ========================================
    // EDITAR
    // ========================================

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Editar(
        int id,
        EditarPacienteDto dto)
    {
        var resultado =
            await _pacienteService
                .EditarAsync(
                    ObtenerUsuarioIdActual(),
                    id,
                    dto
                );


        return ConvertirResultado(resultado);
    }


    // ========================================
    // ACTIVAR
    // ========================================

    [HttpPatch("{id:int}/activar")]
    public async Task<IActionResult> Activar(
        int id)
    {
        var resultado =
            await _pacienteService
                .CambiarEstadoAsync(
                    ObtenerUsuarioIdActual(),
                    id,
                    true
                );


        return ConvertirResultado(resultado);
    }


    // ========================================
    // DESACTIVAR
    // ========================================

    [HttpGet("{id:int}/impacto-desactivacion")]
    public async Task<IActionResult> ObtenerImpactoDesactivacion(int id)
    {
        var resultado = await _pacienteService.ObtenerImpactoDesactivacionAsync(
            ObtenerUsuarioIdActual(), id, HttpContext.RequestAborted);
        return ConvertirResultado(resultado);
    }

    [HttpPatch("{id:int}/desactivar")]
    public async Task<IActionResult> Desactivar(
        int id,
        [FromBody(EmptyBodyBehavior = Microsoft.AspNetCore.Mvc.ModelBinding.EmptyBodyBehavior.Allow)]
        DesactivarPacienteDto? dto = null)
    {
        var resultado =
            await _pacienteService
                .CambiarEstadoAsync(
                    ObtenerUsuarioIdActual(),
                    id,
                    false,
                    dto?.CancelarTurnosFuturos ?? false
                );


        return ConvertirResultado(resultado);
    }


    // ========================================
    // OBTENER ID DESDE JWT
    // ========================================

    private int ObtenerUsuarioIdActual()
    {
        var claim =
            User.FindFirstValue(
                ClaimTypes.NameIdentifier
            );


        if (!int.TryParse(claim, out var id))
        {
            throw new UnauthorizedAccessException(
                "Usuario no válido."
            );
        }


        return id;
    }


    private IActionResult ConvertirResultado<T>(
        ResultadoPaciente<T> resultado)
    {
        if (resultado.Exitoso)
        {
            return Ok(resultado.Datos);
        }


        return resultado.TipoError switch
        {
            TipoErrorPaciente.Conflicto => Conflict(new { mensaje = resultado.Error }),
            TipoErrorPaciente.Validacion =>
                BadRequest(new
                {
                    mensaje = resultado.Error
                }),

            TipoErrorPaciente.NoEncontrado =>
                NotFound(new
                {
                    mensaje = resultado.Error
                }),

            _ =>
                StatusCode(
                    StatusCodes
                        .Status500InternalServerError,

                    new
                    {
                        mensaje =
                            "Ocurrió un error interno."
                    }
                )
        };
    }
}
