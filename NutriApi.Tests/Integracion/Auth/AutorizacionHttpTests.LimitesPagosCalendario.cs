using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using NutriApi.Tests.Infraestructura;

namespace NutriApi.Tests.Integracion.Auth;

public partial class AutorizacionHttpTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1000000000000L)]
    public async Task LimitesPagosCalendario_AltaYEdicionComunicanAmbosLimites(long monto)
    {
        await using var factory = new ApiPruebasFactory();
        var e = await CrearEscenarioAsync(factory);
        using var cliente = CrearCliente(factory, e.TokenNutricionista);
        var ruta = $"/api/pacientes/{e.PacienteId}/pagos";
        var dto = new { monto, fechaPago = "2025-01-01", proximoVencimiento = "2025-02-01" };
        using var alta = await cliente.PostAsJsonAsync(ruta, dto);
        using var edicion = await cliente.PutAsJsonAsync($"{ruta}/1", dto);
        foreach (var respuesta in new[] { alta, edicion })
        {
            Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
            var cuerpo = await respuesta.Content.ReadFromJsonAsync<JsonElement>();
            var mensaje = cuerpo.GetProperty("errors").GetProperty("Monto")[0].GetString();
            Assert.Contains("mínimo es 0,01", mensaje);
            Assert.Contains("máximo es 999.999.999.999", mensaje);
        }
    }

    [Theory]
    [InlineData("2024-01-01", HttpStatusCode.OK)]
    [InlineData("2024-12-31", HttpStatusCode.OK)]
    [InlineData("2025-01-01", HttpStatusCode.BadRequest)]
    public async Task LimitesPagosCalendario_CuentaAmbosExtremos(string hasta, HttpStatusCode estado)
    {
        await using var factory = new ApiPruebasFactory();
        var e = await CrearEscenarioAsync(factory);
        using var cliente = CrearCliente(factory, e.TokenNutricionista);
        using var respuesta = await cliente.GetAsync($"/api/nutricionista/calendario?desde=2024-01-01&hasta={hasta}");
        Assert.Equal(estado, respuesta.StatusCode);
        if (estado == HttpStatusCode.BadRequest)
        {
            var cuerpo = await respuesta.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Contains("366 días", cuerpo.GetProperty("error").GetString());
            Assert.Equal(cuerpo.GetProperty("error").GetString(), cuerpo.GetProperty("mensaje").GetString());
        }
    }
}
