using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.RateLimiting;
using NutriApi.DTOs.SeguimientoSemanal;
using NutriApi.Services.SeguimientoIA;

namespace NutriApi.Controllers;

[ApiController]
[Route("api/pacientes/{pacienteId:int}/seguimiento/ia")]
[Authorize(Roles = Roles.Nutricionista)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class SeguimientoIAController(IAnalisisSeguimientoIAService servicio, IHistorialSeguimientoIAService historial) : ControllerBase
{
    [HttpPost("analizar-semana")]
    [EnableRateLimiting("IAAnalisisSemanal")]
    [RequestSizeLimit(1024)]
    public async Task<IActionResult> AnalizarSemana(int pacienteId,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] AnalizarSemanaSeguimientoIADto? dto, CancellationToken token)
    {
        if (!ObtenerNutricionista(out var nutricionistaId))
        {
            return Unauthorized();
        }

        var resultado = await servicio.AnalizarAsync(nutricionistaId, pacienteId, dto?.Fecha, token);
        return Responder(resultado.Estado, resultado.Informe);
    }

    [HttpGet("informes")]
    public async Task<IActionResult> ListarInformes(int pacienteId, [FromQuery] DateOnly? desde, [FromQuery] DateOnly? hasta,
        CancellationToken token, [FromQuery] int pagina = 1, [FromQuery] int tamanoPagina = 20)
    {
        if (!ObtenerNutricionista(out var nutricionistaId))
        {
            return Unauthorized();
        }

        var resultado = await historial.ListarAsync(nutricionistaId, pacienteId, desde, hasta, pagina, tamanoPagina, token);
        return Responder(resultado.Estado, resultado.Datos);
    }

    [HttpGet("informes/{informeId:guid}")]
    public async Task<IActionResult> ObtenerInforme(int pacienteId, Guid informeId, CancellationToken token)
    {
        if (!ObtenerNutricionista(out var nutricionistaId))
        {
            return Unauthorized();
        }

        var resultado = await historial.ObtenerAsync(nutricionistaId, pacienteId, informeId, token);
        return Responder(resultado.Estado, resultado.Informe);
    }

    [HttpGet("~/api/seguimiento/ia/consumo")]
    public async Task<IActionResult> ObtenerConsumo(CancellationToken token)
    {
        if (!ObtenerNutricionista(out var nutricionistaId))
        {
            return Unauthorized();
        }

        var resultado = await historial.ObtenerConsumoAsync(nutricionistaId, token);
        return Responder(resultado.Estado, resultado.Datos);
    }

    private bool ObtenerNutricionista(out int nutricionistaId) =>
        int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out nutricionistaId) && nutricionistaId > 0;

    private IActionResult Responder(EstadoAnalisisSeguimientoIA estado, object? datos)
    {
        if (datos is not null && estado == EstadoAnalisisSeguimientoIA.Exito)
        {
            return Ok(datos);
        }

        var (status, mensaje) = estado switch
        {
            EstadoAnalisisSeguimientoIA.FechaInvalida => (400, "Indicá una fecha válida para analizar y comparar la semana."),
            EstadoAnalisisSeguimientoIA.PacienteNoEncontrado => (404, "Paciente no encontrado."),
            EstadoAnalisisSeguimientoIA.SinDatos => (422, "La semana analizada no tiene registros utilizables de seguimiento."),
            EstadoAnalisisSeguimientoIA.ContextoDemasiadoGrande => (422, "El contexto semanal supera el límite permitido."),
            EstadoAnalisisSeguimientoIA.SolicitudRepetida => (409, "Ya se solicitó un informe para este paciente y semana. Esperá antes de volver a solicitarlo."),
            EstadoAnalisisSeguimientoIA.ResultadoIncierto => (409, "No se pudo confirmar el resultado de un intento anterior. Esta versión queda protegida contra envíos duplicados."),
            EstadoAnalisisSeguimientoIA.LimiteAlcanzado => (429, "Se alcanzó el límite de análisis. Intentá más tarde."),
            EstadoAnalisisSeguimientoIA.RespuestaInvalida => (502, "El proveedor devolvió un informe que no se pudo validar."),
            EstadoAnalisisSeguimientoIA.Deshabilitado => (503, "El análisis semanal con IA está deshabilitado."),
            EstadoAnalisisSeguimientoIA.ProveedorNoDisponible => (503, "El servicio de análisis semanal no está disponible."),
            EstadoAnalisisSeguimientoIA.Timeout => (504, "El servicio de análisis semanal superó el tiempo de espera."),
            EstadoAnalisisSeguimientoIA.PersistenciaNoDisponible => (503, "El almacenamiento de informes y cuotas no está disponible."),
            EstadoAnalisisSeguimientoIA.FiltrosInvalidos => (400, "Revisá el rango de fechas y los parámetros de paginación."),
            EstadoAnalisisSeguimientoIA.InformeNoEncontrado => (404, "Informe no encontrado."),
            _ => (500, "No se pudo generar el informe semanal.")
        };
        return StatusCode(status, new { codigo = estado.ToString(), mensaje });
    }
}
