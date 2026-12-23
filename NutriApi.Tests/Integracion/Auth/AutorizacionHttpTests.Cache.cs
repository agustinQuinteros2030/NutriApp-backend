using System.Net;
using System.Reflection;
using Microsoft.AspNetCore.Mvc;
using NutriApi.Controllers;
using NutriApi.Tests.Infraestructura;

namespace NutriApi.Tests.Integracion.Auth;

public partial class AutorizacionHttpTests
{
    [Theory]
    [InlineData(typeof(AlimentosController))]
    [InlineData(typeof(AplicarSustitucionController))]
    [InlineData(typeof(CalendarioController))]
    [InlineData(typeof(CatalogoInicialController))]
    [InlineData(typeof(CategoriasAlimentosController))]
    [InlineData(typeof(DashboardNutricionistaController))]
    [InlineData(typeof(EquivalenciasController))]
    [InlineData(typeof(GestionCobrosController))]
    [InlineData(typeof(PacientesController))]
    [InlineData(typeof(SustitucionesNutricionalesController))]
    [InlineData(typeof(TurnosController))]
    [InlineData(typeof(UsuariosController))]
    public void CacheSensible_ControladoresImpidenAlmacenamiento(Type controlador)
    {
        var politica = controlador.GetCustomAttribute<ResponseCacheAttribute>();
        Assert.NotNull(politica);
        Assert.True(politica.NoStore);
        Assert.Equal(ResponseCacheLocation.None, politica.Location);
    }

    [Fact]
    public async Task CacheSensible_ProtegeRespuestasDeAmbosRolesYErroresDePropiedad()
    {
        await using var factory = new ApiPruebasFactory();
        var e = await CrearEscenarioAsync(factory);
        using var profesional = CrearCliente(factory, e.TokenNutricionista);
        using var paciente = CrearCliente(factory, e.TokenPaciente);

        await Verificar(profesional, "/api/pacientes");
        await Verificar(profesional, "/api/nutricionista/cobros/deudores");
        await Verificar(profesional, "/api/nutricionista/turnos/proximos");
        await Verificar(paciente, "/api/paciente/mis-turnos");
        await Verificar(profesional, $"/api/pacientes/{e.PacienteAjenoId}", HttpStatusCode.NotFound);

        static async Task Verificar(HttpClient cliente, string ruta, HttpStatusCode estado = HttpStatusCode.OK)
        {
            using var respuesta = await cliente.GetAsync(ruta);
            Assert.Equal(estado, respuesta.StatusCode);
            Assert.True(respuesta.Headers.CacheControl?.NoStore);
            Assert.True(respuesta.Headers.CacheControl?.NoCache);
        }
    }
}
