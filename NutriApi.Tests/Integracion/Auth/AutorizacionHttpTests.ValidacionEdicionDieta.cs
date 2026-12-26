using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NutriApi.Tests.Infraestructura;
using NutriApp.Data;
using NutriApp.Enums;

namespace NutriApi.Tests.Integracion.Auth;

public partial class AutorizacionHttpTests
{
    [Fact]
    public async Task ValidacionEdicionDieta_ExigeInicioAlGuardarPeroPermitePrevisualizar()
    {
        await using var factory = new ApiPruebasFactory();
        var e = await CrearEscenarioAsync(factory);
        var (a, b) = await CrearCatalogoEditorAsync(factory, e.NutricionistaId);
        using var cliente = CrearCliente(factory, e.TokenNutricionista);
        var ruta = $"/api/pacientes/{e.PacienteId}/dietas";
        var dto = SolicitudEditor(a, b);
        var parcial = dto with { FechaInicio = null };
        using var previa = await cliente.PostAsJsonAsync($"{ruta}/editor/previsualizar", parcial);
        previa.EnsureSuccessStatusCode();
        using var simple = await cliente.PostAsJsonAsync($"{ruta}/editor", parcial);
        Assert.Equal(HttpStatusCode.BadRequest, simple.StatusCode);
        Assert.Contains("VigenciaInvalida", await simple.Content.ReadAsStringAsync());
        var incompleto = new { nombre = "Sin fecha" };
        using var alta = await cliente.PostAsJsonAsync(ruta, incompleto);
        Assert.Equal(HttpStatusCode.BadRequest, alta.StatusCode);
        var plan = await CrearDietaParaParidadAsync(cliente, e.PacienteId, dto);
        using var cambio = await cliente.PutAsJsonAsync($"{ruta}/{plan.Dieta.Id}", incompleto);
        Assert.Equal(HttpStatusCode.BadRequest, cambio.StatusCode);
        using var alcance = factory.Services.CreateScope();
        var db = alcance.ServiceProvider.GetRequiredService<NutriAppDbContext>();
        Assert.Equal(plan.Dieta.FechaInicio, (await db.Dietas.SingleAsync(d => d.Id == plan.Dieta.Id)).FechaInicio);
        Assert.False(await db.Dietas.AnyAsync(d => d.Nombre == "Sin fecha"));
    }

    [Fact]
    public async Task ValidacionEdicionDieta_RechazaRedondeoDeObjetivosYCantidades()
    {
        await using var factory = new ApiPruebasFactory();
        var e = await CrearEscenarioAsync(factory);
        var (a, b) = await CrearCatalogoEditorAsync(factory, e.NutricionistaId);
        using var cliente = CrearCliente(factory, e.TokenNutricionista);
        var dto = SolicitudEditor(a, b);
        var plan = await CrearDietaParaParidadAsync(cliente, e.PacienteId, dto);
        var comida = Assert.Single(plan.Comidas);
        var ruta = $"/api/pacientes/{e.PacienteId}/dietas/{plan.Dieta.Id}";
        var rutaComida = $"{ruta}/comidas/{comida.Id}";
        foreach (var recurso in new[] { ruta, rutaComida })
        {
            using var respuesta = await cliente.PutAsJsonAsync($"{recurso}/objetivos-nutricionales",
                new { objetivoCalorias = 123.456m });
            Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
            Assert.Contains("dos decimales", await respuesta.Content.ReadAsStringAsync());
        }
        using var alcance = factory.Services.CreateScope();
        var db = alcance.ServiceProvider.GetRequiredService<NutriAppDbContext>();
        var seccion = await db.SeccionesComidas.SingleAsync(s => s.ComidaId == comida.Id);
        var menu = comida.Menus[0];
        var items = $"{rutaComida}/secciones/{seccion.Id}/opciones/{menu.Id}/items";
        var item = new { alimentoId = a, cantidad = 1.234m, unidadMedida = UnidadMedida.Gramos, orden = 1 };
        using var alta = await cliente.PostAsJsonAsync(items, item);
        using var cambio = await cliente.PutAsJsonAsync($"{items}/{menu.Items[0].Id}", item);
        Assert.Equal(HttpStatusCode.BadRequest, alta.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, cambio.StatusCode);
        var guardado = await db.ItemsOpcionesComidas.SingleAsync(i => i.OpcionSeccionComidaId == menu.Id);
        Assert.Equal(100.25m, guardado.Cantidad);
    }
}
