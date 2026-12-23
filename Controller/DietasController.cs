using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NutriApi.Calculos;
using NutriApi.DTOs.Dietas;
using NutriApi.Services.Dietas;

namespace NutriApi.Controllers;

[ApiController]
[Route("api/pacientes/{pacienteId:int}/dietas")]
[Authorize(Roles = "Nutricionista")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class DietasController : ControllerBase
{
    private readonly IDietaService _dietaService;

    public DietasController(IDietaService dietaService)
    {
        _dietaService = dietaService;
    }

    // ==========================================
    // CREAR
    // ==========================================

    [HttpPost]
    public async Task<IActionResult> Crear(int pacienteId, [FromBody] CrearDietaDto dto)
    {
        var nutricionistaId = ObtenerUsuarioIdActual();

        var resultado = await _dietaService.CrearAsync(nutricionistaId, pacienteId, dto);

        return ConvertirResultado(resultado);
    }

    // ==========================================
    // LISTAR
    // ==========================================

    [HttpGet]
    public async Task<IActionResult> ObtenerTodas(int pacienteId)
    {
        var nutricionistaId = ObtenerUsuarioIdActual();

        var resultado = await _dietaService.ObtenerTodasAsync(nutricionistaId, pacienteId);

        return ConvertirResultado(resultado);
    }

    // ==========================================
    // DETALLE
    // ==========================================

    [HttpGet("{dietaId:int}")]
    public async Task<IActionResult> ObtenerPorId(int pacienteId, int dietaId)
    {
        var nutricionistaId = ObtenerUsuarioIdActual();

        var resultado = await _dietaService.ObtenerPorIdAsync(nutricionistaId, pacienteId, dietaId);

        return ConvertirResultado(resultado);
    }

    [HttpGet("{dietaId:int}/editor")]
    [ProducesResponseType<DietaEditorDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ObtenerEditor(
        int pacienteId,
        int dietaId,
        CancellationToken cancellationToken
    )
    {
        var resultado = await _dietaService.ObtenerEditorAsync(
            ObtenerUsuarioIdActual(), pacienteId, dietaId, cancellationToken
        );

        if (resultado.Datos is not null)
        {
            Response.Headers.ETag = resultado.Datos.ETag;
        }

        return ConvertirResultado(resultado);
    }

    [HttpPost("editor")]
    [RequestSizeLimit(1048576)]
    [ProducesResponseType<DietaEditorDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> CrearDesdeEditor(
        int pacienteId, [FromBody] GuardarDietaEditorDto dto, CancellationToken cancellationToken
    )
    {
        var resultado = await _dietaService.GuardarEditorAsync(
            ObtenerUsuarioIdActual(), pacienteId, null, dto, null, cancellationToken
        );
        if (resultado.Datos is not { } datos)
        {
            return ConvertirEdicion(resultado);
        }

        Response.Headers.ETag = datos.ETag;
        return CreatedAtAction(nameof(ObtenerEditor), new { pacienteId, dietaId = datos.Dieta.Id }, datos);
    }

    [HttpPut("{dietaId:int}/editor")]
    [RequestSizeLimit(1048576)]
    [ProducesResponseType<DietaEditorDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GuardarEditor(
        int pacienteId, int dietaId, [FromBody] GuardarDietaEditorDto dto, CancellationToken cancellationToken
    )
    {
        var revision = Request.Headers.IfMatch.ToString();
        if (string.IsNullOrWhiteSpace(revision))
        {
            return StatusCode(StatusCodes.Status428PreconditionRequired, new
            {
                errores = new[]
                {
                    new ErrorDietaEditorDto("RevisionRequerida", "If-Match", "Enviá el ETag de la dieta que estás editando.")
                }
            });
        }

        var resultado = await _dietaService.GuardarEditorAsync(
            ObtenerUsuarioIdActual(), pacienteId, dietaId, dto, revision.Trim(), cancellationToken
        );
        if (resultado.Datos is { } datos)
        {
            Response.Headers.ETag = datos.ETag;
        }

        return ConvertirEdicion(resultado);
    }

    [HttpPost("editor/previsualizar")]
    [HttpPost("{dietaId:int}/editor/previsualizar")]
    [RequestSizeLimit(1048576)]
    [ProducesResponseType<PrevisualizacionDietaEditorDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> PrevisualizarEditor(
        int pacienteId, [FromRoute] int? dietaId, [FromBody] GuardarDietaEditorDto dto,
        CancellationToken cancellationToken
    )
    {
        var resultado = await _dietaService.PrevisualizarEditorAsync(
            ObtenerUsuarioIdActual(), pacienteId, dietaId, dto, cancellationToken
        );
        return ConvertirEdicion(resultado);
    }

    private IActionResult ConvertirEdicion<T>(ResultadoEdicionDieta<T> resultado) where T : class
    {
        if (resultado.Datos is not null)
        {
            return Ok(resultado.Datos);
        }

        var estado = resultado.TipoError switch
        {
            TipoErrorDieta.Validacion => StatusCodes.Status400BadRequest,
            TipoErrorDieta.NoEncontrado => StatusCodes.Status404NotFound,
            TipoErrorDieta.Conflicto => StatusCodes.Status409Conflict,
            TipoErrorDieta.PrecondicionFallida => StatusCodes.Status412PreconditionFailed,
            TipoErrorDieta.GuardadoIncierto => StatusCodes.Status503ServiceUnavailable,
            _ => StatusCodes.Status500InternalServerError
        };
        return StatusCode(estado, new
        {
            errores = resultado.Errores,
            eliminacionesRequeridas = resultado.EliminacionesRequeridas
        });
    }

    // ==========================================
    // EDITAR
    // ==========================================

    [HttpPut("{dietaId:int}")]
    public async Task<IActionResult> Editar(
        int pacienteId,
        int dietaId,
        [FromBody] EditarDietaDto dto
    )
    {
        var nutricionistaId = ObtenerUsuarioIdActual();

        var resultado = await _dietaService.EditarAsync(nutricionistaId, pacienteId, dietaId, dto);

        return ConvertirResultado(resultado);
    }

    // ==========================================
    // DUPLICAR
    // ==========================================

    [HttpPost("{dietaId:int}/duplicar")]
    public async Task<IActionResult> Duplicar(int pacienteId, int dietaId)
    {
        var nutricionistaId = ObtenerUsuarioIdActual();

        var resultado = await _dietaService.DuplicarAsync(nutricionistaId, pacienteId, dietaId);

        return ConvertirResultado(resultado);
    }

    // ==========================================
    // COPIAR A OTRO PACIENTE
    // ==========================================

    [HttpPost("{dietaId:int}/copiar-a/{pacienteDestinoId:int}")]
    public async Task<IActionResult> CopiarAOtroPaciente(
        int pacienteId,
        int dietaId,
        int pacienteDestinoId
    )
    {
        var nutricionistaId = ObtenerUsuarioIdActual();

        var resultado = await _dietaService.CopiarAOtroPacienteAsync(
            nutricionistaId,
            pacienteId,
            dietaId,
            pacienteDestinoId
        );

        return ConvertirResultado(resultado);
    }

    // ==========================================
    // ACTIVAR AHORA
    // ==========================================

    [HttpPatch("{dietaId:int}/activar")]
    public async Task<IActionResult> Activar(int pacienteId, int dietaId)
    {
        var nutricionistaId = ObtenerUsuarioIdActual();

        var resultado = await _dietaService.ActivarAsync(nutricionistaId, pacienteId, dietaId);

        return ConvertirResultado(resultado);
    }

    // ==========================================
    // PROGRAMAR ACTIVACIÓN
    // ==========================================

    [HttpPut("{dietaId:int}/programar-activacion")]
    public async Task<IActionResult> ProgramarActivacion(
        int pacienteId,
        int dietaId,
        [FromBody] ProgramarActivacionDietaDto dto
    )
    {
        var nutricionistaId = ObtenerUsuarioIdActual();

        var resultado = await _dietaService.ProgramarActivacionAsync(
            nutricionistaId,
            pacienteId,
            dietaId,
            dto
        );

        return ConvertirResultado(resultado);
    }

    // ==========================================
    // CANCELAR ACTIVACIÓN PROGRAMADA
    // ==========================================

    [HttpDelete("{dietaId:int}/programar-activacion")]
    public async Task<IActionResult> CancelarActivacionProgramada(int pacienteId, int dietaId)
    {
        var nutricionistaId = ObtenerUsuarioIdActual();

        var resultado = await _dietaService.CancelarActivacionProgramadaAsync(
            nutricionistaId,
            pacienteId,
            dietaId
        );

        return ConvertirResultado(resultado);
    }

    // ==========================================
    // ARCHIVAR
    // ==========================================

    [HttpPatch("{dietaId:int}/archivar")]
    public async Task<IActionResult> Archivar(int pacienteId, int dietaId)
    {
        var nutricionistaId = ObtenerUsuarioIdActual();

        var resultado = await _dietaService.ArchivarAsync(nutricionistaId, pacienteId, dietaId);

        return ConvertirResultado(resultado);
    }

    // ==========================================
    // ELIMINAR
    // ==========================================

    [HttpDelete("{dietaId:int}")]
    public async Task<IActionResult> Eliminar(int pacienteId, int dietaId)
    {
        var nutricionistaId = ObtenerUsuarioIdActual();

        var resultado = await _dietaService.EliminarAsync(nutricionistaId, pacienteId, dietaId);

        return ConvertirResultado(resultado);
    }

    // ==========================================
    // USUARIO ACTUAL
    // ==========================================

    private int ObtenerUsuarioIdActual()
    {
        var claim = User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (!int.TryParse(claim, out var usuarioId))
        {
            throw new UnauthorizedAccessException("No se pudo obtener el usuario autenticado.");
        }

        return usuarioId;
    }

    // ==========================================
    // CONVERTIR RESULTADO
    // ==========================================
    private IActionResult ConvertirResultado<T>(ResultadoDieta<T> resultado)
    {
        if (resultado.Exitoso)
        {
            return Ok(resultado.Datos);
        }

        return resultado.TipoError switch
        {
            TipoErrorDieta.Validacion => BadRequest(new { error = resultado.Error }),

            TipoErrorDieta.NoEncontrado => NotFound(new { error = resultado.Error }),

            TipoErrorDieta.Conflicto => Conflict(new { error = resultado.Error }),

            _ => StatusCode(
                StatusCodes.Status500InternalServerError,
                new { error = "Ocurrió un error interno." }
            ),
        };
    }

    [HttpPut("{dietaId:int}/objetivos-nutricionales")]
    public async Task<IActionResult> ActualizarObjetivosNutricionales(
        int pacienteId,
        int dietaId,
        [FromBody] ActualizarObjetivosNutricionalesDto dto
    )
    {
        var nutricionistaId = ObtenerUsuarioIdActual();

        var resultado = await _dietaService.ActualizarObjetivosNutricionalesAsync(
            nutricionistaId,
            pacienteId,
            dietaId,
            dto
        );

        return ConvertirResultado(resultado);
    }

    [HttpGet("{dietaId:int}/comidas/{comidaId:int}/sugerencias-ajuste-porciones")]
    public async Task<IActionResult> ObtenerSugerenciasAjustePorciones(
        int pacienteId,
        int dietaId,
        int comidaId
    )
    {
        var nutricionistaId = ObtenerUsuarioIdActual();

        var resultado = await _dietaService.ObtenerSugerenciasAjustePorcionesAsync(
            nutricionistaId,
            pacienteId,
            dietaId,
            comidaId
        );

        return ConvertirResultado(resultado);
    }

    [HttpGet("{dietaId:int}/balance-nutricional")]
    public async Task<IActionResult> ObtenerBalanceNutricionalDiario(int pacienteId, int dietaId)
    {
        var nutricionistaId = ObtenerUsuarioIdActual();

        var resultado = await _dietaService.ObtenerBalanceNutricionalDiarioAsync(
            nutricionistaId,
            pacienteId,
            dietaId
        );

        return ConvertirResultado(resultado);
    }

    [HttpGet("{dietaId:int}/comparacion-calorica-secciones")]
    public async Task<IActionResult> ObtenerComparacionCaloricaPorSeccion(
        int pacienteId,
        int dietaId
    )
    {
        var nutricionistaId = ObtenerUsuarioIdActual();

        var resultado = await _dietaService.ObtenerComparacionCaloricaPorSeccionAsync(
            nutricionistaId,
            pacienteId,
            dietaId
        );

        return ConvertirResultado(resultado);
    }

    [HttpGet("{dietaId:int}/distribucion-nutricional")]
    public async Task<IActionResult> ObtenerDistribucionNutricional(int pacienteId, int dietaId)
    {
        var nutricionistaId = ObtenerUsuarioIdActual();

        var resultado = await _dietaService.ObtenerDistribucionNutricionalAsync(
            nutricionistaId,
            pacienteId,
            dietaId
        );

        return ConvertirResultado(resultado);
    }

    [HttpGet("{dietaId:int}/comidas/{comidaId:int}/sugerencias-ajuste-porciones-v2")]
    public async Task<IActionResult> ObtenerSugerenciasAjustePorcionesV2(
        int pacienteId,
        int dietaId,
        int comidaId,
        [FromQuery] PrioridadAjusteNutricional prioridad = PrioridadAjusteNutricional.Equilibrado
    )
    {
        var nutricionistaId = ObtenerUsuarioIdActual();

        var resultado = await _dietaService.ObtenerSugerenciasAjustePorcionesV2Async(
            nutricionistaId,
            pacienteId,
            dietaId,
            comidaId,
            prioridad
        );

        return ConvertirResultado(resultado);
    }
}
