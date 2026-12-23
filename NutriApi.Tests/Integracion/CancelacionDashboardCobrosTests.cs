using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using NutriApi.Controllers;
using NutriApi.Services.Dashboard;
using NutriApi.Services.Pagos;
using NutriApi.Tests.Infraestructura;
using Xunit;

namespace NutriApi.Tests.Integracion;

public class CancelacionDashboardCobrosTests
{
    [Theory]
    [InlineData("dashboard", 200)]
    [InlineData("cobros", 200)]
    [InlineData("deudores", 200)]
    [InlineData("vencimientos", 200)]
    [InlineData("mensual", 200)]
    [InlineData("cuotas", 404)]
    [InlineData("cuota", 404)]
    [InlineData("pagos", 404)]
    [InlineData("estado", 404)]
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
        var servicioCuotas = new CuotaPacienteService(db);
        var dashboard = new DashboardNutricionistaController(new DashboardNutricionistaService(db))
        {
            ControllerContext = contexto
        };
        var cobros = new GestionCobrosController(new GestionCobrosService(db), servicioCuotas)
        {
            ControllerContext = contexto
        };
        var cuotas = new CuotasPacientesController(servicioCuotas) { ControllerContext = contexto };
        var pagos = new PagosController(new PagoPacienteService(db)) { ControllerContext = contexto };

        Task<IActionResult> Consultar() => consulta switch
        {
            "dashboard" => dashboard.Obtener(),
            "cobros" => cobros.ObtenerDashboard(),
            "deudores" => cobros.ObtenerDeudores(),
            "vencimientos" => cobros.ObtenerVencimientos(),
            "mensual" => cobros.ObtenerPacientes(),
            "cuotas" => cuotas.ObtenerTodas(456),
            "cuota" => cuotas.ObtenerPorId(456, 789),
            "pagos" => pagos.ObtenerTodos(456),
            "estado" => pagos.ObtenerEstado(456),
            _ => throw new ArgumentOutOfRangeException(nameof(consulta))
        };

        var resultado = Assert.IsAssignableFrom<ObjectResult>(await Consultar());
        Assert.Equal(estado, resultado.StatusCode);
        cancelacion.Cancel();
        var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(Consultar);
        Assert.Equal(cancelacion.Token, error.CancellationToken);
    }
}
