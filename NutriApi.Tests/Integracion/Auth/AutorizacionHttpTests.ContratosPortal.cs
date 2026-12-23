using System.Net;
using System.Text.Json;
using NutriApi.Tests.Infraestructura;

namespace NutriApi.Tests.Integracion.Auth;

public partial class AutorizacionHttpTests
{
    [Fact]
    public async Task ContratosPortal_ListadosMantienenArraysYPaginacionOpcional()
    {
        await using var factory = new ApiPruebasFactory();
        var e = await CrearEscenarioAsync(factory);
        using var profesional = CrearCliente(factory, e.TokenNutricionista);
        using var paciente = CrearCliente(factory, e.TokenPaciente);
        var raiz = $"/api/pacientes/{e.PacienteId}";
        foreach (var (cliente, ruta) in new[]
        {
            (profesional, "/api/pacientes"),
            (profesional, "/api/nutricionista/turnos/proximos"),
            (profesional, raiz + "/turnos"),
            (profesional, raiz + "/mensajes"),
            (profesional, raiz + "/cuotas"),
            (profesional, raiz + "/pagos"),
            (paciente, "/api/paciente/mis-turnos"),
            (paciente, "/api/paciente/mensajes"),
            (paciente, "/api/notificaciones")
        })
        {
            using var completa = await cliente.GetAsync(ruta);
            using var pagina = await cliente.GetAsync(ruta + "?pagina=1&tamanoPagina=1");
            Assert.Equal(HttpStatusCode.OK, completa.StatusCode);
            Assert.Equal(HttpStatusCode.OK, pagina.StatusCode);
            var lista = await LeerJsonAsync(completa);
            var parcial = await LeerJsonAsync(pagina);
            Assert.Equal(JsonValueKind.Array, lista.ValueKind);
            Assert.Equal(JsonValueKind.Array, parcial.ValueKind);
            Assert.Equal(Math.Min(1, lista.GetArrayLength()), parcial.GetArrayLength());
            if (parcial.GetArrayLength() > 0)
                Assert.Equal(lista[0].GetRawText(), parcial[0].GetRawText());
            using var invalida = await cliente.GetAsync(ruta + "?tamanoPagina=101");
            Assert.Equal(HttpStatusCode.BadRequest, invalida.StatusCode);
        }
    }

    [Fact]
    public async Task ContratosPortal_CorsExponeETagYAdmiteIfMatchParaElEditor()
    {
        await using var factory = new ApiPruebasFactory();
        var e = await CrearEscenarioAsync(factory);
        using var cliente = CrearCliente(factory, e.TokenNutricionista);
        const string origen = "https://thresh.test";
        cliente.DefaultRequestHeaders.Add("Origin", origen);
        var ruta = $"/api/pacientes/{e.PacienteId}/dietas/{e.DietaId}/editor";
        using var opciones = new HttpRequestMessage(HttpMethod.Options, ruta);
        opciones.Headers.Add("Access-Control-Request-Method", "PUT");
        opciones.Headers.Add("Access-Control-Request-Headers", "authorization,content-type,if-match");
        using var previo = await cliente.SendAsync(opciones);
        Assert.Equal(HttpStatusCode.NoContent, previo.StatusCode);
        Assert.Contains(origen, previo.Headers.GetValues("Access-Control-Allow-Origin"));
        Assert.Contains("if-match", string.Join(",", previo.Headers.GetValues("Access-Control-Allow-Headers")),
            StringComparison.OrdinalIgnoreCase);
        using var lectura = await cliente.GetAsync(ruta);
        Assert.Equal(HttpStatusCode.OK, lectura.StatusCode);
        Assert.NotNull(lectura.Headers.ETag);
        Assert.Contains("ETag", lectura.Headers.GetValues("Access-Control-Expose-Headers"));
    }
}
