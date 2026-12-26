using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NutriApi.DTOs.Dietas;
using NutriApi.Services.Dietas;
using NutriApi.Tests.Infraestructura;
using NutriApp.Data;

namespace NutriApi.Tests.Integracion.Auth;

public partial class AutorizacionHttpTests
{
    [Fact]
    public void ContenidoDietaActiva_PostgreSqlCompruebaOtrosAlimentosEnLaMismaDieta()
    {
        using var db = new NutriAppDbContext(new DbContextOptionsBuilder<NutriAppDbContext>()
            .UseNpgsql("Host=127.0.0.1;Port=1;Database=offline").Options);
        var sql = ContenidoDietaActiva.UltimosItemsDelCatalogo(db, 10, 12).ToQueryString();
        Assert.Contains("NOT EXISTS", sql);
        Assert.Contains("DietaId", sql);
        Assert.Contains("NutricionistaId", sql);
    }

    [Fact]
    public async Task ContenidoDietaActiva_NoDesactivaElUnicoAlimentoAunqueSeRepita()
    {
        await using var factory = new ApiPruebasFactory();
        var e = await CrearEscenarioAsync(factory);
        var (alimento, _) = await CrearCatalogoEditorAsync(factory, e.NutricionistaId);
        using var cliente = CrearCliente(factory, e.TokenNutricionista);
        var ruta = $"/api/pacientes/{e.PacienteId}/dietas";
        using var alta = await cliente.PostAsJsonAsync($"{ruta}/editor", SolicitudEditor(alimento, alimento));
        var plan = (await alta.Content.ReadFromJsonAsync<DietaEditorDto>())!;
        using var activacion = await cliente.PatchAsync($"{ruta}/{plan.Dieta.Id}/activar", null);
        activacion.EnsureSuccessStatusCode();
        using var baja = await cliente.PatchAsync($"/api/alimentos/{alimento}/desactivar", null);
        Assert.Equal(HttpStatusCode.BadRequest, baja.StatusCode);
        Assert.Contains("cantidad positiva", await baja.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ContenidoDietaActiva_ProtegeSoloElUltimoAlimentoValido(bool desactivar)
    {
        await using var factory = new ApiPruebasFactory();
        var e = await CrearEscenarioAsync(factory);
        var (primero, segundo) = await CrearCatalogoEditorAsync(factory, e.NutricionistaId);
        using var cliente = CrearCliente(factory, e.TokenNutricionista);
        var ruta = $"/api/pacientes/{e.PacienteId}/dietas";
        using var alta = await cliente.PostAsJsonAsync($"{ruta}/editor", SolicitudEditor(primero, segundo));
        var plan = (await alta.Content.ReadFromJsonAsync<DietaEditorDto>())!;
        var dieta = $"{ruta}/{plan.Dieta.Id}";
        using var activacion = await cliente.PatchAsync($"{dieta}/activar", null);
        activacion.EnsureSuccessStatusCode();
        var comida = Assert.Single(plan.Comidas);
        using var alcance = factory.Services.CreateScope();
        var db = alcance.ServiceProvider.GetRequiredService<NutriAppDbContext>();
        var seccionId = await db.SeccionesComidas.Where(s => s.ComidaId == comida.Id).Select(s => s.Id).SingleAsync();
        var baseComida = $"{dieta}/comidas/{comida.Id}";
        var seccion = $"{baseComida}/secciones/{seccionId}";
        var opcion = $"{seccion}/opciones/{comida.Menus[0].Id}";
        var item = comida.Menus[0].Items[0].Id;

        using var cambio = desactivar
            ? await cliente.PatchAsync($"/api/alimentos/{segundo}/desactivar", null)
            : await cliente.DeleteAsync($"{seccion}/opciones/{comida.Menus[1].Id}");
        cambio.EnsureSuccessStatusCode();
        foreach (var url in new[] { baseComida, seccion, opcion, $"{opcion}/items/{item}" })
        {
            using var baja = await cliente.DeleteAsync(url);
            Assert.Equal(HttpStatusCode.BadRequest, baja.StatusCode);
            Assert.Contains("cantidad positiva", await baja.Content.ReadAsStringAsync());
        }
        using var catalogo = await cliente.PatchAsync($"/api/alimentos/{primero}/desactivar", null);
        Assert.Equal(HttpStatusCode.BadRequest, catalogo.StatusCode);
        Assert.True(await db.ItemsOpcionesComidas.AnyAsync(i => i.Id == item && i.Alimento.Activo));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ContenidoDietaActiva_EditorYBorradores(bool activar)
    {
        await using var factory = new ApiPruebasFactory();
        var e = await CrearEscenarioAsync(factory);
        var (primero, segundo) = await CrearCatalogoEditorAsync(factory, e.NutricionistaId);
        using var cliente = CrearCliente(factory, e.TokenNutricionista);
        var ruta = $"/api/pacientes/{e.PacienteId}/dietas";
        using var alta = await cliente.PostAsJsonAsync($"{ruta}/editor", SolicitudEditor(primero, segundo));
        var plan = (await alta.Content.ReadFromJsonAsync<DietaEditorDto>())!;
        var dieta = $"{ruta}/{plan.Dieta.Id}";
        if (activar)
        {
            using var activacion = await cliente.PatchAsync($"{dieta}/activar", null);
            activacion.EnsureSuccessStatusCode();
            using var lectura = await cliente.GetAsync(alta.Headers.Location);
            var vacia = ConvertirSolicitudEditor(plan) with { Comidas = [] };
            using var cambio = await EnviarGuardadoEditorAsync(cliente, alta.Headers.Location!,
                lectura.Headers.ETag!.ToString(), vacia);
            Assert.Equal(HttpStatusCode.BadRequest, cambio.StatusCode);
            Assert.Contains("DietaActivaSinContenido", await cambio.Content.ReadAsStringAsync());
        }
        else
        {
            using var baja = await cliente.DeleteAsync($"{dieta}/comidas/{plan.Comidas[0].Id}");
            baja.EnsureSuccessStatusCode();
        }
        using var alcance = factory.Services.CreateScope();
        var db = alcance.ServiceProvider.GetRequiredService<NutriAppDbContext>();
        Assert.Equal(activar, await db.Comidas.AnyAsync(c => c.DietaId == plan.Dieta.Id));
    }
}
