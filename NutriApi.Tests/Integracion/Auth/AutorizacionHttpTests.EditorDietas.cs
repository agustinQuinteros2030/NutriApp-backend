using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NutriApi.DTOs.Dietas;
using NutriApi.Tests.Infraestructura;
using NutriApp.Data;
using NutriApp.Enums;
using NutriApp.Models.Alimentos;
using NutriApp.Models.Dietas;

namespace NutriApi.Tests.Integracion.Auth;

public partial class AutorizacionHttpTests
{
    [Fact]
    public async Task EditorDietas_PrevisualizaSinEscribirYGuardaBorradorCompleto()
    {
        await using var factory = new ApiPruebasFactory();
        var e = await CrearEscenarioAsync(factory);
        var (alimento, otroAlimento) = await CrearCatalogoEditorAsync(factory, e.NutricionistaId);
        using var cliente = CrearCliente(factory, e.TokenNutricionista);
        var ruta = $"/api/pacientes/{e.PacienteId}/dietas/editor";
        var dto = SolicitudEditor(alimento, otroAlimento);

        using var previaHttp = await cliente.PostAsJsonAsync($"{ruta}/previsualizar", dto);
        Assert.Equal(HttpStatusCode.OK, previaHttp.StatusCode);
        var previa = (await previaHttp.Content.ReadFromJsonAsync<PrevisualizacionDietaEditorDto>())!;
        Assert.Equal(200.50m, previa.Totales.Calorias);
        Assert.Null(previa.Totales.Proteinas);
        Assert.Equal(0m, previa.Totales.Carbohidratos);
        Assert.False(previa.Totales.EsCompleto);
        Assert.Equal(80m, Assert.Single(previa.Comidas).Menus[1].Totales.Calorias);
        Assert.Empty(previa.Advertencias);

        using (var alcance = factory.Services.CreateScope())
        {
            var context = alcance.ServiceProvider.GetRequiredService<NutriAppDbContext>();
            Assert.Equal(1, await context.Dietas.CountAsync(d => d.PacienteId == e.PacienteId));
            Assert.Empty(await context.Comidas.ToListAsync());
        }

        using var alta = await cliente.PostAsJsonAsync(ruta, dto);
        Assert.Equal(HttpStatusCode.Created, alta.StatusCode);
        Assert.NotNull(alta.Headers.Location);
        Assert.False(alta.Headers.ETag!.IsWeak);
        Assert.True(alta.Headers.CacheControl?.NoStore);
        var editor = (await alta.Content.ReadFromJsonAsync<DietaEditorDto>())!;
        Assert.Equal("Borrador", editor.Dieta.Estado);
        Assert.Equal(2, editor.Dieta.Version);
        Assert.Equal(1800m, editor.Dieta.ObjetivoCalorias);
        Assert.Equal(450m, Assert.Single(editor.Comidas).ObjetivoCalorias);
        Assert.Equivalent(previa.Totales, editor.Dieta.Totales, strict: true);
        Assert.All(editor.Comidas[0].Menus, m => Assert.True(m.Id > 0 && m.Items[0].Id > 0));

        using var lectura = await cliente.GetAsync(alta.Headers.Location);
        Assert.Equal(HttpStatusCode.OK, lectura.StatusCode);
        Assert.Equal(alta.Headers.ETag, lectura.Headers.ETag);
        Assert.True(lectura.Headers.CacheControl?.NoStore);

        var incompleta = dto with
        {
            Comidas = [dto.Comidas![0]! with { Menus = [new(null, "En construcción", 1, false, null, [])] }]
        };
        using var vistaIncompleta = await cliente.PostAsJsonAsync($"{ruta}/previsualizar", incompleta);
        Assert.Equal(HttpStatusCode.OK, vistaIncompleta.StatusCode);
        var parcial = (await vistaIncompleta.Content.ReadFromJsonAsync<PrevisualizacionDietaEditorDto>())!;
        Assert.False(parcial.Totales.EsCompleto);
        Assert.Contains(parcial.Advertencias, a => a.Codigo == "MenuPredeterminadoFaltante");
        Assert.Contains(parcial.Advertencias, a => a.Codigo == "MenuSinAlimentos");
        using var altaIncompleta = await cliente.PostAsJsonAsync(ruta, incompleta);
        Assert.Equal(HttpStatusCode.BadRequest, altaIncompleta.StatusCode);
    }

    [Fact]
    public async Task EditorDietas_CombinaAlimentosRepetidosConUnoNuevoSinCambiarIds()
    {
        await using var factory = new ApiPruebasFactory();
        var e = await CrearEscenarioAsync(factory);
        var (actual, nuevo) = await CrearCatalogoEditorAsync(factory, e.NutricionistaId);
        using var cliente = CrearCliente(factory, e.TokenNutricionista);
        using var alta = await cliente.PostAsJsonAsync(
            $"/api/pacientes/{e.PacienteId}/dietas/editor", SolicitudEditor(actual, actual)
        );
        Assert.Equal(HttpStatusCode.Created, alta.StatusCode);
        var original = (await alta.Content.ReadFromJsonAsync<DietaEditorDto>())!;
        var dto = ConvertirSolicitudEditor(original);
        var comida = dto.Comidas![0]!;
        var segundo = comida.Menus![1]!;
        var item = segundo.Items![0]!;
        var cambio = segundo with { Items = [item with { AlimentoId = nuevo }] };
        var editada = dto with { Comidas = [comida with { Menus = [comida.Menus[0], cambio] }] };
        using var respuesta = await EnviarGuardadoEditorAsync(
            cliente, alta.Headers.Location!, alta.Headers.ETag!.ToString(), editada
        );
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var guardada = (await respuesta.Content.ReadFromJsonAsync<DietaEditorDto>())!;
        var menus = guardada.Comidas[0].Menus;
        Assert.Equal(actual, menus[0].Items[0].AlimentoId);
        Assert.Equal(nuevo, menus[1].Items[0].AlimentoId);
        Assert.Equal(item.Id, menus[1].Items[0].Id);
    }

    [Fact]
    public async Task EditorDietas_GuardaDiferenciasConRevisionYPreservaAlternativas()
    {
        await using var factory = new ApiPruebasFactory();
        var e = await CrearEscenarioAsync(factory);
        var (alimento, otroAlimento) = await CrearCatalogoEditorAsync(factory, e.NutricionistaId);
        using var cliente = CrearCliente(factory, e.TokenNutricionista);
        var ruta = $"/api/pacientes/{e.PacienteId}/dietas/editor";
        using var alta = await cliente.PostAsJsonAsync(ruta, SolicitudEditor(alimento, otroAlimento));
        Assert.Equal(HttpStatusCode.Created, alta.StatusCode);
        var editor = (await alta.Content.ReadFromJsonAsync<DietaEditorDto>())!;
        var itemId = editor.Comidas[0].Menus[0].Items[0].Id;
        var alternativaId = await AgregarAlternativaEditorAsync(
            factory, e.NutricionistaId, editor.Dieta.Id, itemId, otroAlimento
        );
        var ubicacion = alta.Headers.Location!;

        using var lectura = await cliente.GetAsync(ubicacion);
        editor = (await lectura.Content.ReadFromJsonAsync<DietaEditorDto>())!;
        var revision = lectura.Headers.ETag!.ToString();
        Assert.NotEqual(alta.Headers.ETag, lectura.Headers.ETag);
        var dto = ConvertirSolicitudEditor(editor);
        var comida = dto.Comidas![0]!;
        var principal = comida.Menus![0]!;
        var item = principal.Items![0]!;
        var editada = dto with
        {
            Comidas =
            [
                comida with
                {
                    Menus =
                    [
                        principal with { Items = [item with { Cantidad = 200m }] },
                        comida.Menus[1],
                        new(null, "Menú nuevo", 3, false, null, [new(null, otroAlimento, 25m, "Gramos", 1, null)])
                    ]
                }
            ]
        };

        using var sinRevision = await cliente.PutAsJsonAsync(ubicacion, editada);
        Assert.Equal((HttpStatusCode)428, sinRevision.StatusCode);
        using var comodin = await EnviarGuardadoEditorAsync(cliente, ubicacion, "*", editada);
        Assert.Equal(HttpStatusCode.PreconditionFailed, comodin.StatusCode);
        using var previaHttp = await cliente.PostAsJsonAsync($"{ubicacion}/previsualizar", editada);
        Assert.Equal(HttpStatusCode.OK, previaHttp.StatusCode);
        var previa = (await previaHttp.Content.ReadFromJsonAsync<PrevisualizacionDietaEditorDto>())!;
        using var guardadaHttp = await EnviarGuardadoEditorAsync(cliente, ubicacion, revision, editada);
        Assert.Equal(HttpStatusCode.OK, guardadaHttp.StatusCode);
        var guardada = (await guardadaHttp.Content.ReadFromJsonAsync<DietaEditorDto>())!;
        Assert.NotEqual(lectura.Headers.ETag, guardadaHttp.Headers.ETag);
        Assert.Equal(editor.Dieta.Id, guardada.Dieta.Id);
        Assert.Equal(editor.Comidas[0].Id, guardada.Comidas[0].Id);
        Assert.Equal(editor.Comidas[0].Menus[0].Id, guardada.Comidas[0].Menus[0].Id);
        Assert.Equal(editor.Comidas[0].Menus[1].Id, guardada.Comidas[0].Menus[1].Id);
        Assert.Equal("Indicaciones avanzadas", guardada.Comidas[0].ObservacionesSeccion);
        Assert.Equal(itemId, guardada.Comidas[0].Menus[0].Items[0].Id);
        var alternativa = Assert.Single(guardada.Comidas[0].Menus[0].Items[0].Alternativas);
        Assert.Equal(alternativaId, alternativa.Id);
        Assert.False(alternativa.Activa);
        Assert.Equal(2300, guardada.Hidratacion!.MililitrosDiarios);
        Assert.Equivalent(previa.Totales, guardada.Dieta.Totales, strict: true);
        using var repetida = await EnviarGuardadoEditorAsync(cliente, ubicacion, revision, editada);
        Assert.Equal(HttpStatusCode.PreconditionFailed, repetida.StatusCode);

        var vigente = guardadaHttp.Headers.ETag!.ToString();
        var cambioDeAlimento = ConvertirSolicitudEditor(guardada);
        var comidaVigente = cambioDeAlimento.Comidas![0]!;
        var menuVigente = comidaVigente.Menus![0]!;
        cambioDeAlimento = cambioDeAlimento with
        {
            Comidas = [comidaVigente with
            {
                Menus =
                [
                    menuVigente with { Items = [menuVigente.Items![0]! with { AlimentoId = otroAlimento }] },
                    comidaVigente.Menus[1], comidaVigente.Menus[2]
                ]
            }]
        };
        using var protegido = await EnviarGuardadoEditorAsync(cliente, ubicacion, vigente, cambioDeAlimento);
        Assert.Equal(HttpStatusCode.Conflict, protegido.StatusCode);
        var error = await LeerJsonAsync(protegido);
        Assert.Equal("AlimentoConAlternativas", error.GetProperty("errores")[0].GetProperty("codigo").GetString());

        using var sinCambios = await EnviarGuardadoEditorAsync(cliente, ubicacion, vigente, ConvertirSolicitudEditor(guardada));
        Assert.Equal(HttpStatusCode.OK, sinCambios.StatusCode);
        Assert.Equal(guardadaHttp.Headers.ETag, sinCambios.Headers.ETag);
    }

    [Fact]
    public async Task EditorDietas_ExigeBajasExplicitasEInformaAlternativasEnCascada()
    {
        await using var factory = new ApiPruebasFactory();
        var e = await CrearEscenarioAsync(factory);
        var (alimento, otroAlimento) = await CrearCatalogoEditorAsync(factory, e.NutricionistaId);
        using var cliente = CrearCliente(factory, e.TokenNutricionista);
        using var alta = await cliente.PostAsJsonAsync(
            $"/api/pacientes/{e.PacienteId}/dietas/editor", SolicitudEditor(alimento, otroAlimento)
        );
        Assert.Equal(HttpStatusCode.Created, alta.StatusCode);
        var editor = (await alta.Content.ReadFromJsonAsync<DietaEditorDto>())!;
        var principal = editor.Comidas[0].Menus[0];
        var alternativaId = await AgregarAlternativaEditorAsync(
            factory, e.NutricionistaId, editor.Dieta.Id, principal.Items[0].Id, otroAlimento
        );
        var ubicacion = alta.Headers.Location!;
        using var lectura = await cliente.GetAsync(ubicacion);
        editor = (await lectura.Content.ReadFromJsonAsync<DietaEditorDto>())!;
        var revision = lectura.Headers.ETag!.ToString();
        var dto = ConvertirSolicitudEditor(editor);
        var comida = dto.Comidas![0]!;
        var reemplazo = comida.Menus![1]! with { EsPredeterminado = true };
        var baja = dto with { Comidas = [comida with { Menus = [reemplazo] }] };

        using var previaHttp = await cliente.PostAsJsonAsync($"{ubicacion}/previsualizar", baja);
        Assert.Equal(HttpStatusCode.OK, previaHttp.StatusCode);
        var previa = (await previaHttp.Content.ReadFromJsonAsync<PrevisualizacionDietaEditorDto>())!;
        Assert.Equal(new EliminacionDietaEditorDto("Menu", principal.Id, 1), Assert.Single(previa.EliminacionesRequeridas));
        using var sinConfirmar = await EnviarGuardadoEditorAsync(cliente, ubicacion, revision, baja);
        Assert.Equal(HttpStatusCode.Conflict, sinConfirmar.StatusCode);
        var errores = await LeerJsonAsync(sinConfirmar);
        Assert.Equal(1, errores.GetProperty("eliminacionesRequeridas")[0].GetProperty("cantidadAlternativas").GetInt32());

        using var confirmada = await EnviarGuardadoEditorAsync(cliente, ubicacion, revision, baja with
        {
            EliminacionesConfirmadas = [new("Menu", principal.Id)]
        });
        Assert.Equal(HttpStatusCode.OK, confirmada.StatusCode);
        var guardada = (await confirmada.Content.ReadFromJsonAsync<DietaEditorDto>())!;
        Assert.Equal(reemplazo.Id, Assert.Single(Assert.Single(guardada.Comidas).Menus).Id);
        Assert.Equal(80m, guardada.Dieta.Totales.Calorias);
        using var alcance = factory.Services.CreateScope();
        var context = alcance.ServiceProvider.GetRequiredService<NutriAppDbContext>();
        Assert.False(await context.AlternativasItemsComidas.AnyAsync(a => a.Id == alternativaId));
        Assert.False(await context.ItemsOpcionesComidas.AnyAsync(i => i.Id == principal.Items[0].Id));
    }

    [Fact]
    public async Task EditorDietas_RechazaPacientesAjenosIdsCruzadosYUnidadesInvalidas()
    {
        await using var factory = new ApiPruebasFactory();
        var e = await CrearEscenarioAsync(factory);
        var (alimento, otroAlimento) = await CrearCatalogoEditorAsync(factory, e.NutricionistaId);
        using var cliente = CrearCliente(factory, e.TokenNutricionista);
        var ruta = $"/api/pacientes/{e.PacienteId}/dietas/editor";
        var dto = SolicitudEditor(alimento, otroAlimento);
        using var ajena = await cliente.PostAsJsonAsync($"/api/pacientes/{e.PacienteAjenoId}/dietas/editor/previsualizar", dto);
        Assert.Equal(HttpStatusCode.NotFound, ajena.StatusCode);
        using var altaAjena = await cliente.PostAsJsonAsync($"/api/pacientes/{e.PacienteAjenoId}/dietas/editor", dto);
        Assert.Equal(HttpStatusCode.NotFound, altaAjena.StatusCode);

        var comida = dto.Comidas![0]!;
        var menu = comida.Menus![0]!;
        var unidadInvalida = dto with { Comidas = [comida with
        {
            Menus = [menu with { Items = [menu.Items![0]! with { UnidadMedida = "Mililitros" }] }]
        }] };
        using var invalida = await cliente.PostAsJsonAsync(ruta, unidadInvalida);
        Assert.Equal(HttpStatusCode.BadRequest, invalida.StatusCode);
        var error = await LeerJsonAsync(invalida);
        Assert.Equal(
            "comidas[0].menus[0].items[0].unidadMedida",
            error.GetProperty("errores")[0].GetProperty("campo").GetString()
        );

        using var alta = await cliente.PostAsJsonAsync(ruta, dto);
        Assert.Equal(HttpStatusCode.Created, alta.StatusCode);
        var editor = (await alta.Content.ReadFromJsonAsync<DietaEditorDto>())!;
        Assert.Equal(2, editor.Dieta.Version);
        var edicion = ConvertirSolicitudEditor(editor);
        var primeraComida = edicion.Comidas![0]!;
        var primerMenu = primeraComida.Menus![0]!;
        var segundoMenu = primeraComida.Menus[1]!;
        var idsCruzados = edicion with { Comidas = [primeraComida with
        {
            Menus = [primerMenu with { Items = segundoMenu.Items }, segundoMenu with { Items = primerMenu.Items }]
        }] };
        var ubicacion = alta.Headers.Location!;
        using var cruzados = await EnviarGuardadoEditorAsync(cliente, ubicacion, alta.Headers.ETag!.ToString(), idsCruzados);
        Assert.Equal(HttpStatusCode.BadRequest, cruzados.StatusCode);
        using var sinCambios = await cliente.GetAsync(ubicacion);
        Assert.Equal(alta.Headers.ETag, sinCambios.Headers.ETag);
    }

    [Fact]
    public async Task EditorDietas_CambioDeCatalogoInvalidaRevisionYRecalcula()
    {
        await using var factory = new ApiPruebasFactory();
        var e = await CrearEscenarioAsync(factory);
        var (alimento, otroAlimento) = await CrearCatalogoEditorAsync(factory, e.NutricionistaId);
        using var cliente = CrearCliente(factory, e.TokenNutricionista);
        using var alta = await cliente.PostAsJsonAsync(
            $"/api/pacientes/{e.PacienteId}/dietas/editor", SolicitudEditor(alimento, otroAlimento)
        );
        Assert.Equal(HttpStatusCode.Created, alta.StatusCode);
        var editor = (await alta.Content.ReadFromJsonAsync<DietaEditorDto>())!;
        var dto = ConvertirSolicitudEditor(editor);
        var ruta = alta.Headers.Location!;
        using (var alcance = factory.Services.CreateScope())
        {
            var context = alcance.ServiceProvider.GetRequiredService<NutriAppDbContext>();
            var catalogo = await context.Alimentos.SingleAsync(a => a.Id == alimento);
            catalogo.CantidadBase = 200m;
            await context.SaveChangesAsync();
        }

        using var vieja = await EnviarGuardadoEditorAsync(cliente, ruta, alta.Headers.ETag!.ToString(), dto);
        Assert.Equal(HttpStatusCode.PreconditionFailed, vieja.StatusCode);
        using var lectura = await cliente.GetAsync(ruta);
        var vigente = (await lectura.Content.ReadFromJsonAsync<DietaEditorDto>())!;
        Assert.NotEqual(alta.Headers.ETag, lectura.Headers.ETag);
        Assert.Equal(editor.Dieta.FechaActualizacion, vigente.Dieta.FechaActualizacion);
        Assert.Equal(100.25m, vigente.Dieta.Totales.Calorias);

        using var previaHttp = await cliente.PostAsJsonAsync($"{ruta}/previsualizar", dto);
        Assert.Equal(HttpStatusCode.OK, previaHttp.StatusCode);
        var previa = (await previaHttp.Content.ReadFromJsonAsync<PrevisualizacionDietaEditorDto>())!;
        Assert.Equivalent(vigente.Dieta.Totales, previa.Totales, strict: true);
    }

    private static GuardarDietaEditorDto SolicitudEditor(int alimento, int otroAlimento) => new(
        "Plan para guardar", null, new DateOnly(2026, 12, 14), null, "Observación",
        new(1800m, 100m, null, null),
        [
            new(null, "Desayuno", "Desayuno", 10, null, new(450m, null, null, null),
            [
                new(null, "Menú 1", 1, true, null, [new(null, alimento, 100.25m, "Gramos", 1, null)]),
                new(null, "Menú 2", 2, false, null, [new(null, otroAlimento, 100m, "Gramos", 1, null)])
            ])
        ],
        []
    );

    private static GuardarDietaEditorDto ConvertirSolicitudEditor(DietaEditorDto editor) => new(
        editor.Dieta.Nombre, editor.Dieta.Descripcion, editor.Dieta.FechaInicio,
        editor.Dieta.FechaFin, editor.Dieta.ObservacionesGenerales,
        new(editor.Dieta.ObjetivoCalorias, editor.Dieta.ObjetivoProteinas,
            editor.Dieta.ObjetivoCarbohidratos, editor.Dieta.ObjetivoGrasas),
        editor.Comidas.Select(c => new GuardarComidaEditorDto(
            c.Id, c.Tipo, c.Nombre, c.Orden, c.Observaciones,
            new(c.ObjetivoCalorias, c.ObjetivoProteinas, c.ObjetivoCarbohidratos, c.ObjetivoGrasas),
            c.Menus.Select(m => new GuardarMenuEditorDto(
                m.Id, m.Nombre, m.Orden, m.EsPredeterminado, m.Observaciones,
                m.Items.Select(i => new GuardarItemMenuEditorDto(
                    i.Id, i.AlimentoId, i.Cantidad, i.UnidadMedida, i.Orden, i.Indicaciones
                )).ToArray()
            )).ToArray()
        )).ToArray(),
        []
    );

    private static async Task<HttpResponseMessage> EnviarGuardadoEditorAsync(
        HttpClient cliente, Uri ubicacion, string revision, GuardarDietaEditorDto dto
    )
    {
        using var solicitud = new HttpRequestMessage(HttpMethod.Put, ubicacion) { Content = JsonContent.Create(dto) };
        solicitud.Headers.IfMatch.ParseAdd(revision);
        return await cliente.SendAsync(solicitud);
    }

    private static async Task<(int, int)> CrearCatalogoEditorAsync(ApiPruebasFactory factory, int nutricionistaId)
    {
        using var alcance = factory.Services.CreateScope();
        var context = alcance.ServiceProvider.GetRequiredService<NutriAppDbContext>();
        var categoria = new CategoriaAlimento { NutricionistaId = nutricionistaId, Nombre = "Catálogo de prueba" };
        var alimento = new Alimento
        {
            NutricionistaId = nutricionistaId, Categoria = categoria, Nombre = "Alimento principal",
            CantidadBase = 100m, UnidadBase = UnidadMedida.Gramos, Calorias = 200m, Carbohidratos = 0m, Grasas = 10m
        };
        var otroAlimento = new Alimento
        {
            NutricionistaId = nutricionistaId, Categoria = categoria, Nombre = "Otro alimento",
            CantidadBase = 100m, UnidadBase = UnidadMedida.Gramos,
            Calorias = 80m, Proteinas = 2m, Carbohidratos = 7m, Grasas = 6m
        };
        context.AddRange(alimento, otroAlimento);
        await context.SaveChangesAsync();
        return (alimento.Id, otroAlimento.Id);
    }

    private static async Task<int> AgregarAlternativaEditorAsync(
        ApiPruebasFactory factory, int nutricionistaId, int dietaId, int itemId, int alimentoId
    )
    {
        using var alcance = factory.Services.CreateScope();
        var context = alcance.ServiceProvider.GetRequiredService<NutriAppDbContext>();
        var seccion = await context.SeccionesComidas.SingleAsync(s => s.Comida.DietaId == dietaId);
        seccion.Observaciones = "Indicaciones avanzadas";
        var alternativa = new AlternativaItemComida
        {
            ItemOpcionComidaId = itemId, AlimentoId = alimentoId,
            GrupoEquivalencia = new GrupoEquivalencia { NutricionistaId = nutricionistaId, Nombre = "Grupo de prueba" },
            Activa = false
        };
        context.AddRange(alternativa, new HidratacionDieta { DietaId = dietaId, MililitrosDiarios = 2300 });
        await context.SaveChangesAsync();
        return alternativa.Id;
    }
}
