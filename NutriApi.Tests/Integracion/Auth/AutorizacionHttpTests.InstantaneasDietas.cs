using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NutriApi.DTOs.Dietas;
using NutriApi.Services.Dietas;
using NutriApi.Tests.Infraestructura;
using NutriApp.Data;
using NutriApp.Enums;
using NutriApp.Enums.Alimentos;

namespace NutriApi.Tests.Integracion.Auth;

public partial class AutorizacionHttpTests
{
    [Fact]
    public async Task InstantaneasDietas_PortalPdfBalanceSimulacionesYPlanificacionConservanLaCaptura()
    {
        await using var factory = new ApiPruebasFactory();
        var e = await CrearEscenarioAsync(factory);
        var n = e.NutricionistaId;
        var p = e.PacienteId;
        var (a, b) = await CrearCatalogoEditorAsync(factory, n);
        using var cliente = CrearCliente(factory, e.TokenNutricionista);
        using var paciente = CrearCliente(factory, e.TokenPaciente);
        var editor = await CrearDietaParaParidadAsync(cliente, p, SolicitudEditor(a, b));
        var id = editor.Dieta.Id;
        var comida = editor.Comidas[0];
        var ruta = $"/api/pacientes/{p}/dietas/{id}";
        await SembrarAlternativasParaParidadAsync(factory, n, comida.Menus[0].Items[0].Id, a, b);
        using var activar = await cliente.PatchAsync($"{ruta}/activar", null);
        activar.EnsureSuccessStatusCode();
        var solicitud = ConvertirSolicitudEditor(editor) with
        {
            PlanificacionNutricional = new(Distribucion: new("porcentajeGeneral",
                [new($"comida:{comida.Id}", 100m)], new(Calorias: 500m)))
        };

        async Task<string> LeerAsync()
        {
            using var scope = factory.Services.CreateScope();
            var servicio = scope.ServiceProvider.GetRequiredService<IDietaService>();
            var planes = scope.ServiceProvider.GetRequiredService<NutriApi.Services.PlanPaciente.IPlanPacienteService>();
            var portal = await paciente.GetStringAsync("/api/paciente/mi-plan");
            var pdf = await planes.ObtenerPlanPorDietaAsync(n, p, id);
            Assert.NotNull(pdf);
            Assert.Single(pdf.Comidas[0].Secciones[0].Opciones[0].Items[0].Alternativas);
            using var previa = await cliente.PostAsJsonAsync($"{ruta}/editor/previsualizar", solicitud);
            previa.EnsureSuccessStatusCode();
            var balance = await servicio.ObtenerBalanceNutricionalDiarioAsync(n, p, id);
            var comparacion = await servicio.ObtenerComparacionCaloricaPorSeccionAsync(n, p, id);
            var v1 = await servicio.ObtenerSugerenciasAjustePorcionesAsync(n, p, id, comida.Id);
            var v2 = await servicio.ObtenerSugerenciasAjustePorcionesV2Async(n, p, id, comida.Id, default);
            Assert.True(balance.Exitoso && comparacion.Exitoso && v1.Exitoso && v2.Exitoso);
            return System.Text.Json.JsonSerializer.Serialize(new
            {
                portal, pdf, balance, comparacion, v1, v2, planificacion = await previa.Content.ReadAsStringAsync()
            });
        }

        var antes = await LeerAsync();
        using var cambios = factory.Services.CreateScope();
        var db = cambios.ServiceProvider.GetRequiredService<NutriAppDbContext>();
        var origen = await db.Alimentos.SingleAsync(x => x.Id == a);
        origen.Calorias = 700m;
        origen.Proteinas = 0m;
        origen.CantidadBase = 50m;
        var destino = await db.Alimentos.SingleAsync(x => x.Id == b);
        destino.Nombre = "Destino nuevo";
        destino.Calorias = 10m;
        var grupo = await db.GruposEquivalencias.SingleAsync(x => x.Nombre == "Energía" && x.NutricionistaId == n);
        grupo.Criterio = CriterioEquivalencia.Proteinas;
        grupo.Nombre = "Grupo nuevo";
        await db.SaveChangesAsync();
        Assert.Equal(antes, await LeerAsync());
        await ComprobarPdfParaParidadAsync(cliente, $"{ruta}/pdf");
        await ComprobarPdfParaParidadAsync(paciente, "/api/paciente/mi-plan/pdf");
    }

    [Fact]
    public async Task InstantaneasDietas_MenuIncompatibleConservaPlanAnteriorYNoBloqueaLaAgenda()
    {
        await using var factory = new ApiPruebasFactory();
        var e = await CrearEscenarioAsync(factory);
        var (a, b) = await CrearCatalogoEditorAsync(factory, e.NutricionistaId);
        using var cliente = CrearCliente(factory, e.TokenNutricionista);
        var plan = await CrearDietaParaParidadAsync(cliente, e.PacienteId, SolicitudEditor(a, b));
        var otro = await CrearDietaParaParidadAsync(cliente, e.OtroPacientePropioId, SolicitudEditor(a, a));
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<NutriAppDbContext>();
        var servicio = scope.ServiceProvider.GetRequiredService<IDietaService>();
        (await db.Alimentos.SingleAsync(x => x.Id == b)).UnidadBase = UnidadMedida.Porcion;
        await db.SaveChangesAsync();
        using var activar = await cliente.PatchAsync($"/api/pacientes/{e.PacienteId}/dietas/{plan.Dieta.Id}/activar", null);
        Assert.Equal(HttpStatusCode.BadRequest, activar.StatusCode);
        var ayer = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-1));
        (await db.Dietas.SingleAsync(d => d.Id == plan.Dieta.Id)).FechaActivacionProgramada = ayer.AddDays(-1);
        (await db.Dietas.SingleAsync(d => d.Id == otro.Dieta.Id)).FechaActivacionProgramada = ayer;
        await db.SaveChangesAsync();
        Assert.Equal(1, await servicio.ProcesarActivacionesProgramadasAsync());
        Assert.Equal(0, await servicio.ProcesarActivacionesProgramadasAsync());
        var borrador = await db.Dietas.AsNoTracking().SingleAsync(d => d.Id == plan.Dieta.Id);
        Assert.Null(borrador.FechaActivacionProgramada);
        Assert.Null(borrador.VersionSnapshotNutricional);
        Assert.Equal(EstadoDieta.Borrador, borrador.Estado);
        Assert.False(await db.DietasAlimentosSnapshot.AnyAsync(s => s.DietaId == plan.Dieta.Id));
        Assert.True(await db.Dietas.AnyAsync(d => d.Id == e.DietaId && d.Estado == EstadoDieta.Activa));
        Assert.True(await db.Dietas.AnyAsync(d => d.Id == otro.Dieta.Id && d.Estado == EstadoDieta.Activa));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task InstantaneasDietas_ActivacionEditorYArchivoPreservanLaBase(bool programada)
    {
        await using var factory = new ApiPruebasFactory();
        var e = await CrearEscenarioAsync(factory);
        var (a, b) = await CrearCatalogoEditorAsync(factory, e.NutricionistaId);
        using var cliente = CrearCliente(factory, e.TokenNutricionista);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<NutriAppDbContext>();
        var plan = await CrearDietaParaParidadAsync(cliente, e.PacienteId, SolicitudEditor(a, b));
        var id = plan.Dieta.Id;
        var ruta = $"/api/pacientes/{e.PacienteId}/dietas/{id}";
        var uri = new Uri($"{ruta}/editor", UriKind.Relative);
        if (programada)
        {
            var borrador = await db.Dietas.SingleAsync(d => d.Id == id);
            borrador.FechaActivacionProgramada = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-1));
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();
        }
        Assert.False(await db.DietasAlimentosSnapshot.AnyAsync(s => s.DietaId == id));
        if (programada)
        {
            var servicio = scope.ServiceProvider.GetRequiredService<IDietaService>();
            Assert.Equal(1, await servicio.ProcesarActivacionesProgramadasAsync());
            Assert.Equal(0, await servicio.ProcesarActivacionesProgramadasAsync());
        }
        else
        {
            using var activar = await cliente.PatchAsync($"{ruta}/activar", null);
            activar.EnsureSuccessStatusCode();
        }
        using var inicial = await cliente.GetAsync(uri);
        var contenido = (await inicial.Content.ReadFromJsonAsync<DietaEditorDto>())!;
        var original = await db.DietasAlimentosSnapshot.AsNoTracking().SingleAsync(s => s.DietaId == id && s.AlimentoId == a);
        Assert.Equal(200m, original.Calorias);
        var alimento = await db.Alimentos.SingleAsync(x => x.Id == a);
        alimento.Nombre = "Nombre posterior";
        alimento.Calorias = 900;
        alimento.CantidadBase = 50;
        await db.SaveChangesAsync();
        using var lectura = await cliente.GetAsync(uri);
        Assert.Equal(inicial.Headers.ETag, lectura.Headers.ETag);
        var dto = ConvertirSolicitudEditor(contenido);
        var comida = dto.Comidas![0]!;
        var menu = comida.Menus![0]!;
        var item = menu.Items![0]!;
        var cambio = dto with { Comidas = [comida with
        {
            Menus = [menu with { Items = [item with { Cantidad = 150m }] }, comida.Menus[1]]
        }] };
        using var previa = await cliente.PostAsJsonAsync($"{ruta}/editor/previsualizar", cambio);
        previa.EnsureSuccessStatusCode();
        Assert.Equal(300m, (await previa.Content.ReadFromJsonAsync<PrevisualizacionDietaEditorDto>())!.Totales.Calorias);
        using var guardar = await EnviarGuardadoEditorAsync(cliente, uri, inicial.Headers.ETag!.ToString(), cambio);
        guardar.EnsureSuccessStatusCode();
        var actualizado = (await guardar.Content.ReadFromJsonAsync<DietaEditorDto>())!;
        Assert.Equal(300m, actualizado.Dieta.Totales.Calorias);
        Assert.Equal(item.Id, actualizado.Comidas[0].Menus[0].Items[0].Id);
        using var vencida = await EnviarGuardadoEditorAsync(cliente, uri, inicial.Headers.ETag.ToString(), cambio);
        Assert.Equal(HttpStatusCode.PreconditionFailed, vencida.StatusCode);
        using var archivar = await cliente.PatchAsync($"{ruta}/archivar", null);
        archivar.EnsureSuccessStatusCode();
        db.ChangeTracker.Clear();
        Assert.Equal(900m, (await db.Alimentos.SingleAsync(x => x.Id == a)).Calorias);
        var final = await db.DietasAlimentosSnapshot.SingleAsync(s => s.DietaId == id && s.AlimentoId == a);
        Assert.Equal(original.FechaCapturaUtc, final.FechaCapturaUtc);
        Assert.Equal(original.Calorias, final.Calorias);
        Assert.Equal(2, await db.DietasAlimentosSnapshot.CountAsync(s => s.DietaId == id));
    }

    [Fact]
    public async Task InstantaneasDietas_ArchivoDirectoDeBorradorCapturaTodosLosMenus()
    {
        await using var factory = new ApiPruebasFactory();
        var e = await CrearEscenarioAsync(factory);
        var (a, b) = await CrearCatalogoEditorAsync(factory, e.NutricionistaId);
        using var cliente = CrearCliente(factory, e.TokenNutricionista);
        var plan = await CrearDietaParaParidadAsync(cliente, e.PacienteId, SolicitudEditor(a, b));
        var id = plan.Dieta.Id;
        using var archivo = await cliente.PatchAsync($"/api/pacientes/{e.PacienteId}/dietas/{id}/archivar", null);
        archivo.EnsureSuccessStatusCode();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<NutriAppDbContext>();
        Assert.Equal(1, (await db.Dietas.SingleAsync(d => d.Id == id)).VersionSnapshotNutricional);
        Assert.Equal(2, await db.DietasAlimentosSnapshot.CountAsync(s => s.DietaId == id));
    }

    [Fact]
    public async Task InstantaneasDietas_EditorTradicionalYSustitucionUsanCriterioOriginal()
    {
        await using var factory = new ApiPruebasFactory();
        var e = await CrearEscenarioAsync(factory);
        var (a, b) = await CrearCatalogoEditorAsync(factory, e.NutricionistaId);
        using var cliente = CrearCliente(factory, e.TokenNutricionista);
        var plan = await CrearDietaParaParidadAsync(cliente, e.PacienteId, SolicitudEditor(a, b));
        var comida = plan.Comidas[0];
        var menu = comida.Menus[0];
        var item = menu.Items[0];
        var ruta = $"/api/pacientes/{e.PacienteId}/dietas/{plan.Dieta.Id}";
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<NutriAppDbContext>();
        // Las sustituciones exigen los cuatro nutrientes informados.
        (await db.Alimentos.SingleAsync(x => x.Id == a)).Proteinas = 5m;
        await db.SaveChangesAsync();
        await SembrarAlternativasParaParidadAsync(factory, e.NutricionistaId, item.Id, a, b);
        using var activar = await cliente.PatchAsync($"{ruta}/activar", null);
        activar.EnsureSuccessStatusCode();
        var grupo = await db.GruposEquivalencias.SingleAsync(g => g.NutricionistaId == e.NutricionistaId);
        grupo.Criterio = CriterioEquivalencia.Grasas;
        (await db.Alimentos.SingleAsync(x => x.Id == a)).Calorias = 400;
        await db.SaveChangesAsync();
        var seccion = await db.SeccionesComidas.SingleAsync(s => s.ComidaId == comida.Id);
        var rutaComida = $"{ruta}/comidas/{comida.Id}";
        var rutaItem = $"{rutaComida}/secciones/{seccion.Id}/opciones/{menu.Id}/items/{item.Id}";
        using var editar = await cliente.PutAsJsonAsync(rutaItem,
            new { alimentoId = a, cantidad = 100m, unidadMedida = UnidadMedida.Gramos, orden = 1 });
        editar.EnsureSuccessStatusCode();
        var opcion = await cliente.GetFromJsonAsync<OpcionSeccionComidaDto>(
            $"{rutaComida}/secciones/{seccion.Id}/opciones/{menu.Id}");
        Assert.Equal(200m, opcion!.Totales.Calorias);
        var detalle = await cliente.GetFromJsonAsync<ComidaDetalleDto>(rutaComida);
        Assert.Equal(200m, detalle!.Totales.Calorias);
        var activa = await db.AlternativasItemsComidas.SingleAsync(x => x.ItemOpcionComidaId == item.Id && x.Activa);
        foreach (var accion in new[] { "desactivar", "activar" })
        {
            using var cambio = await cliente.PatchAsync($"{rutaItem}/alternativas/{activa.Id}/{accion}", null);
            cambio.EnsureSuccessStatusCode();
        }
        using var sustituir = await cliente.PostAsJsonAsync($"{rutaComida}/items/{item.Id}/aplicar-sustitucion", new
        {
            alimentoDestinoId = b, grupoEquivalenciaId = grupo.Id, alimentoOrigenEsperadoId = a,
            cantidadOrigenEsperada = 100m, unidadOrigenEsperada = "Gramos", cantidadDestinoEsperada = 250m
        });
        Assert.True(sustituir.IsSuccessStatusCode, await sustituir.Content.ReadAsStringAsync());
        var actual = await db.ItemsOpcionesComidas.AsNoTracking().SingleAsync(i => i.Id == item.Id);
        Assert.Equal(b, actual.AlimentoId);
        Assert.Equal(250m, actual.Cantidad);
        var alternativas = await db.DietasAlternativasSnapshot.Where(s => s.DietaId == plan.Dieta.Id).ToListAsync();
        Assert.Equal(2, alternativas.Count);
        Assert.All(alternativas, s =>
        {
            Assert.Equal(b, s.AlimentoOrigenId);
            Assert.Equal(CriterioEquivalencia.Calorias, s.Criterio);
        });
        Assert.False(await db.DietasAlimentosSnapshot.AnyAsync(s => s.DietaId == plan.Dieta.Id && s.AlimentoId == a));
    }
}
