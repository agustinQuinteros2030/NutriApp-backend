using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NutriApi.Tests.Infraestructura;
using NutriApp.Data;
using NutriApp.Enums;
using NutriApp.Models.Alimentos;

namespace NutriApi.Tests.Integracion.Auth;

public partial class AutorizacionHttpTests
{
    private static async Task<Alimento> CrearAlimentoBaseAsync(NutriAppDbContext db, int nutricionistaId)
    {
        var alimento = new Alimento
        {
            NutricionistaId = nutricionistaId, Nombre = "Alimento de prueba",
            Categoria = new CategoriaAlimento { NutricionistaId = nutricionistaId, Nombre = "Prueba" },
            CantidadBase = 100m, UnidadBase = UnidadMedida.Gramos, Calorias = 200m
        };
        db.Alimentos.Add(alimento);
        await db.SaveChangesAsync();
        return alimento;
    }

    [Theory]
    [InlineData("borrador")]
    [InlineData("activa")]
    [InlineData("archivada")]
    public async Task BaseAlimentos_ProtegeUnidadDeDietasExistentes(string estado)
    {
        await using var factory = new ApiPruebasFactory();
        var e = await CrearEscenarioAsync(factory);
        using var cliente = CrearCliente(factory, e.TokenNutricionista);
        using var alcance = factory.Services.CreateScope();
        var db = alcance.ServiceProvider.GetRequiredService<NutriAppDbContext>();
        var original = await CrearAlimentoBaseAsync(db, e.NutricionistaId);
        var id = original.Id;
        var plan = await CrearDietaParaParidadAsync(cliente, e.PacienteId, SolicitudEditor(id, id));
        var ruta = $"/api/pacientes/{e.PacienteId}/dietas/{plan.Dieta.Id}";
        if (estado != "borrador")
        {
            using var activar = await cliente.PatchAsync($"{ruta}/activar", null);
            activar.EnsureSuccessStatusCode();
        }
        if (estado == "archivada")
        {
            using var archivar = await cliente.PatchAsync($"{ruta}/archivar", null);
            archivar.EnsureSuccessStatusCode();
        }

        var dto = new { original.CategoriaAlimentoId, nombre = "Cambio de prueba",
            original.CantidadBase, UnidadBase = UnidadMedida.Porcion };
        using var rechazo = await cliente.PutAsJsonAsync($"/api/alimentos/{id}", dto);
        Assert.Equal(HttpStatusCode.BadRequest, rechazo.StatusCode);
        Assert.Contains("otra unidad", await rechazo.Content.ReadAsStringAsync());
        var actual = await db.Alimentos.AsNoTracking().SingleAsync(a => a.Id == id);
        Assert.Equal(original.UnidadBase, actual.UnidadBase);
        Assert.Equal(original.Nombre, actual.Nombre);
        using var compatible = await cliente.PutAsJsonAsync($"/api/alimentos/{id}",
            dto with { UnidadBase = original.UnidadBase });
        compatible.EnsureSuccessStatusCode();
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(-1, 2)]
    [InlineData(100, 0)]
    [InlineData(100, 99)]
    [InlineData(1.234, 3)]
    public async Task BaseAlimentos_AltaYEdicionRechazanBaseInvalida(double cantidad, int unidad)
    {
        await using var factory = new ApiPruebasFactory();
        var e = await CrearEscenarioAsync(factory);
        var (id, _) = await CrearCatalogoEditorAsync(factory, e.NutricionistaId);
        using var cliente = CrearCliente(factory, e.TokenNutricionista);
        using var alcance = factory.Services.CreateScope();
        var db = alcance.ServiceProvider.GetRequiredService<NutriAppDbContext>();
        var original = await db.Alimentos.AsNoTracking().SingleAsync(a => a.Id == id);
        var dto = new { original.CategoriaAlimentoId, nombre = "Base inválida", cantidadBase = cantidad, unidadBase = unidad };
        using var alta = await cliente.PostAsJsonAsync("/api/alimentos", dto);
        using var cambio = await cliente.PutAsJsonAsync($"/api/alimentos/{id}", dto);
        Assert.Equal(HttpStatusCode.BadRequest, alta.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, cambio.StatusCode);
        Assert.False(await db.Alimentos.AnyAsync(a => a.Nombre == dto.nombre));
        var actual = await db.Alimentos.AsNoTracking().SingleAsync(a => a.Id == id);
        Assert.Equal(original.CantidadBase, actual.CantidadBase);
        Assert.Equal(original.UnidadBase, actual.UnidadBase);
    }

    [Theory]
    [InlineData(UnidadMedida.Gramos, 50, 171, 100, 342)]
    [InlineData(UnidadMedida.Mililitros, 200, 114, 100, 57)]
    [InlineData(UnidadMedida.Unidad, 2, 140, 1, 70)]
    [InlineData(UnidadMedida.Porcion, 1, 90, 3, 270)]
    public async Task BaseAlimentos_DietaRespetaLaBaseReal(UnidadMedida unidad, int cantidadBase,
        int calorias, int cantidad, int esperado)
    {
        await using var factory = new ApiPruebasFactory();
        var e = await CrearEscenarioAsync(factory);
        using var cliente = CrearCliente(factory, e.TokenNutricionista);
        using var alcance = factory.Services.CreateScope();
        var db = alcance.ServiceProvider.GetRequiredService<NutriAppDbContext>();
        var alimento = await CrearAlimentoBaseAsync(db, e.NutricionistaId);
        var id = alimento.Id;
        using var edicion = await cliente.PutAsJsonAsync($"/api/alimentos/{id}",
            new { alimento.CategoriaAlimentoId, alimento.Nombre, unidadBase = unidad, cantidadBase, calorias,
                alimento.Proteinas, alimento.Carbohidratos, alimento.Grasas });
        edicion.EnsureSuccessStatusCode();
        await db.Entry(alimento).ReloadAsync();
        Assert.Equal(unidad, alimento.UnidadBase);
        var dto = SolicitudEditor(id, id);
        var comida = dto.Comidas![0]!;
        var menu = comida.Menus![0]!;
        var item = menu.Items![0]! with { Cantidad = cantidad, UnidadMedida = unidad.ToString() };
        var plan = await CrearDietaParaParidadAsync(cliente, e.PacienteId, dto with
        {
            Comidas = [comida with { Menus = [menu with { Items = [item] }] }]
        });
        Assert.Equal((decimal)esperado, plan.Dieta.Totales.Calorias);
        var guardado = await db.ItemsOpcionesComidas.SingleAsync(i => i.Id == plan.Comidas[0].Menus[0].Items[0].Id);
        Assert.Equal(unidad, guardado.UnidadMedida);
        Assert.Equal((decimal)cantidad, guardado.Cantidad);
        var seccion = await db.SeccionesComidas.SingleAsync(s => s.ComidaId == plan.Comidas[0].Id);
        var opcion = $"/api/pacientes/{e.PacienteId}/dietas/{plan.Dieta.Id}/comidas/{plan.Comidas[0].Id}"
            + $"/secciones/{seccion.Id}/opciones/{guardado.OpcionSeccionComidaId}";
        var incompatible = unidad == UnidadMedida.Gramos ? UnidadMedida.Unidad : UnidadMedida.Gramos;
        using var cambio = await cliente.PutAsJsonAsync($"{opcion}/items/{guardado.Id}",
            new { alimentoId = id, cantidad, unidadMedida = incompatible, orden = 1 });
        Assert.Equal(HttpStatusCode.BadRequest, cambio.StatusCode);

        alimento.CantidadBase = 0;
        await db.SaveChangesAsync();
        using var lectura = await cliente.GetAsync(opcion);
        lectura.EnsureSuccessStatusCode();
    }
}
