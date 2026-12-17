using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NutriApi.DTOs.RegistroDiario;
using NutriApi.Services.RegistroDiario;

namespace NutriApi.Controllers;

[ApiController]
[Route("api")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class SeguimientoDiarioController(ISeguimientoDiarioService servicio, ComplementosSeguimientoService complementos) : ControllerBase
{
    [Authorize(Roles = Roles.Paciente)]
    [HttpPost("paciente/seguimiento-diario/hidratacion")]
    public Task<IActionResult> CrearConsumoAgua(CrearConsumoAguaDto dto, CancellationToken token) =>
        ConUsuario(id => complementos.CrearConsumoAsync(id, dto, token));

    [Authorize(Roles = Roles.Paciente)]
    [HttpPut("paciente/seguimiento-diario/hidratacion/{id:guid}")]
    public Task<IActionResult> CorregirConsumoAgua(Guid id, CorregirConsumoAguaDto dto, CancellationToken token) =>
        ConUsuario(pacienteId => complementos.CorregirConsumoAsync(pacienteId, id, dto, token));

    [Authorize(Roles = Roles.Paciente)]
    [HttpDelete("paciente/seguimiento-diario/hidratacion/{id:guid}")]
    public Task<IActionResult> EliminarConsumoAgua(Guid id, CancellationToken token) =>
        ConUsuario(pacienteId => complementos.EliminarConsumoAsync(pacienteId, id, token), sinContenido: true);

    [Authorize(Roles = Roles.Paciente)]
    [HttpPut("paciente/seguimiento-diario/hidratacion/consumo-cero")]
    public Task<IActionResult> DeclararConsumoCero(DeclararConsumoCeroDto dto, CancellationToken token) =>
        ConUsuario(id => complementos.DeclararConsumoCeroAsync(id, dto, token));

    [Authorize(Roles = Roles.Paciente)]
    [HttpGet("paciente/seguimiento-diario/hidratacion")]
    public Task<IActionResult> ObtenerHidratacionPropia([FromQuery] DateOnly? fecha, [FromQuery] DateOnly? desde,
        [FromQuery] DateOnly? hasta, CancellationToken token) =>
        ConUsuario(id => complementos.ObtenerHidratacionAsync(id, null, fecha, desde, hasta, token));

    [Authorize(Roles = Roles.Nutricionista)]
    [HttpGet("pacientes/{pacienteId:int}/seguimiento-diario/hidratacion")]
    public Task<IActionResult> ObtenerHidratacionPaciente(int pacienteId, [FromQuery] DateOnly? fecha, [FromQuery] DateOnly? desde,
        [FromQuery] DateOnly? hasta, CancellationToken token) =>
        ConUsuario(id => complementos.ObtenerHidratacionAsync(pacienteId, id, fecha, desde, hasta, token));

    [Authorize(Roles = Roles.Paciente)]
    [HttpPut("paciente/seguimiento-diario/suplementacion")]
    public Task<IActionResult> GuardarTomaSuplemento(GuardarTomaSuplementoDto dto, CancellationToken token) =>
        ConUsuario(id => complementos.GuardarTomaAsync(id, dto, token));

    [Authorize(Roles = Roles.Paciente)]
    [HttpGet("paciente/seguimiento-diario/suplementacion")]
    public Task<IActionResult> ObtenerSuplementacionPropia([FromQuery] DateOnly? fecha, [FromQuery] DateOnly? desde,
        [FromQuery] DateOnly? hasta, CancellationToken token) =>
        ConUsuario(id => complementos.ObtenerSuplementacionAsync(id, null, fecha, desde, hasta, token));

    [Authorize(Roles = Roles.Nutricionista)]
    [HttpGet("pacientes/{pacienteId:int}/seguimiento-diario/suplementacion")]
    public Task<IActionResult> ObtenerSuplementacionPaciente(int pacienteId, [FromQuery] DateOnly? fecha, [FromQuery] DateOnly? desde,
        [FromQuery] DateOnly? hasta, CancellationToken token) =>
        ConUsuario(id => complementos.ObtenerSuplementacionAsync(pacienteId, id, fecha, desde, hasta, token));

    [Authorize(Roles = Roles.Paciente)]
    [HttpPut("paciente/seguimiento-diario/bienestar")]
    public Task<IActionResult> GuardarBienestar(GuardarBienestarDiarioDto dto, CancellationToken token) =>
        ConUsuario(id => servicio.GuardarBienestarAsync(id, dto, token));

    [Authorize(Roles = Roles.Paciente)]
    [HttpGet("paciente/seguimiento-diario/bienestar")]
    public Task<IActionResult> ObtenerBienestarPropio(
        [FromQuery] DateOnly? desde, [FromQuery] DateOnly? hasta, CancellationToken token
    ) => ConUsuario(id => servicio.ObtenerBienestarAsync(id, null, desde, hasta, token));

    [Authorize(Roles = Roles.Paciente)]
    [HttpGet("paciente/seguimiento-diario/bienestar/resumen-semanal")]
    public Task<IActionResult> ObtenerResumenSemanalBienestarPropio([FromQuery] DateOnly? fecha, CancellationToken token) =>
        ConUsuario(id => servicio.ObtenerResumenSemanalBienestarAsync(id, null, fecha, token));

    [Authorize(Roles = Roles.Nutricionista)]
    [HttpGet("pacientes/{pacienteId:int}/seguimiento-diario/bienestar")]
    public Task<IActionResult> ObtenerBienestarPaciente(
        int pacienteId, [FromQuery] DateOnly? desde, [FromQuery] DateOnly? hasta, CancellationToken token
    ) => ConUsuario(id => servicio.ObtenerBienestarAsync(pacienteId, id, desde, hasta, token));

    [Authorize(Roles = Roles.Nutricionista)]
    [HttpGet("pacientes/{pacienteId:int}/seguimiento-diario/bienestar/resumen-semanal")]
    public Task<IActionResult> ObtenerResumenSemanalBienestarPaciente(
        int pacienteId, [FromQuery] DateOnly? fecha, CancellationToken token
    ) => ConUsuario(id => servicio.ObtenerResumenSemanalBienestarAsync(pacienteId, id, fecha, token));

    [Authorize(Roles = Roles.Paciente)]
    [HttpPut("paciente/seguimiento-diario/peso")]
    public Task<IActionResult> GuardarPeso(GuardarPesoDiarioDto dto, CancellationToken token) =>
        ConUsuario(id => servicio.GuardarPesoAsync(id, dto, token));

    [Authorize(Roles = Roles.Paciente)]
    [HttpPut("paciente/seguimiento-diario/pasos")]
    public Task<IActionResult> GuardarPasos(GuardarPasosDiariosDto dto, CancellationToken token) =>
        ConUsuario(id => servicio.GuardarPasosAsync(id, dto, token));

    [Authorize(Roles = Roles.Paciente)]
    [HttpGet("paciente/seguimiento-diario/peso")]
    public Task<IActionResult> ObtenerPesoPropio(
        [FromQuery] DateOnly? desde, [FromQuery] DateOnly? hasta, CancellationToken token
    ) => ConUsuario(id => servicio.ObtenerPesosAsync(id, null, desde, hasta, token));

    [Authorize(Roles = Roles.Paciente)]
    [HttpGet("paciente/seguimiento-diario/pasos")]
    public Task<IActionResult> ObtenerPasosPropios(
        [FromQuery] DateOnly? desde, [FromQuery] DateOnly? hasta, CancellationToken token
    ) => ConUsuario(id => servicio.ObtenerPasosAsync(id, null, desde, hasta, token));

    [Authorize(Roles = Roles.Paciente)]
    [HttpGet("paciente/seguimiento-diario/objetivos-pasos")]
    public Task<IActionResult> ObtenerObjetivosPasosPropios(
        [FromQuery] DateOnly? desde, [FromQuery] DateOnly? hasta, CancellationToken token
    ) => ConUsuario(id => servicio.ObtenerObjetivosPasosAsync(id, null, desde, hasta, token));

    [Authorize(Roles = Roles.Paciente)]
    [HttpGet("paciente/seguimiento-diario/recordatorios")]
    public Task<IActionResult> ObtenerRecordatorios(CancellationToken token) =>
        ConUsuario(id => servicio.ObtenerRecordatoriosAsync(id, token));

    [Authorize(Roles = Roles.Paciente)]
    [HttpGet("paciente/seguimiento-diario/resumen-semanal")]
    public Task<IActionResult> ObtenerResumenPropio([FromQuery] DateOnly? fecha, CancellationToken token) =>
        ConUsuario(id => servicio.ObtenerResumenAsync(id, null, fecha, token));

    [Authorize(Roles = Roles.Nutricionista)]
    [HttpGet("pacientes/{pacienteId:int}/seguimiento-diario/peso")]
    public Task<IActionResult> ObtenerPesoPaciente(
        int pacienteId, [FromQuery] DateOnly? desde, [FromQuery] DateOnly? hasta, CancellationToken token
    ) => ConUsuario(id => servicio.ObtenerPesosAsync(pacienteId, id, desde, hasta, token));

    [Authorize(Roles = Roles.Nutricionista)]
    [HttpGet("pacientes/{pacienteId:int}/seguimiento-diario/pasos")]
    public Task<IActionResult> ObtenerPasosPaciente(
        int pacienteId, [FromQuery] DateOnly? desde, [FromQuery] DateOnly? hasta, CancellationToken token
    ) => ConUsuario(id => servicio.ObtenerPasosAsync(pacienteId, id, desde, hasta, token));

    [Authorize(Roles = Roles.Nutricionista)]
    [HttpGet("pacientes/{pacienteId:int}/seguimiento-diario/objetivos-pasos")]
    public Task<IActionResult> ObtenerObjetivosPasosPaciente(
        int pacienteId, [FromQuery] DateOnly? desde, [FromQuery] DateOnly? hasta, CancellationToken token
    ) => ConUsuario(id => servicio.ObtenerObjetivosPasosAsync(pacienteId, id, desde, hasta, token));

    [Authorize(Roles = Roles.Nutricionista)]
    [HttpGet("pacientes/{pacienteId:int}/seguimiento-diario/resumen-semanal")]
    public Task<IActionResult> ObtenerResumenPaciente(
        int pacienteId, [FromQuery] DateOnly? fecha, CancellationToken token
    ) => ConUsuario(id => servicio.ObtenerResumenAsync(pacienteId, id, fecha, token));

    [Authorize(Roles = Roles.Nutricionista)]
    [HttpGet("pacientes/{pacienteId:int}/seguimiento-diario/configuracion")]
    public Task<IActionResult> ObtenerConfiguracion(int pacienteId, CancellationToken token) =>
        ConUsuario(id => servicio.ObtenerConfiguracionAsync(pacienteId, id, token));

    [Authorize(Roles = Roles.Nutricionista)]
    [HttpPut("pacientes/{pacienteId:int}/seguimiento-diario/configuracion")]
    public Task<IActionResult> GuardarConfiguracion(
        int pacienteId, ConfiguracionSeguimientoDiarioDto dto, CancellationToken token
    ) => ConUsuario(id => servicio.GuardarConfiguracionAsync(pacienteId, id, dto, token));

    private async Task<IActionResult> ConUsuario<T>(Func<int, Task<ResultadoRegistroDiario<T>>> operacion, bool sinContenido = false)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var usuarioId))
        {
            return Unauthorized();
        }

        var resultado = await operacion(usuarioId);
        if (resultado.Exitoso)
        {
            return sinContenido ? NoContent() : Ok(resultado.Datos);
        }

        return resultado.TipoError switch
            {
                TipoErrorRegistroDiario.NoEncontrado => NotFound(new { error = resultado.Error }),
                TipoErrorRegistroDiario.Validacion => BadRequest(new { error = resultado.Error }),
                TipoErrorRegistroDiario.Conflicto => Conflict(new { error = resultado.Error }),
                _ => StatusCode(500, new { error = "Ocurrió un error interno." })
            };
    }
}
