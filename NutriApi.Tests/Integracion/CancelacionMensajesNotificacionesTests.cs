using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using NutriApi.Controllers;
using NutriApi.Services.Mensajes;
using NutriApi.Services.Notificaciones;
using NutriApi.Tests.Infraestructura;
using Xunit;

namespace NutriApi.Tests.Integracion;

public class CancelacionMensajesNotificacionesTests
{
    [Theory]
    [InlineData("paciente", 404)]
    [InlineData("propios", 404)]
    [InlineData("detalle", 404)]
    [InlineData("notificaciones", 200)]
    [InlineData("resumen", 200)]
    public async Task LecturaRespetaCancelacionYConservaRespuestaSinDatos(string consulta, int estado)
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();
        await using var db = bd.CrearContexto();
        using var cancelacion = new CancellationTokenSource();
        var contexto = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(
                    [new Claim(ClaimTypes.NameIdentifier, "123")], "Test")),
                RequestAborted = cancelacion.Token
            }
        };
        var servicio = new NotificacionService(db);
        var notificaciones = new NotificacionesController(servicio) { ControllerContext = contexto };
        var mensajes = new MensajesPacienteController(
            new MensajePacienteService(db, servicio, NullLogger<MensajePacienteService>.Instance)
        ) { ControllerContext = contexto };

        Task<IActionResult> Consultar() => consulta switch
        {
            "paciente" => mensajes.ObtenerPaciente(456),
            "propios" => mensajes.ObtenerPropios(),
            "detalle" => mensajes.ObtenerDetalle(789),
            "notificaciones" => notificaciones.Obtener(),
            "resumen" => notificaciones.ObtenerResumen(),
            _ => throw new ArgumentOutOfRangeException(nameof(consulta))
        };

        var resultado = Assert.IsAssignableFrom<ObjectResult>(await Consultar());
        Assert.Equal(estado, resultado.StatusCode);
        cancelacion.Cancel();
        var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(Consultar);
        Assert.Equal(cancelacion.Token, error.CancellationToken);
    }
}
