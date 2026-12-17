using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NutriApi.DTOs.Dietas;
using NutriApi.DTOs.PlanPaciente;
using NutriApi.DTOs.PlantillasDietas;
using NutriApi.Services.CatalogoInicial;
using NutriApi.Services.Dietas;
using NutriApi.Services.PlantillasIniciales;
using NutriApi.Tests.Infraestructura;
using NutriApp.Data;
using NutriApp.Enums;
using NutriApp.Enums.Alimentos;
using NutriApp.Models.Alimentos;
using NutriApp.Models.Dietas;

namespace NutriApi.Tests.Integracion.Auth;

public partial class AutorizacionHttpTests
{
    [Fact]
    public async Task ParidadDietas_PlantillaCapturadaSeDuplicaYAplicaConMenusDelEditor()
    {
        await using var factory = new ApiPruebasFactory();
        var escenario = await CrearEscenarioAsync(factory);
        var (alimento, segundo) = await CrearCatalogoEditorAsync(factory, escenario.NutricionistaId);
        using var cliente = CrearCliente(factory, escenario.TokenNutricionista);
        var dto = SolicitudEditor(alimento, segundo);
        var comida = dto.Comidas![0]!;
        var menu = comida.Menus![0]!;
        dto = dto with
        {
            Comidas = [comida with { Orden = 0, Menus =
            [
                menu with { Orden = 0, Nombre = null, Items = [menu.Items![0]! with { Cantidad = 1000000.05m, Orden = 0 }] },
                comida.Menus[1]! with { Orden = 101 }
            ] }]
        };

        var origen = await CrearDietaParaParidadAsync(cliente, escenario.PacienteId, dto);
        var item = origen.Comidas[0].Menus[0].Items[0];
        var alternativaInactiva = await SembrarAlternativasParaParidadAsync(
            factory, escenario.NutricionistaId, item.Id, alimento, segundo
        );
        var rutaOrigen = $"/api/pacientes/{escenario.PacienteId}/dietas/{origen.Dieta.Id}";
        await GuardarComplementosParaParidadAsync(cliente, rutaOrigen);
        origen = await cliente.GetFromJsonAsync<DietaEditorDto>($"{rutaOrigen}/editor")
            ?? throw new InvalidOperationException();

        var plantilla = await EnviarParaParidadAsync<PlantillaDietaDetalleDto>(
            cliente, HttpMethod.Post, $"/api/plantillas-dietas/desde-dieta/{escenario.PacienteId}/{origen.Dieta.Id}",
            new { nombre = "Plantilla capturada", descripcion = "Reutilizable" }
        );
        var recuperada = await cliente.GetFromJsonAsync<PlantillaDietaDetalleDto>($"/api/plantillas-dietas/{plantilla.Id}");
        Assert.Equivalent(plantilla.Contenido, recuperada!.Contenido, strict: true);
        Assert.Equal("Menú 1", plantilla.Contenido.Comidas[0].Secciones[0].Opciones[0].Nombre);

        var duplicada = await EnviarParaParidadAsync<PlantillaDietaDetalleDto>(
            cliente, HttpMethod.Post, $"/api/plantillas-dietas/{plantilla.Id}/duplicar"
        );
        Assert.NotEqual(plantilla.Id, duplicada.Id);
        Assert.Equivalent(plantilla.Contenido, duplicada.Contenido, strict: true);

        using var ajeno = await cliente.PostAsync($"/api/plantillas-dietas/{duplicada.Id}/aplicar-a/{escenario.PacienteAjenoId}", null);
        Assert.Equal(HttpStatusCode.NotFound, ajeno.StatusCode);
        var destinoId = escenario.OtroPacientePropioId;
        var aplicada = await EnviarParaParidadAsync<DietaDetalleDto>(
            cliente, HttpMethod.Post, $"/api/plantillas-dietas/{duplicada.Id}/aplicar-a/{destinoId}"
        );
        var editor = await cliente.GetFromJsonAsync<DietaEditorDto>($"/api/pacientes/{destinoId}/dietas/{aplicada.Id}/editor");
        Assert.NotNull(editor);
        Assert.Equal("Simple", editor.Modo);
        Assert.Equal("Borrador", editor.Dieta.Estado);
        Assert.Equal(destinoId, editor.Dieta.PacienteId);
        Assert.Equal(2, editor.Dieta.Version);
        Assert.Equal(origen.Dieta.ObjetivoCalorias, editor.Dieta.ObjetivoCalorias);
        Assert.Equal(origen.Comidas[0].ObjetivoCalorias, editor.Comidas[0].ObjetivoCalorias);
        Assert.Equivalent(origen.Dieta.Totales, editor.Dieta.Totales, strict: true);
        Assert.Equal(0, editor.Comidas[0].Orden);
        Assert.Equal(101, editor.Comidas[0].Menus[1].Orden);
        var aplicado = editor.Comidas[0].Menus[0].Items[0];
        Assert.NotEqual(item.Id, aplicado.Id);
        Assert.Equal(1000000.05m, aplicado.Cantidad);
        Assert.Equal("Gramos", aplicado.UnidadMedida);
        Assert.Contains(aplicado.Alternativas, a => a.AlimentoId == alternativaInactiva && !a.Activa);
        Assert.Contains(aplicado.Alternativas, a => a.AlimentoId == segundo && a.Activa);
        Assert.Equal(origen.Hidratacion!.MililitrosDiarios, editor.Hidratacion!.MililitrosDiarios);
        Assert.Equal(origen.Suplementacion!.Items[0].Indicaciones, editor.Suplementacion!.Items[0].Indicaciones);
    }

    [Fact]
    public async Task ParidadDietas_DuplicaYCopiaIdsIndependientesYConservaPlanActivoYPdf()
    {
        await using var factory = new ApiPruebasFactory();
        var escenario = await CrearEscenarioAsync(factory);
        var (alimento, segundo) = await CrearCatalogoEditorAsync(factory, escenario.NutricionistaId);
        using var cliente = CrearCliente(factory, escenario.TokenNutricionista);
        var dto = SolicitudEditor(alimento, segundo);
        var comidaSinNombreDeMenu = dto.Comidas![0]!;
        dto = dto with { Comidas = [comidaSinNombreDeMenu with
        {
            Menus = [comidaSinNombreDeMenu.Menus![0]! with { Nombre = null }, comidaSinNombreDeMenu.Menus[1]]
        }] };
        var origen = await CrearDietaParaParidadAsync(cliente, escenario.PacienteId, dto);
        var ruta = $"/api/pacientes/{escenario.PacienteId}/dietas/{origen.Dieta.Id}";
        var comidaOrigen = origen.Comidas[0];
        var menuOrigen = comidaOrigen.Menus[0];
        var itemOrigen = menuOrigen.Items[0];
        await SembrarAlternativasParaParidadAsync(factory, escenario.NutricionistaId, itemOrigen.Id, alimento, segundo);
        await GuardarComplementosParaParidadAsync(cliente, ruta);

        using var revisionHttp = await cliente.GetAsync($"{ruta}/editor");
        origen = (await revisionHttp.Content.ReadFromJsonAsync<DietaEditorDto>())!;
        var revision = revisionHttp.Headers.ETag!.ToString();
        await EnviarParaParidadAsync<HidratacionDietaDto>(
            cliente, HttpMethod.Put, $"{ruta}/complementos/hidratacion", new { mililitrosDiarios = 2600 }
        );
        using var obsoleta = await EnviarGuardadoEditorAsync(
            cliente, new Uri($"{ruta}/editor", UriKind.Relative), revision, ConvertirSolicitudEditor(origen)
        );
        Assert.Equal(HttpStatusCode.PreconditionFailed, obsoleta.StatusCode);

        using var actualHttp = await cliente.GetAsync($"{ruta}/editor");
        var actual = (await actualHttp.Content.ReadFromJsonAsync<DietaEditorDto>())!;
        var hidratacion = actual.Hidratacion!;
        var suplemento = Assert.Single(actual.Suplementacion!.Items);
        var menu = actual.Comidas[0].Menus[0];
        var editada = ConvertirSolicitudEditor(actual);
        var comidaDto = editada.Comidas![0]!;
        var menuDto = comidaDto.Menus![0]!;
        editada = editada with { Comidas = [comidaDto with
        {
            Menus = [menuDto with { Items = [menuDto.Items![0]! with { Cantidad = 150.25m, Indicaciones = "Pesar cocido" }] },
                comidaDto.Menus[1]]
        }] };
        using var respuestaGuardado = await EnviarGuardadoEditorAsync(
            cliente, new Uri($"{ruta}/editor", UriKind.Relative), actualHttp.Headers.ETag!.ToString(), editada
        );
        Assert.Equal(HttpStatusCode.OK, respuestaGuardado.StatusCode);
        var guardada = (await respuestaGuardado.Content.ReadFromJsonAsync<DietaEditorDto>())!;
        Assert.Equal(hidratacion.Id, guardada.Hidratacion!.Id);
        Assert.Equal(2600, guardada.Hidratacion.MililitrosDiarios);
        Assert.Equal(suplemento.Id, guardada.Suplementacion!.Items[0].Id);
        Assert.Equal(menu.Items[0].Id, guardada.Comidas[0].Menus[0].Items[0].Id);
        Assert.Equivalent(menu.Items[0].Alternativas, guardada.Comidas[0].Menus[0].Items[0].Alternativas, strict: true);

        var destinos = new[]
        {
            (escenario.PacienteId, 3, $"{ruta}/duplicar"),
            (escenario.OtroPacientePropioId, 2, $"{ruta}/copiar-a/{escenario.OtroPacientePropioId}")
        };
        foreach (var (paciente, version, operacion) in destinos)
        {
            var copia = await EnviarParaParidadAsync<DietaDetalleDto>(cliente, HttpMethod.Post, operacion);
            Assert.Equal(paciente, copia.PacienteId);
            Assert.Equal(version, copia.Version);
            Assert.NotEqual(origen.Dieta.Id, copia.Id);
            Assert.Equal("Borrador", copia.Estado);
            var editor = await cliente.GetFromJsonAsync<DietaEditorDto>($"/api/pacientes/{paciente}/dietas/{copia.Id}/editor");
            Assert.NotNull(editor);
            Assert.Equal("Simple", editor.Modo);
            Assert.Equal(guardada.Dieta.ObservacionesGenerales, copia.ObservacionesGenerales);
            Assert.Equal(guardada.Dieta.ObjetivoProteinas, copia.ObjetivoProteinas);
            Assert.Equivalent(guardada.Dieta.Totales, editor.Dieta.Totales, strict: true);
            var comida = Assert.Single(editor.Comidas);
            Assert.NotEqual(comidaOrigen.Id, comida.Id);
            Assert.Equal(origen.Comidas[0].Menus.Select(m => m.Orden), comida.Menus.Select(m => m.Orden));
            Assert.NotEqual(menuOrigen.Id, comida.Menus[0].Id);
            var item = Assert.Single(comida.Menus[0].Items);
            Assert.NotEqual(itemOrigen.Id, item.Id);
            Assert.Equal("Pesar cocido", item.Indicaciones);
            Assert.Equal(150.25m, item.Cantidad);
            Assert.Equal("Gramos", item.UnidadMedida);
            var alternativas = guardada.Comidas[0].Menus[0].Items[0].Alternativas;
            Assert.Equal(alternativas.Select(a => (a.AlimentoId, a.GrupoEquivalenciaId, a.Activa)),
                item.Alternativas.Select(a => (a.AlimentoId, a.GrupoEquivalenciaId, a.Activa)));
            Assert.DoesNotContain(item.Alternativas, a => alternativas.Any(b => b.Id == a.Id));
            Assert.NotEqual(hidratacion.Id, editor.Hidratacion!.Id);
            Assert.Equal(2600, editor.Hidratacion.MililitrosDiarios);
            Assert.NotEqual(suplemento.Id, editor.Suplementacion!.Items[0].Id);
            Assert.Equal(suplemento.Indicaciones, editor.Suplementacion.Items[0].Indicaciones);
        }

        using var copiaAjena = await cliente.PostAsync($"{ruta}/copiar-a/{escenario.PacienteAjenoId}", null);
        Assert.Equal(HttpStatusCode.NotFound, copiaAjena.StatusCode);

        var activada = await EnviarParaParidadAsync<DietaDetalleDto>(cliente, HttpMethod.Patch, $"{ruta}/activar");
        Assert.Equal("Activa", activada.Estado);
        Assert.Equivalent(guardada.Dieta.Totales, activada.Totales, strict: true);
        using var pacienteCliente = CrearCliente(factory, escenario.TokenPaciente);
        var plan = await pacienteCliente.GetFromJsonAsync<MiPlanDto>("/api/paciente/mi-plan");
        Assert.NotNull(plan);
        Assert.Equal(activada.Id, plan.Id);
        Assert.Equal(300.50m, plan.Totales.Calorias);
        Assert.Null(plan.Totales.Proteinas);
        Assert.Equal(0m, plan.Totales.Carbohidratos);
        Assert.False(plan.Totales.EsCompleto);
        var comidaPlan = Assert.Single(plan.Comidas);
        Assert.Equal(guardada.Comidas[0].Totales.Calorias, comidaPlan.Totales.Calorias);
        var menusPlan = Assert.Single(comidaPlan.Secciones).Opciones;
        Assert.Equal("Menú 1", menusPlan[0].Nombre);
        Assert.Equal(80m, menusPlan[1].Totales.Calorias);
        var itemPlan = Assert.Single(menusPlan[0].Items);
        Assert.Equal("Pesar cocido", itemPlan.Indicaciones);
        Assert.Equal(150.25m, itemPlan.Cantidad);
        Assert.Equal("Gramos", itemPlan.UnidadMedida);
        Assert.Equal(segundo, Assert.Single(itemPlan.Alternativas).AlimentoId);
        Assert.Equal(2600, plan.Hidratacion!.MililitrosDiarios);
        Assert.Equal(suplemento.Indicaciones, plan.Suplementacion!.Items[0].Indicaciones);

        await ComprobarPdfParaParidadAsync(cliente, $"{ruta}/pdf");
        await ComprobarPdfParaParidadAsync(pacienteCliente, "/api/paciente/mi-plan/pdf");
        using var pdfAjeno = await cliente.GetAsync($"/api/pacientes/{escenario.PacienteAjenoId}/dietas/{escenario.DietaAjenaId}/pdf");
        using var pdfProfesionalComoPaciente = await pacienteCliente.GetAsync($"{ruta}/pdf");
        Assert.Equal(HttpStatusCode.NotFound, pdfAjeno.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, pdfProfesionalComoPaciente.StatusCode);

        using var revisionActivada = await cliente.GetAsync($"{ruta}/editor");
        var archivada = await EnviarParaParidadAsync<DietaDetalleDto>(cliente, HttpMethod.Patch, $"{ruta}/archivar");
        Assert.Equal("Archivada", archivada.Estado);
        using var despuesDeArchivar = await EnviarGuardadoEditorAsync(
            cliente, new Uri($"{ruta}/editor", UriKind.Relative), revisionActivada.Headers.ETag!.ToString(), editada
        );
        Assert.Equal(HttpStatusCode.PreconditionFailed, despuesDeArchivar.StatusCode);
        var editorArchivado = await cliente.GetFromJsonAsync<DietaEditorDto>($"{ruta}/editor");
        Assert.Equal("Simple", editorArchivado!.Modo);
        Assert.False(editorArchivado.Editable);
    }

    [Fact]
    public async Task ParidadDietas_CreacionGranularYCopiaAvanzadaSumanUnaOpcionPorSeccion()
    {
        await using var factory = new ApiPruebasFactory();
        var escenario = await CrearEscenarioAsync(factory);
        var (alimento, otro) = await CrearCatalogoEditorAsync(factory, escenario.NutricionistaId);
        using var cliente = CrearCliente(factory, escenario.TokenNutricionista);
        var rutaDietas = $"/api/pacientes/{escenario.PacienteId}/dietas";
        var dieta = await EnviarParaParidadAsync<DietaDetalleDto>(
            cliente, HttpMethod.Post, rutaDietas, new { nombre = "Plan avanzado", fechaInicio = "2026-12-14" }
        );
        var ruta = $"{rutaDietas}/{dieta.Id}";
        var comida = await EnviarParaParidadAsync<ComidaDetalleDto>(
            cliente, HttpMethod.Post, $"{ruta}/comidas", new { nombre = "Almuerzo", tipo = TipoComida.Almuerzo, orden = 1 }
        );
        var rutaComida = $"{ruta}/comidas/{comida.Id}";
        foreach (var (tipo, idAlimento, orden) in new[] { (TipoSeccionComida.Proteina, alimento, 1), (TipoSeccionComida.Vegetales, otro, 2) })
        {
            var seccion = await EnviarParaParidadAsync<SeccionComidaDto>(
                cliente, HttpMethod.Post, $"{rutaComida}/secciones", new { nombre = tipo.ToString(), tipo, orden }
            );
            var rutaOpciones = $"{rutaComida}/secciones/{seccion.Id}/opciones";
            var opcion = await EnviarParaParidadAsync<OpcionSeccionComidaDto>(
                cliente, HttpMethod.Post, rutaOpciones, new { nombre = "Principal", orden = 1, esPredeterminada = true }
            );
            await EnviarParaParidadAsync<ItemOpcionComidaDto>(
                cliente, HttpMethod.Post, $"{rutaOpciones}/{opcion.Id}/items",
                new { alimentoId = idAlimento, cantidad = 100m, unidadMedida = UnidadMedida.Gramos, orden = 1 }
            );
        }

        var editor = await cliente.GetFromJsonAsync<DietaEditorDto>($"{ruta}/editor");
        Assert.Equal("Avanzado", editor!.Modo);
        Assert.Equal("MultiplesSecciones", Assert.Single(editor.Incompatibilidades).Codigo);
        Assert.Equal(280m, editor.Dieta.Totales.Calorias);
        var copia = await EnviarParaParidadAsync<DietaDetalleDto>(
            cliente, HttpMethod.Post, $"{ruta}/copiar-a/{escenario.OtroPacientePropioId}"
        );
        var duplicada = await cliente.GetFromJsonAsync<DietaEditorDto>(
            $"/api/pacientes/{escenario.OtroPacientePropioId}/dietas/{copia.Id}/editor"
        );
        Assert.Equal("Avanzado", duplicada!.Modo);
        Assert.Equal("MultiplesSecciones", Assert.Single(duplicada.Incompatibilidades).Codigo);
        Assert.Equivalent(editor.Dieta.Totales, duplicada.Dieta.Totales, strict: true);
    }

    [Fact]
    public async Task ParidadDietas_LasEscriturasGranularesInvalidanElEtag()
    {
        await using var factory = new ApiPruebasFactory();
        var escenario = await CrearEscenarioAsync(factory);
        var (alimento, segundo) = await CrearCatalogoEditorAsync(factory, escenario.NutricionistaId);
        using var cliente = CrearCliente(factory, escenario.TokenNutricionista);
        var dieta = await CrearDietaParaParidadAsync(cliente, escenario.PacienteId, SolicitudEditor(alimento, segundo));
        var comida = dieta.Comidas[0];
        var menu = comida.Menus[0];
        var item = menu.Items[0];
        int seccionId;
        using (var alcance = factory.Services.CreateScope())
        {
            var context = alcance.ServiceProvider.GetRequiredService<NutriAppDbContext>();
            seccionId = await context.SeccionesComidas.Where(s => s.ComidaId == comida.Id).Select(s => s.Id).SingleAsync();
            var origen = await context.Alimentos.FindAsync(alimento);
            origen!.Proteinas = 5m;
            await context.SaveChangesAsync();
        }
        await SembrarAlternativasParaParidadAsync(factory, escenario.NutricionistaId, item.Id, alimento, segundo);
        var ruta = $"/api/pacientes/{escenario.PacienteId}/dietas/{dieta.Dieta.Id}";
        var rutaComida = $"{ruta}/comidas/{comida.Id}";
        var rutaItem = $"{rutaComida}/secciones/{seccionId}/opciones/{menu.Id}/items/{item.Id}";
        var uri = new Uri($"{ruta}/editor", UriKind.Relative);
        using var inicial = await cliente.GetAsync(uri);
        var revision = inicial.Headers.ETag!.ToString();
        var contenido = (await inicial.Content.ReadFromJsonAsync<DietaEditorDto>())!;
        var alternativa = Assert.Single(contenido.Comidas[0].Menus[0].Items[0].Alternativas, a => a.Activa);
        var rutaAlternativa = $"{rutaItem}/alternativas/{alternativa.Id}";
        (HttpMethod Metodo, string Ruta, object? Dto)[] cambios =
        [
            (HttpMethod.Put, $"{ruta}/objetivos-nutricionales", new { objetivoCalorias = 2200m }),
            (HttpMethod.Put, $"{ruta}/complementos/suplementacion", new { observacionesGenerales = "Pauta actualizada" }),
            (HttpMethod.Put, rutaItem, new { alimentoId = alimento, cantidad = 100m, unidadMedida = UnidadMedida.Gramos, orden = 1 }),
            (HttpMethod.Patch, $"{rutaAlternativa}/desactivar", null),
            (HttpMethod.Patch, $"{rutaAlternativa}/activar", null),
            (HttpMethod.Post, $"{rutaComida}/items/{item.Id}/aplicar-sustitucion", new
            {
                alimentoDestinoId = segundo, grupoEquivalenciaId = alternativa.GrupoEquivalenciaId,
                alimentoOrigenEsperadoId = alimento, cantidadOrigenEsperada = 100m,
                unidadOrigenEsperada = "Gramos", cantidadDestinoEsperada = 250m
            })
        ];

        foreach (var (metodo, endpoint, dto) in cambios)
        {
            await EnviarParaParidadAsync<System.Text.Json.JsonElement>(cliente, metodo, endpoint, dto);
            using var guardadoVencido = await EnviarGuardadoEditorAsync(cliente, uri, revision, ConvertirSolicitudEditor(contenido));
            Assert.Equal(HttpStatusCode.PreconditionFailed, guardadoVencido.StatusCode);
            using var nuevaLectura = await cliente.GetAsync(uri);
            revision = nuevaLectura.Headers.ETag!.ToString();
            contenido = (await nuevaLectura.Content.ReadFromJsonAsync<DietaEditorDto>())!;
        }

        var sustituido = contenido.Comidas[0].Menus[0].Items[0];
        Assert.Equal(item.Id, sustituido.Id);
        Assert.Equal(segundo, sustituido.AlimentoId);
        Assert.Equal(250m, sustituido.Cantidad);
        Assert.Equal(2, sustituido.Alternativas.Count);
        Assert.All(sustituido.Alternativas, a => Assert.False(a.Activa));
        Assert.Equal(200m, contenido.Dieta.Totales.Calorias);
    }

    [Fact]
    public async Task ParidadDietas_ActivacionProgramadaRespetaElCicloDeVida()
    {
        await using var factory = new ApiPruebasFactory();
        var escenario = await CrearEscenarioAsync(factory);
        var (alimento, segundo) = await CrearCatalogoEditorAsync(factory, escenario.NutricionistaId);
        using var cliente = CrearCliente(factory, escenario.TokenNutricionista);
        var dieta = await CrearDietaParaParidadAsync(cliente, escenario.PacienteId, SolicitudEditor(alimento, segundo));
        var ruta = $"/api/pacientes/{escenario.PacienteId}/dietas/{dieta.Dieta.Id}";
        var fecha = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(3));
        var programada = await EnviarParaParidadAsync<DietaDetalleDto>(
            cliente, HttpMethod.Put, $"{ruta}/programar-activacion", new { fechaActivacion = fecha }
        );
        Assert.Equal(fecha, programada.FechaActivacionProgramada);
        Assert.Equal("Borrador", programada.Estado);
        var cancelada = await EnviarParaParidadAsync<DietaDetalleDto>(
            cliente, HttpMethod.Delete, $"{ruta}/programar-activacion"
        );
        Assert.Null(cancelada.FechaActivacionProgramada);
        using var alcance = factory.Services.CreateScope();
        var context = alcance.ServiceProvider.GetRequiredService<NutriAppDbContext>();
        var borrador = await context.Dietas.FindAsync(dieta.Dieta.Id);
        borrador!.FechaActivacionProgramada = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-1));
        await context.SaveChangesAsync();

        var service = alcance.ServiceProvider.GetRequiredService<IDietaService>();
        Assert.Equal(1, await service.ProcesarActivacionesProgramadasAsync());
        var editor = await cliente.GetFromJsonAsync<DietaEditorDto>($"{ruta}/editor");
        Assert.Equal("Simple", editor!.Modo);
        Assert.Equal("Activa", editor.Dieta.Estado);
        Assert.Null(editor.Dieta.FechaActivacionProgramada);
        var anterior = await cliente.GetFromJsonAsync<DietaDetalleDto>($"/api/pacientes/{escenario.PacienteId}/dietas/{escenario.DietaId}");
        Assert.Equal("Archivada", anterior!.Estado);
    }

    [Fact]
    public async Task ParidadDietas_LasCincoPlantillasInicialesSeImportanAplicanYAbrenEnSimple()
    {
        await using var factory = new ApiPruebasFactory();
        var escenario = await CrearEscenarioAsync(factory);
        using var cliente = CrearCliente(factory, escenario.TokenNutricionista);
        using (var alcance = factory.Services.CreateScope())
        {
            var context = alcance.ServiceProvider.GetRequiredService<NutriAppDbContext>();
            var plantillas = alcance.ServiceProvider.GetRequiredService<PlantillasInicialesProvider>().Obtener();
            var ids = plantillas.SelectMany(p => p.Contenido.Comidas)
                .SelectMany(c => c.Secciones).SelectMany(s => s.Opciones).SelectMany(o => o.Items)
                .Select(i => i.AlimentoCodigo).ToHashSet();
            var catalogo = alcance.ServiceProvider.GetRequiredService<CatalogoInicialProvider>().Obtener();
            var categoria = new CategoriaAlimento { NutricionistaId = escenario.NutricionistaId, Nombre = "Catálogo de prueba" };
            context.Alimentos.AddRange(catalogo.Alimentos.Where(a => ids.Contains(a.Codigo)).Select(a => new Alimento
            {
                NutricionistaId = escenario.NutricionistaId, Categoria = categoria, Nombre = a.Nombre,
                UnidadBase = Enum.Parse<UnidadMedida>(a.UnidadBase), CantidadBase = a.CantidadBase,
                Calorias = a.Calorias, Proteinas = a.Proteinas, Carbohidratos = a.Carbohidratos, Grasas = a.Grasas
            }));
            await context.SaveChangesAsync();
        }

        using var importacion = await cliente.PostAsync("/api/plantillas-iniciales/inicializar", null);
        Assert.Equal(HttpStatusCode.OK, importacion.StatusCode);
        var plantillasImportadas = await cliente.GetFromJsonAsync<List<PlantillaDietaListadoDto>>("/api/plantillas-dietas");
        Assert.Equal(5, plantillasImportadas!.Count);
        foreach (var plantilla in plantillasImportadas)
        {
            var dieta = await EnviarParaParidadAsync<DietaDetalleDto>(
                cliente, HttpMethod.Post, $"/api/plantillas-dietas/{plantilla.Id}/aplicar-a/{escenario.PacienteId}"
            );
            var editor = await cliente.GetFromJsonAsync<DietaEditorDto>(
                $"/api/pacientes/{escenario.PacienteId}/dietas/{dieta.Id}/editor"
            );
            Assert.Equal("Simple", editor!.Modo);
            Assert.Equal(plantilla.ObjetivoCalorias, editor.Dieta.ObjetivoCalorias);
            Assert.Equal(4, editor.Comidas.Count);
            Assert.All(editor.Comidas, c =>
            {
                Assert.Equal(2, c.Menus.Count);
                Assert.Single(c.Menus, m => m.EsPredeterminado);
            });
            Assert.Equivalent(dieta.Totales, editor.Dieta.Totales, strict: true);
        }
    }

    private static async Task<DietaEditorDto> CrearDietaParaParidadAsync(HttpClient cliente, int pacienteId, GuardarDietaEditorDto dto)
    {
        using var respuesta = await cliente.PostAsJsonAsync($"/api/pacientes/{pacienteId}/dietas/editor", dto);
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        return (await respuesta.Content.ReadFromJsonAsync<DietaEditorDto>())!;
    }

    private static async Task<T> EnviarParaParidadAsync<T>(HttpClient cliente, HttpMethod metodo, string ruta, object? dto = null)
    {
        using var solicitud = new HttpRequestMessage(metodo, ruta);
        if (dto is not null)
        {
            solicitud.Content = JsonContent.Create(dto);
        }
        using var respuesta = await cliente.SendAsync(solicitud);
        Assert.True(respuesta.IsSuccessStatusCode, $"{(int)respuesta.StatusCode} {await respuesta.Content.ReadAsStringAsync()}");
        return (await respuesta.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task<int> SembrarAlternativasParaParidadAsync(
        ApiPruebasFactory factory, int nutricionistaId, int itemId, int origenId, int activoId
    )
    {
        using var alcance = factory.Services.CreateScope();
        var context = alcance.ServiceProvider.GetRequiredService<NutriAppDbContext>();
        var origen = await context.Alimentos.SingleAsync(a => a.Id == origenId);
        var inactivo = new Alimento
        {
            NutricionistaId = nutricionistaId, CategoriaAlimentoId = origen.CategoriaAlimentoId,
            Nombre = "Alternativa histórica", CantidadBase = 100, UnidadBase = UnidadMedida.Gramos, Activo = false
        };
        var grupo = new GrupoEquivalencia { NutricionistaId = nutricionistaId, Nombre = "Energía", Criterio = CriterioEquivalencia.Calorias };
        context.AddRange(
            new EquivalenciaAlimento { AlimentoId = origenId, GrupoEquivalencia = grupo },
            new EquivalenciaAlimento { AlimentoId = activoId, GrupoEquivalencia = grupo },
            new AlternativaItemComida { ItemOpcionComidaId = itemId, AlimentoId = activoId, GrupoEquivalencia = grupo },
            new AlternativaItemComida { ItemOpcionComidaId = itemId, Alimento = inactivo, GrupoEquivalencia = grupo, Activa = false }
        );
        await context.SaveChangesAsync();
        return inactivo.Id;
    }

    private static async Task GuardarComplementosParaParidadAsync(HttpClient cliente, string rutaDieta)
    {
        await EnviarParaParidadAsync<HidratacionDietaDto>(
            cliente, HttpMethod.Put, $"{rutaDieta}/complementos/hidratacion", new { mililitrosDiarios = 2500, observaciones = "Distribuir" }
        );
        await EnviarParaParidadAsync<SuplementacionDietaDto>(
            cliente, HttpMethod.Put, $"{rutaDieta}/complementos/suplementacion", new { observacionesGenerales = "Suplementos de prueba" }
        );
        await EnviarParaParidadAsync<ItemSuplementacionDto>(
            cliente, HttpMethod.Post, $"{rutaDieta}/complementos/suplementacion/items",
            new { nombre = "Suplemento", cantidad = 2.5m, unidad = "Gramos", momento = "Mañana", indicaciones = "Con agua", orden = 1 }
        );
    }

    private static async Task ComprobarPdfParaParidadAsync(HttpClient cliente, string ruta)
    {
        using var respuesta = await cliente.GetAsync(ruta);
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Equal("application/pdf", respuesta.Content.Headers.ContentType?.MediaType);
        var bytes = await respuesta.Content.ReadAsByteArrayAsync();
        Assert.True(bytes.Length > 100);
        Assert.True(bytes.AsSpan().StartsWith("%PDF-"u8));
    }
}
