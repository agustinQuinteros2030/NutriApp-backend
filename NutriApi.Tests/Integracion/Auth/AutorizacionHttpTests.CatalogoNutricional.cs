using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NutriApi.DTOs.Alimentos;
using NutriApi.Services.CatalogoInicial;
using NutriApi.Tests.Infraestructura;
using NutriApp.Data;

namespace NutriApi.Tests.Integracion.Auth;

public partial class AutorizacionHttpTests
{
    private const string RutaGrupos = "/api/grupos-nutricionales";
    private const string RutaAlimentos = "/api/alimentos";
    private const string RutaInicializacion = "/api/catalogo-inicial/inicializar";

    [Fact]
    public async Task GruposNutricionales_AdministracionYAsignacionConservanLosVinculosAlDesactivar()
    {
        await using var factory = new ApiPruebasFactory();
        var escenario = await CrearEscenarioAsync(factory);
        var (alimentoId, segundoId) = await CrearCatalogoEditorAsync(factory, escenario.NutricionistaId);
        using var cliente = CrearCliente(factory, escenario.TokenNutricionista);

        using var alta = await cliente.PostAsJsonAsync(RutaGrupos, new { nombre = "  Granos  " });
        Assert.Equal(HttpStatusCode.Created, alta.StatusCode);
        var grupo = (await alta.Content.ReadFromJsonAsync<GrupoNutricionalDto>())!;
        Assert.Equal("Granos", grupo.Nombre);
        Assert.True(grupo.Activo);

        using var duplicado = await cliente.PostAsJsonAsync(RutaGrupos, new { nombre = "granos" });
        Assert.Equal(HttpStatusCode.BadRequest, duplicado.StatusCode);
        using var invalido = await cliente.PostAsJsonAsync(RutaGrupos, new { nombre = "   " });
        Assert.Equal(HttpStatusCode.BadRequest, invalido.StatusCode);

        var asignacion = await AsignarGrupoAsync(cliente, alimentoId, grupo.Id);
        Assert.Equal(new AsignacionGrupoNutricionalDto(alimentoId, grupo.Id, grupo.Nombre), asignacion);
        var editado = await EnviarParaParidadAsync<GrupoNutricionalDto>(
            cliente, HttpMethod.Put, $"{RutaGrupos}/{grupo.Id}", new { nombre = "Cereales" }
        );
        Assert.Equal(grupo.Id, editado.Id);
        Assert.Equal("Cereales", editado.Nombre);

        var desactivado = await EnviarParaParidadAsync<GrupoNutricionalDto>(
            cliente, HttpMethod.Patch, $"{RutaGrupos}/{grupo.Id}/desactivar"
        );
        Assert.False(desactivado.Activo);
        Assert.Empty((await cliente.GetFromJsonAsync<GrupoNutricionalDto[]>(RutaGrupos))!);
        Assert.Equal(desactivado, Assert.Single(
            (await cliente.GetFromJsonAsync<GrupoNutricionalDto[]>($"{RutaGrupos}?incluirInactivos=true"))!
        ));

        var clasificado = Assert.Single((await cliente.GetFromJsonAsync<AlimentoListadoDto[]>(
            $"{RutaAlimentos}?grupoNutricionalId={grupo.Id}"
        ))!);
        Assert.Equal(alimentoId, clasificado.Id);
        Assert.Equal("Cereales", clasificado.GrupoNutricional);
        using var solicitud = await cliente.PutAsJsonAsync(
            $"{RutaAlimentos}/{segundoId}/grupo-nutricional", new { grupoNutricionalId = grupo.Id }
        );
        Assert.Equal(HttpStatusCode.BadRequest, solicitud.StatusCode);

        var reactivado = await EnviarParaParidadAsync<GrupoNutricionalDto>(
            cliente, HttpMethod.Patch, $"{RutaGrupos}/{grupo.Id}/activar"
        );
        Assert.True(reactivado.Activo);
        Assert.Equal(grupo.Id, (await AsignarGrupoAsync(cliente, segundoId, grupo.Id)).GrupoNutricionalId);
        using var incompleta = await cliente.PutAsJsonAsync($"{RutaAlimentos}/{alimentoId}/grupo-nutricional", new { });
        Assert.Equal(HttpStatusCode.BadRequest, incompleta.StatusCode);
        Assert.Equal(grupo.Id, (await cliente.GetFromJsonAsync<AlimentoDetalleDto>($"{RutaAlimentos}/{alimentoId}"))!.GrupoNutricionalId);
        Assert.Null((await AsignarGrupoAsync(cliente, alimentoId, null)).GrupoNutricionalId);
    }

    [Fact]
    public async Task GruposNutricionales_FiltrosCombinadosConservanElContratoYLosNulos()
    {
        await using var factory = new ApiPruebasFactory();
        var escenario = await CrearEscenarioAsync(factory);
        var (alimentoId, segundoId) = await CrearCatalogoEditorAsync(factory, escenario.NutricionistaId);
        using var cliente = CrearCliente(factory, escenario.TokenNutricionista);
        var grupo = await EnviarParaParidadAsync<GrupoNutricionalDto>(
            cliente, HttpMethod.Post, RutaGrupos, new { nombre = "Proteínas" }
        );
        await AsignarGrupoAsync(cliente, alimentoId, grupo.Id);
        using var desactivacion = await cliente.PatchAsync($"{RutaAlimentos}/{alimentoId}/desactivar", null);
        Assert.Equal(HttpStatusCode.OK, desactivacion.StatusCode);

        var comunes = (await cliente.GetFromJsonAsync<AlimentoListadoDto[]>(RutaAlimentos))!;
        Assert.Equal(segundoId, Assert.Single(comunes).Id);
        Assert.Equal(2, (await cliente.GetFromJsonAsync<AlimentoListadoDto[]>($"{RutaAlimentos}?incluirInactivos=true"))!.Length);
        Assert.Equal(segundoId, Assert.Single((await cliente.GetFromJsonAsync<AlimentoListadoDto[]>(
            $"{RutaAlimentos}?incluirInactivos=true&activo=true"
        ))!).Id);

        var detalle = (await cliente.GetFromJsonAsync<AlimentoDetalleDto>($"{RutaAlimentos}/{alimentoId}"))!;
        var filtrado = Assert.Single((await cliente.GetFromJsonAsync<AlimentoListadoDto[]>(
            $"{RutaAlimentos}?buscar=PRINCIPAL&categoriaId={detalle.CategoriaAlimentoId}"
            + $"&grupoNutricionalId={grupo.Id}&activo=false&sinClasificar=false"
        ))!);
        Assert.Equal(alimentoId, filtrado.Id);
        Assert.Equal("Alimento principal", filtrado.Nombre);
        Assert.Equal(detalle.Categoria, filtrado.Categoria);
        Assert.Equal(100m, filtrado.CantidadBase);
        Assert.Equal("Gramos", filtrado.UnidadBase);
        Assert.Equal(grupo.Id, filtrado.GrupoNutricionalId);
        Assert.Equal("Proteínas", filtrado.GrupoNutricional);
        Assert.Equal(200m, filtrado.Calorias);
        Assert.Null(filtrado.Proteinas);
        Assert.Equal(0m, filtrado.Carbohidratos);
        Assert.Equal(10m, filtrado.Grasas);
        Assert.False(filtrado.Activo);
        Assert.Empty((await cliente.GetFromJsonAsync<AlimentoListadoDto[]>(
            $"{RutaAlimentos}?activo=false&grupoNutricionalId={grupo.Id}&categoriaId={int.MaxValue}"
        ))!);

        var sinClasificar = Assert.Single((await cliente.GetFromJsonAsync<AlimentoListadoDto[]>(
            $"{RutaAlimentos}?incluirInactivos=true&sinClasificar=true"
        ))!);
        Assert.Equal(segundoId, sinClasificar.Id);
        Assert.Null(sinClasificar.GrupoNutricionalId);
        Assert.Null(sinClasificar.GrupoNutricional);

        using var incompatible = await cliente.GetAsync($"{RutaAlimentos}?grupoNutricionalId={grupo.Id}&sinClasificar=true");
        Assert.Equal(HttpStatusCode.BadRequest, incompatible.StatusCode);
    }

    [Fact]
    public async Task GruposNutricionales_RechazanAccesoYReferenciasAjenas()
    {
        await using var factory = new ApiPruebasFactory();
        var escenario = await CrearEscenarioAsync(factory);
        var (propioId, _) = await CrearCatalogoEditorAsync(factory, escenario.NutricionistaId);
        int otroNutricionistaId;
        using (var alcance = factory.Services.CreateScope())
        {
            var context = alcance.ServiceProvider.GetRequiredService<NutriAppDbContext>();
            otroNutricionistaId = await context.Nutricionistas.Where(n => n.Id != escenario.NutricionistaId)
                .Select(n => n.Id).SingleAsync();
        }
        var (ajenoId, _) = await CrearCatalogoEditorAsync(factory, otroNutricionistaId);
        int grupoAjenoId;
        using (var alcance = factory.Services.CreateScope())
        {
            var context = alcance.ServiceProvider.GetRequiredService<NutriAppDbContext>();
            var grupo = new NutriApp.Models.Alimentos.GrupoNutricional
            {
                NutricionistaId = otroNutricionistaId,
                Nombre = "Grupo ajeno",
                NombreNormalizado = "GRUPO AJENO"
            };
            context.GruposNutricionales.Add(grupo);
            await context.SaveChangesAsync();
            grupoAjenoId = grupo.Id;
        }

        using var clienteSinToken = CrearCliente(factory);
        using var anonimo = await clienteSinToken.GetAsync(RutaGrupos);
        Assert.Equal(HttpStatusCode.Unauthorized, anonimo.StatusCode);
        using var paciente = CrearCliente(factory, escenario.TokenPaciente);
        using var prohibido = await paciente.GetAsync(RutaGrupos);
        Assert.Equal(HttpStatusCode.Forbidden, prohibido.StatusCode);

        using var cliente = CrearCliente(factory, escenario.TokenNutricionista);
        Assert.Empty((await cliente.GetFromJsonAsync<GrupoNutricionalDto[]>($"{RutaGrupos}?incluirInactivos=true"))!);
        var propio = await EnviarParaParidadAsync<GrupoNutricionalDto>(
            cliente, HttpMethod.Post, RutaGrupos, new { nombre = "Grupo ajeno" }
        );
        using var grupoAjeno = await cliente.PutAsJsonAsync(
            $"{RutaAlimentos}/{propioId}/grupo-nutricional", new { grupoNutricionalId = grupoAjenoId }
        );
        using var alimentoAjeno = await cliente.PutAsJsonAsync(
            $"{RutaAlimentos}/{ajenoId}/grupo-nutricional", new { grupoNutricionalId = propio.Id }
        );
        using var edicionAjena = await cliente.PutAsJsonAsync($"{RutaGrupos}/{grupoAjenoId}", new { nombre = "Otro" });
        using var estadoAjeno = await cliente.PatchAsync($"{RutaGrupos}/{grupoAjenoId}/desactivar", null);
        Assert.Equal(HttpStatusCode.NotFound, grupoAjeno.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, alimentoAjeno.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, edicionAjena.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, estadoAjeno.StatusCode);
        Assert.Empty((await cliente.GetFromJsonAsync<AlimentoListadoDto[]>(
            $"{RutaAlimentos}?grupoNutricionalId={grupoAjenoId}"
        ))!);
    }

    [Fact]
    public async Task CatalogoNutricional_ImportaGruposYRespetaCambiosAlRepetirLaCarga()
    {
        await using var factory = new ApiPruebasFactory();
        var escenario = await CrearEscenarioAsync(factory);
        using var cliente = CrearCliente(factory, escenario.TokenNutricionista);
        var resultado = await EnviarParaParidadAsync<ResultadoCargaCatalogo>(cliente, HttpMethod.Post, RutaInicializacion);
        Assert.Equal(EstadoCargaCatalogo.Importado, resultado.Estado);
        var grupos = (await cliente.GetFromJsonAsync<GrupoNutricionalDto[]>(RutaGrupos))!.ToDictionary(g => g.Nombre);
        Assert.Equal(new[] { "Carbohidratos", "Frutas", "Grasas naturales", "Otros", "Proteínas", "Verduras" },
            grupos.Keys.OrderBy(n => n, StringComparer.Ordinal));

        var alimentos = (await cliente.GetFromJsonAsync<AlimentoListadoDto[]>(RutaAlimentos))!.ToDictionary(a => a.Nombre);
        Assert.Equal(resultado.Alimentos, alimentos.Count);
        Assert.Equal(grupos["Proteínas"].Id, alimentos["Clara de Huevo"].GrupoNutricionalId);
        Assert.Equal(grupos["Grasas naturales"].Id, alimentos["Palta (Hass/Torres)"].GrupoNutricionalId);
        Assert.Equal(grupos["Carbohidratos"].Id, alimentos["Arroz Blanco Largo Fino (crudo)"].GrupoNutricionalId);
        Assert.Equal(grupos["Verduras"].Id, alimentos["Verduras - Hojas Verdes (Fólico/Mg)"].GrupoNutricionalId);
        Assert.Equal(grupos["Frutas"].Id, alimentos["Frutas - Altas en Vitamina C"].GrupoNutricionalId);
        Assert.Null(alimentos["Huevo Entero"].GrupoNutricionalId);
        Assert.Null(alimentos["Mermelada con Azúcar"].GrupoNutricionalId);

        var claros = alimentos["Clara de Huevo"];
        var arroz = alimentos["Arroz Blanco Largo Fino (crudo)"];
        await AsignarGrupoAsync(cliente, claros.Id, grupos["Otros"].Id);
        await AsignarGrupoAsync(cliente, arroz.Id, null);
        await EnviarParaParidadAsync<GrupoNutricionalDto>(
            cliente, HttpMethod.Put, $"{RutaGrupos}/{grupos["Proteínas"].Id}", new { nombre = "Fuentes de proteína" }
        );
        await EnviarParaParidadAsync<GrupoNutricionalDto>(
            cliente, HttpMethod.Patch, $"{RutaGrupos}/{grupos["Proteínas"].Id}/desactivar"
        );
        var repetida = await EnviarParaParidadAsync<ResultadoCargaCatalogo>(cliente, HttpMethod.Post, RutaInicializacion);
        Assert.Equal(EstadoCargaCatalogo.YaInicializado, repetida.Estado);
        Assert.Equal(0, repetida.Alimentos);
        var conservados = (await cliente.GetFromJsonAsync<GrupoNutricionalDto[]>($"{RutaGrupos}?incluirInactivos=true"))!;
        Assert.Equal(6, conservados.Length);
        Assert.Contains(conservados, g => g.Id == grupos["Proteínas"].Id && g.Nombre == "Fuentes de proteína" && !g.Activo);
        Assert.Equal(grupos["Otros"].Id, (await cliente.GetFromJsonAsync<AlimentoDetalleDto>($"{RutaAlimentos}/{claros.Id}"))!.GrupoNutricionalId);
        Assert.Null((await cliente.GetFromJsonAsync<AlimentoDetalleDto>($"{RutaAlimentos}/{arroz.Id}"))!.GrupoNutricionalId);
    }

    [Fact]
    public async Task CatalogoNutricional_ConservaCatalogosHistoricosYReutilizaUnGrupoConElMismoNombre()
    {
        await using var factory = new ApiPruebasFactory();
        var escenario = await CrearEscenarioAsync(factory);
        var (alimentoId, _) = await CrearCatalogoEditorAsync(factory, escenario.NutricionistaId);
        using var cliente = CrearCliente(factory, escenario.TokenNutricionista);
        var frutas = await EnviarParaParidadAsync<GrupoNutricionalDto>(
            cliente, HttpMethod.Post, RutaGrupos, new { nombre = "Frutas" }
        );
        using var resultado = await cliente.PostAsync(RutaInicializacion, null);
        Assert.Equal(HttpStatusCode.Conflict, resultado.StatusCode);
        var grupos = (await cliente.GetFromJsonAsync<GrupoNutricionalDto[]>(RutaGrupos))!;
        Assert.Equal(6, grupos.Length);
        Assert.Equal(frutas, Assert.Single(grupos, g => g.Nombre == "Frutas"));
        var alimentos = (await cliente.GetFromJsonAsync<AlimentoListadoDto[]>(RutaAlimentos))!;
        Assert.Equal(2, alimentos.Length);
        Assert.Null(Assert.Single(alimentos, a => a.Id == alimentoId).GrupoNutricionalId);
        Assert.Equal(200m, Assert.Single(alimentos, a => a.Id == alimentoId).Calorias);
    }

    private static Task<AsignacionGrupoNutricionalDto> AsignarGrupoAsync(HttpClient cliente, int alimentoId, int? grupoId) =>
        EnviarParaParidadAsync<AsignacionGrupoNutricionalDto>(
            cliente, HttpMethod.Put, $"{RutaAlimentos}/{alimentoId}/grupo-nutricional",
            new { grupoNutricionalId = grupoId }
        );
}
