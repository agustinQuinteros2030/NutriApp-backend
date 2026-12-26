using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using NutriApi.Tests.Infraestructura;

namespace NutriApi.Tests.Integracion.Auth;

public partial class AutorizacionHttpTests
{
    [Fact]
    public async Task ErroresApi_ValidaEnEspanolYRespetaMensajesPersonalizados()
    {
        await using var factory = new ApiPruebasFactory();
        var e = await CrearEscenarioAsync(factory);
        using var cliente = CrearCliente(factory, e.TokenNutricionista);
        using var alta = await cliente.PostAsJsonAsync("/api/alimentos", new { proteinas = -1 });
        Assert.Equal(HttpStatusCode.BadRequest, alta.StatusCode);
        var problema = await alta.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Revisá los datos de la solicitud.", problema.GetProperty("title").GetString());
        var errores = problema.GetProperty("errors");
        Assert.Equal("Completá este campo obligatorio.", errores.GetProperty("Nombre")[0].GetString());
        Assert.Equal("Seleccioná una opción válida.", errores.GetProperty("CategoriaAlimentoId")[0].GetString());
        Assert.Equal("La cantidad base debe estar entre 0,01 y 999999.", errores.GetProperty("CantidadBase")[0].GetString());
        Assert.Contains("entre 0 y 999999", errores.GetProperty("Proteinas")[0].GetString());

        using var largo = await cliente.PostAsJsonAsync("/api/alimentos", new { nombre = new string('a', 151) });
        var detalle = await largo.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Usá hasta 150 caracteres.", detalle.GetProperty("errors").GetProperty("Nombre")[0].GetString());
    }

    [Fact]
    public async Task ErroresApi_CorreoYJsonIncompletoTienenMensajesEnEspanol()
    {
        await using var factory = new ApiPruebasFactory();
        var e = await CrearEscenarioAsync(factory);
        using var cliente = CrearCliente(factory, e.TokenNutricionista);
        using var login = await cliente.PostAsJsonAsync("/api/auth/login", new { email = "invalido" });
        Assert.Equal(HttpStatusCode.BadRequest, login.StatusCode);
        var datos = await login.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Ingresá un correo electrónico válido.", datos.GetProperty("errors").GetProperty("Email")[0].GetString());

        using var contenido = new StringContent("{", System.Text.Encoding.UTF8, "application/json");
        using var alta = await cliente.PostAsync("/api/alimentos", contenido);
        Assert.Equal(HttpStatusCode.BadRequest, alta.StatusCode);
        var problema = await alta.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Enviá los datos en un formato JSON válido.", problema.GetProperty("errors").GetProperty("$")[0].GetString());
    }

    [Fact]
    public async Task ErroresApi_FormatoInvalidoNoExponeValoresNiTiposInternos()
    {
        await using var factory = new ApiPruebasFactory();
        var e = await CrearEscenarioAsync(factory);
        using var cliente = CrearCliente(factory, e.TokenNutricionista);
        using var consulta = await cliente.GetAsync("/api/nutricionista/calendario?desde=valorPrivado&hasta=2026-01-01");
        using var json = await cliente.PostAsJsonAsync($"/api/pacientes/{e.PacienteId}/dietas",
            new { nombre = "Plan", fechaInicio = "valorPrivado" });
        foreach (var (respuesta, clave) in new[] { (consulta, "desde"), (json, "$.fechaInicio") })
        {
            Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
            var problema = await respuesta.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Contains("AAAA-MM-DD", problema.GetProperty("errors").GetProperty(clave)[0].GetString());
            Assert.DoesNotContain("valorPrivado", problema.ToString());
            Assert.DoesNotContain("System.", problema.ToString());
        }
    }

    [Fact]
    public async Task ErroresApi_ConservaErrorMensajeYRespuestasExitosas()
    {
        await using var factory = new ApiPruebasFactory();
        var e = await CrearEscenarioAsync(factory);
        using var cliente = CrearCliente(factory, e.TokenNutricionista);
        using var calendario = await cliente.GetAsync("/api/nutricionista/calendario?desde=2026-03-02&hasta=2026-03-01");
        Assert.Equal(HttpStatusCode.BadRequest, calendario.StatusCode);
        var error = await calendario.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("SolicitudInvalida", error.GetProperty("codigo").GetString());
        Assert.Equal(error.GetProperty("error").GetString(), error.GetProperty("mensaje").GetString());

        using var alimentos = await cliente.GetAsync("/api/alimentos?grupoNutricionalId=0");
        Assert.Equal(HttpStatusCode.BadRequest, alimentos.StatusCode);
        var mensaje = await alimentos.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("SolicitudInvalida", mensaje.GetProperty("codigo").GetString());
        Assert.Contains("sinClasificar", mensaje.GetProperty("mensaje").GetString());

        var dieta = await cliente.GetFromJsonAsync<JsonElement>($"/api/pacientes/{e.PacienteId}/dietas/{e.DietaId}");
        Assert.False(dieta.TryGetProperty("codigo", out _));
        Assert.False(dieta.TryGetProperty("mensaje", out _));
    }

    [Fact]
    public async Task ErroresApi_MantieneValidacionAutomaticaYDetalleDelEditor()
    {
        await using var factory = new ApiPruebasFactory();
        var e = await CrearEscenarioAsync(factory);
        using var cliente = CrearCliente(factory, e.TokenNutricionista);
        using var alta = await cliente.PostAsJsonAsync("/api/alimentos", new { });
        Assert.Equal(HttpStatusCode.BadRequest, alta.StatusCode);
        Assert.Equal("application/problem+json", alta.Content.Headers.ContentType?.MediaType);
        var validacion = await alta.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(400, validacion.GetProperty("status").GetInt32());
        Assert.Equal("SolicitudInvalida", validacion.GetProperty("codigo").GetString());
        Assert.False(string.IsNullOrWhiteSpace(validacion.GetProperty("mensaje").GetString()));
        Assert.NotEmpty(validacion.GetProperty("errors").EnumerateObject());

        using var cambio = await cliente.PutAsJsonAsync(
            $"/api/pacientes/{e.PacienteId}/dietas/{e.DietaId}/editor", SolicitudEditor(1, 2));
        Assert.Equal(HttpStatusCode.PreconditionRequired, cambio.StatusCode);
        var respuesta = await cambio.Content.ReadFromJsonAsync<JsonElement>();
        var detalle = respuesta.GetProperty("errores")[0];
        Assert.Equal("If-Match", detalle.GetProperty("campo").GetString());
        Assert.Equal("RevisionRequerida", respuesta.GetProperty("codigo").GetString());
        Assert.Equal(detalle.GetProperty("mensaje").GetString(), respuesta.GetProperty("mensaje").GetString());
    }
}
