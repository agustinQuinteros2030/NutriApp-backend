using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using NutriApi.Controllers;
using NutriApi.Services.MiPerfil;
using NutriApi.Services.Turnos;
using NutriApi.Services.Notificaciones;
using NutriApi.Tests.Infraestructura;
using Xunit;

namespace NutriApi.Tests.Integracion;

public class CancelacionPacientesTurnosTests
{
    [Theory]
    [InlineData("pacientes", 200)]
    [InlineData("paciente", 404)]
    [InlineData("agenda", 200)]
    [InlineData("turnosPaciente", 404)]
    [InlineData("detalle", 404)]
    [InlineData("propios", 404)]
    [InlineData("proximo", 404)]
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
        // Las lecturas de pacientes solo utilizan el contexto de datos.
        var pacientes = new PacientesController(new PacienteService(db, null!, null!, null!))
        {
            ControllerContext = contexto
        };
        var turnos = new TurnosController(
            new TurnoService(db, new NotificacionService(db), NullLogger<TurnoService>.Instance)
        ) { ControllerContext = contexto };

        Task<IActionResult> Consultar() => consulta switch
        {
            "pacientes" => pacientes.ObtenerTodos(null),
            "paciente" => pacientes.ObtenerPorId(456),
            "agenda" => turnos.ObtenerProximosNutricionista(),
            "turnosPaciente" => turnos.ObtenerPaciente(456),
            "detalle" => turnos.ObtenerDetalle(456, 789),
            "propios" => turnos.ObtenerMisTurnos(),
            "proximo" => turnos.ObtenerProximoTurno(),
            _ => throw new ArgumentOutOfRangeException(nameof(consulta))
        };

        var resultado = Assert.IsAssignableFrom<ObjectResult>(await Consultar());
        Assert.Equal(estado, resultado.StatusCode);
        cancelacion.Cancel();
        var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(Consultar);
        Assert.Equal(cancelacion.Token, error.CancellationToken);
    }
}
