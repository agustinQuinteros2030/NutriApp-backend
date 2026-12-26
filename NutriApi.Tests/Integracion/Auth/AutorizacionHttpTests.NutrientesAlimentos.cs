using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NutriApi.DTOs.Alimentos;
using NutriApi.Tests.Infraestructura;
using NutriApp.Data;
using NutriApp.Enums;
using NutriApp.Models.Alimentos;

namespace NutriApi.Tests.Integracion.Auth;

public partial class AutorizacionHttpTests
{
    [Fact]
    public async Task NutrientesAlimentos_ConservaCeroYDesconocidoEnAltaEdicionYDieta()
    {
        await using var factory = new ApiPruebasFactory();
        var e = await CrearEscenarioAsync(factory);
        using var cliente = CrearCliente(factory, e.TokenNutricionista);
        using var alcance = factory.Services.CreateScope();
        var db = alcance.ServiceProvider.GetRequiredService<NutriAppDbContext>();
        var categoria = new CategoriaAlimento { Nombre = "Prueba", NutricionistaId = e.NutricionistaId };
        db.CategoriasAlimentos.Add(categoria);
        await db.SaveChangesAsync();
        var dto = new CrearAlimentoDto
        {
            CategoriaAlimentoId = categoria.Id, Nombre = "Prueba", CantidadBase = 100.25m,
            UnidadBase = UnidadMedida.Gramos, Calorias = 0, Proteinas = 0, Carbohidratos = 0, Grasas = 0
        };
        using var alta = await cliente.PostAsJsonAsync("/api/alimentos", dto);
        alta.EnsureSuccessStatusCode();
        var creado = (await alta.Content.ReadFromJsonAsync<AlimentoDetalleDto>())!;
        Assert.Equal(0m, creado.Calorias);
        Assert.Equal(0m, creado.Proteinas);
        Assert.Equal(0m, creado.Carbohidratos);
        Assert.Equal(0m, creado.Grasas);
        dto.Calorias = 12.340m;
        dto.Proteinas = null;
        using var cambio = await cliente.PutAsJsonAsync($"/api/alimentos/{creado.Id}", dto);
        cambio.EnsureSuccessStatusCode();
        var actual = await db.Alimentos.AsNoTracking().SingleAsync(a => a.Id == creado.Id);
        Assert.Null(actual.Proteinas);
        Assert.Equal(0m, actual.Grasas);
        var plan = await CrearDietaParaParidadAsync(cliente, e.PacienteId, SolicitudEditor(creado.Id, creado.Id));
        Assert.Equal(12.34m, plan.Dieta.Totales.Calorias);
        Assert.Null(plan.Dieta.Totales.Proteinas);
        Assert.Equal(0m, plan.Dieta.Totales.Carbohidratos);
        Assert.Equal(0m, plan.Dieta.Totales.Grasas);
    }

    [Theory]
    [InlineData("calorias")]
    [InlineData("proteinas")]
    [InlineData("carbohidratos")]
    [InlineData("grasas")]
    public async Task NutrientesAlimentos_RechazaNegativosExcesosYRedondeos(string campo)
    {
        await using var factory = new ApiPruebasFactory();
        var e = await CrearEscenarioAsync(factory);
        using var cliente = CrearCliente(factory, e.TokenNutricionista);
        var (id, _) = await CrearCatalogoEditorAsync(factory, e.NutricionistaId);
        using var alcance = factory.Services.CreateScope();
        var db = alcance.ServiceProvider.GetRequiredService<NutriAppDbContext>();
        var categoria = await db.Alimentos.Where(a => a.Id == id).Select(a => a.CategoriaAlimentoId).SingleAsync();
        foreach (var valor in new[] { -0.01m, 1000000m, 0.001m, 12.345m })
        {
            var dto = new Dictionary<string, object>
            {
                ["categoriaAlimentoId"] = categoria, ["nombre"] = "Valor inválido",
                ["cantidadBase"] = 1, ["unidadBase"] = 3, [campo] = valor
            };
            using var alta = await cliente.PostAsJsonAsync("/api/alimentos", dto);
            using var cambio = await cliente.PutAsJsonAsync($"/api/alimentos/{id}", dto);
            Assert.Equal(HttpStatusCode.BadRequest, alta.StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, cambio.StatusCode);
            if (valor is 0.001m or 12.345m)
                Assert.Contains("dos decimales", await cambio.Content.ReadAsStringAsync());
        }
        Assert.False(await db.Alimentos.AnyAsync(a => a.Nombre == "Valor inválido"));
    }
}
