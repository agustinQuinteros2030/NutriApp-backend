using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NutriApi.Configuracion;
using NutriApi.DTOs.Dietas;
using NutriApi.Services.InteligenciaArtificial;
using NutriApi.Tests.Infraestructura;
using NutriApp.Data;
using NutriApp.Models.Pacientes;

namespace NutriApi.Tests.Integracion.Auth;

public partial class AutorizacionHttpTests
{
    [Fact]
    public async Task PlanificacionGuardada_SinConfiguracionCreaDietaManualYDevuelveNull()
    {
        await using var factory = new ApiPruebasFactory();
        var e = await CrearEscenarioAsync(factory);
        var (alimento, otro) = await CrearCatalogoEditorAsync(factory, e.NutricionistaId);
        using var cliente = CrearCliente(factory, e.TokenNutricionista);
        using var alta = await cliente.PostAsJsonAsync($"/api/pacientes/{e.PacienteId}/dietas/editor", SolicitudEditor(alimento, otro));
        Assert.Equal(HttpStatusCode.Created, alta.StatusCode);
        var cuerpo = JsonNode.Parse(await alta.Content.ReadAsStringAsync())!.AsObject();
        Assert.True(cuerpo.ContainsKey("planificacionNutricional"));
        Assert.Null(cuerpo["planificacionNutricional"]);
        Assert.Equal(1800m, cuerpo["dieta"]!["objetivoCalorias"]!.GetValue<decimal>());
    }

    [Fact]
    public async Task PlanificacionGuardada_CalculaEnServidorVerificaReferenciaYLeeElSnapshotHistorico()
    {
        var proveedor = new ProveedorPlanificacionPrueba();
        await using var factory = new ApiPruebasFactory
        {
            Reloj = new RelojPlanificacion(),
            ConfigurarServiciosDePrueba = s =>
            {
                s.AddSingleton<IProveedorIA>(proveedor);
                s.AddKeyedSingleton<IProveedorIA>(SeguimientoIAOpciones.Seccion, proveedor);
            }
        };
        var e = await CrearEscenarioAsync(factory);
        var (alimento, otro) = await CrearCatalogoEditorAsync(factory, e.NutricionistaId);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<NutriAppDbContext>();
        var registro = new RegistroDiarioPaciente { PacienteId = e.PacienteId, Fecha = new(2026, 12, 15), PesoKg = 80m };
        db.RegistrosDiariosPacientes.Add(registro);
        await db.SaveChangesAsync();
        var solicitud = SolicitudPersistirPlan(alimento, otro) with
        {
            OperacionPlanificacionNutricional = "reemplazar",
            ReferenciaPesoPlanificacion = new(new(2026, 12, 15), "RegistroDiario", 80m)
        };
        var manipulada = JsonSerializerNode(solicitud);
        manipulada["planificacionNutricional"]!["resultados"] = JsonNode.Parse("""{"calorias":99999,"origen":"inventado"}""");
        manipulada["planificacionNutricional"]!["distribucion"]!["comidas"]![0]!["objetivoCaloricoKcal"] = 99999;
        using var cliente = CrearCliente(factory, e.TokenNutricionista);
        var ruta = $"/api/pacientes/{e.PacienteId}/dietas/editor";
        using var previa = await cliente.PostAsJsonAsync($"{ruta}/previsualizar", solicitud);
        previa.EnsureSuccessStatusCode();
        Assert.Empty(await db.PlanificacionesNutricionalesDietas.ToListAsync());
        using var alta = await cliente.PostAsJsonAsync(ruta, manipulada);
        var editor = await LeerPlanEditor(alta, HttpStatusCode.Created);
        var plan = Assert.IsType<PlanificacionNutricionalGuardadaDto>(editor.PlanificacionNutricional);
        Assert.Equal("completa", plan.Estado);
        Assert.Equal(2400m, editor.Dieta.ObjetivoCalorias);
        Assert.Equal(720m, editor.Comidas[0].ObjetivoCalorias);
        Assert.Equal(1680m, editor.Comidas[1].ObjetivoCalorias);
        Assert.Equal(120m, editor.Dieta.ObjetivoProteinas);
        Assert.Equal(300m, editor.Dieta.ObjetivoCarbohidratos);
        Assert.Equal("1", plan.Resultados!.ObjetivoCalorico!.VersionMetodoEnergetico);
        Assert.Equal(new MedicionPlanificacionDto(80m, new(2026, 12, 15), "RegistroDiario"), plan.PesoUtilizado);
        Assert.Equal(plan.PesoUtilizado, plan.PesoUtilizadoParaMacros);
        Assert.Equal(editor.Comidas.Select(c => $"comida:{c.Id}"), plan.Configuracion!.Distribucion!.Comidas!.Select(c => c!.Clave));
        Assert.Equal(editor.Comidas.Select(c => c.Id), plan.Comidas.Select(c => c.ComidaId));

        registro.PesoKg = 92m;
        var paciente = await db.Pacientes.FindAsync(e.PacienteId);
        paciente!.FechaNacimiento = new(2000, 1, 1);
        db.PerfilesPacientes.Add(new PerfilPaciente { PacienteId = e.PacienteId, PesoInicial = 90m, Altura = 1.92m });
        await db.SaveChangesAsync();
        var contexto = await cliente.GetFromJsonAsync<ContextoPlanificacionNutricionalDto>($"{RutaPlanificacion(e.PacienteId)}/contexto");
        Assert.Equal(92m, contexto!.PesoActual!.Valor);
        using var lectura = await cliente.GetAsync(alta.Headers.Location);
        var recuperada = await LeerPlanEditor(lectura);
        Assert.Equal(alta.Headers.ETag, lectura.Headers.ETag);
        Assert.Equivalent(plan, recuperada.PlanificacionNutricional, strict: true);
        using var referenciaVieja = await cliente.PostAsJsonAsync(ruta, solicitud);
        Assert.Equal(HttpStatusCode.BadRequest, referenciaVieja.StatusCode);
        Assert.Contains("ReferenciaPesoNoDisponible", await referenciaVieja.Content.ReadAsStringAsync());
        Assert.Single(await db.PlanificacionesNutricionalesDietas.ToListAsync());
        Assert.Empty(await db.OperacionesGeneracionIA.ToListAsync());
        Assert.Empty(await db.OperacionesSeguimientoIA.ToListAsync());
        Assert.Equal(0, proveedor.Llamadas);
    }

    [Fact]
    public async Task PlanificacionGuardada_ConservaConContratoAnteriorYRespetaIfMatchEnCambiosSoloDePlanificacion()
    {
        await using var factory = new ApiPruebasFactory();
        var e = await CrearEscenarioAsync(factory);
        var (a, b) = await CrearCatalogoEditorAsync(factory, e.NutricionistaId);
        using var cliente = CrearCliente(factory, e.TokenNutricionista);
        using var alta = await cliente.PostAsJsonAsync($"/api/pacientes/{e.PacienteId}/dietas/editor", SolicitudPersistirPlan(a, b));
        var editor = await LeerPlanEditor(alta, HttpStatusCode.Created);
        var plan = editor.PlanificacionNutricional!;
        var url = alta.Headers.Location!;
        var etag = alta.Headers.ETag!.ToString();
        var anterior = ConvertirSolicitudEditor(editor) with { Nombre = "Cambio de nombre" };
        using var conservada = await EnviarGuardadoEditorAsync(cliente, url, etag, anterior);
        var actual = await LeerPlanEditor(conservada);
        Assert.Equal(plan.Revision, actual.PlanificacionNutricional!.Revision);
        Assert.Equivalent(plan, actual.PlanificacionNutricional, strict: true);

        var config = plan.Configuracion!;
        var editar = ConvertirSolicitudEditor(actual) with
        {
            PlanificacionNutricional = config with { Antropometria = config.Antropometria! with { EdadAnios = 40 } }
        };
        using var sinIfMatch = await cliente.PutAsJsonAsync(url, editar);
        Assert.Equal((HttpStatusCode)428, sinIfMatch.StatusCode);
        using var reemplazo = await EnviarGuardadoEditorAsync(cliente, url, conservada.Headers.ETag!.ToString(), editar);
        var revisada = await LeerPlanEditor(reemplazo);
        Assert.Equal(actual.Dieta.ObjetivoCalorias, revisada.Dieta.ObjetivoCalorias);
        Assert.NotEqual(plan.Revision, revisada.PlanificacionNutricional!.Revision);
        Assert.NotEqual(conservada.Headers.ETag, reemplazo.Headers.ETag);
        using var obsoleta = await EnviarGuardadoEditorAsync(cliente, url, conservada.Headers.ETag.ToString(), anterior);
        Assert.Equal(HttpStatusCode.PreconditionFailed, obsoleta.StatusCode);

        var contratoQuitar = ConvertirSolicitudEditor(revisada);
        var quitar = contratoQuitar with
        {
            OperacionPlanificacionNutricional = "quitar", Objetivos = null,
            Comidas = contratoQuitar.Comidas!.Select(c => c! with { Objetivos = null }).ToArray()
        };
        using var sinPlan = await EnviarGuardadoEditorAsync(cliente, url, reemplazo.Headers.ETag!.ToString(), quitar);
        var quitada = await LeerPlanEditor(sinPlan);
        Assert.Null(quitada.PlanificacionNutricional);
        Assert.Equal(2400m, quitada.Dieta.ObjetivoCalorias);
        Assert.Equal(720m, quitada.Comidas[0].ObjetivoCalorias);
        using var alcance = factory.Services.CreateScope();
        var db = alcance.ServiceProvider.GetRequiredService<NutriAppDbContext>();
        Assert.Empty(await db.PlanificacionesNutricionalesComidas.ToListAsync());
    }

    [Fact]
    public async Task PlanificacionGuardada_ReordenaRenombraYExigeReemplazoParaCambiarElConjuntoDeComidas()
    {
        await using var factory = new ApiPruebasFactory();
        var e = await CrearEscenarioAsync(factory);
        var (a, b) = await CrearCatalogoEditorAsync(factory, e.NutricionistaId);
        using var cliente = CrearCliente(factory, e.TokenNutricionista);
        using var alta = await cliente.PostAsJsonAsync($"/api/pacientes/{e.PacienteId}/dietas/editor", SolicitudPersistirPlan(a, b));
        var editor = await LeerPlanEditor(alta, HttpStatusCode.Created);
        var contrato = ConvertirSolicitudEditor(editor);
        var raiz = $"/api/pacientes/{e.PacienteId}/dietas/{editor.Dieta.Id}";
        using var diario = await cliente.PutAsJsonAsync($"{raiz}/objetivos-nutricionales", new { objetivoCalorias = 1000m });
        using var comidaAnterior = await cliente.PutAsJsonAsync($"{raiz}/comidas/{editor.Comidas[0].Id}/objetivos-nutricionales",
            new { objetivoCalorias = 100m });
        using var crearAnterior = await cliente.PostAsJsonAsync($"{raiz}/comidas", new { nombre = "Nueva", tipo = 5, orden = 4 });
        Assert.Equal(HttpStatusCode.Conflict, diario.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, comidaAnterior.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, crearAnterior.StatusCode);
        var reordenar = contrato with { Comidas = [contrato.Comidas![1]! with { Orden = 0 }, contrato.Comidas[0]! with { Nombre = "Primera" }] };
        using var reordenado = await EnviarGuardadoEditorAsync(cliente, alta.Headers.Location!, alta.Headers.ETag!.ToString(), reordenar);
        var reordenada = await LeerPlanEditor(reordenado);
        Assert.Equal(editor.Comidas[1].Id, reordenada.Comidas[0].Id);
        Assert.Equal(1680m, reordenada.Comidas[0].ObjetivoCalorias);
        Assert.Equal(editor.PlanificacionNutricional!.Revision, reordenada.PlanificacionNutricional!.Revision);

        var nueva = SolicitudEditor(a, b).Comidas![0]! with { ClaveBorrador = "nueva:cena", Orden = 30 };
        var cambiar = reordenar with
        {
            Comidas = [reordenar.Comidas![1], nueva], EliminacionesConfirmadas = [new("Comida", editor.Comidas[1].Id)]
        };
        using var incompatible = await EnviarGuardadoEditorAsync(cliente, alta.Headers.Location!, reordenado.Headers.ETag!.ToString(), cambiar);
        Assert.Equal(HttpStatusCode.Conflict, incompatible.StatusCode);
        var config = editor.PlanificacionNutricional.Configuracion!;
        var cambioExplicito = cambiar with
        {
            PlanificacionNutricional = config with { Distribucion = new("porcentajeGeneral",
                [new($"comida:{editor.Comidas[0].Id}", 40m), new("nueva:cena", 60m)]) }
        };
        using var nuevo = await EnviarGuardadoEditorAsync(cliente, alta.Headers.Location!, reordenado.Headers.ETag.ToString(), cambioExplicito);
        var actual = await LeerPlanEditor(nuevo);
        Assert.Equal(editor.Comidas[0].Id, actual.Comidas[0].Id);
        Assert.NotEqual(editor.Comidas[1].Id, actual.Comidas[1].Id);
        Assert.Equal(new decimal?[] { 960m, 1440m }, actual.Comidas.Select(c => c.ObjetivoCalorias));
        Assert.Equal(actual.Comidas.Select(c => c.Id), actual.PlanificacionNutricional!.Comidas.Select(c => c.ComidaId));
    }

    [Fact]
    public async Task PlanificacionGuardada_PermiteParcialManualCompatibleYRechazaEstructurasInvalidas()
    {
        await using var factory = new ApiPruebasFactory();
        var e = await CrearEscenarioAsync(factory);
        var (a, b) = await CrearCatalogoEditorAsync(factory, e.NutricionistaId);
        var baseDto = SolicitudPersistirPlan(a, b);
        using var cliente = CrearCliente(factory, e.TokenNutricionista);
        var ruta = $"/api/pacientes/{e.PacienteId}/dietas/editor";
        var parcial = baseDto with { PlanificacionNutricional = new(Macronutrientes: new(Proteinas: new("gramosAbsolutos", 0m),
            Grasas: new("gramosAbsolutos", 40m))) };
        using var alta = await cliente.PostAsJsonAsync(ruta, parcial);
        var editor = await LeerPlanEditor(alta, HttpStatusCode.Created);
        Assert.Equal("parcial", editor.PlanificacionNutricional!.Estado);
        Assert.Equal(0m, editor.Dieta.ObjetivoProteinas);
        Assert.Equal(1700m, editor.Dieta.ObjetivoCalorias);
        Assert.Equal(160m, editor.Dieta.ObjetivoCarbohidratos);
        var contrato = ConvertirSolicitudEditor(editor);
        using var manual = await EnviarGuardadoEditorAsync(cliente, alta.Headers.Location!, alta.Headers.ETag!.ToString(),
            contrato with { Objetivos = contrato.Objetivos! with { Calorias = 1850m } });
        Assert.Equal(1850m, (await LeerPlanEditor(manual)).Dieta.ObjetivoCalorias);
        var config = baseDto.PlanificacionNutricional!;
        foreach (var (solicitud, codigo) in new (GuardarDietaEditorDto, string)[]
        {
            (baseDto with { OperacionPlanificacionNutricional = "quitar" }, "OperacionPlanificacionInvalida"),
            (baseDto with { PlanificacionNutricional = config with { Distribucion = new("equitativa", [new("comida:999999")]) } },
                "ReferenciaPlanificacionObsoleta"),
            (baseDto with { PlanificacionNutricional = config with { Distribucion = new("equitativa", [new("borrador:a"), new("borrador:a")]) } },
                "ClaveComidaDuplicada"),
            (baseDto with { PlanificacionNutricional = config with { Distribucion = new("porcentajeGeneral", [new("borrador:a", 90m), new("borrador:b", 90m)]) } },
                "PorcentajesExcedidos"),
            (baseDto with { PlanificacionNutricional = config with { Distribucion = new("equitativa", [new("borrador:a")]) } },
                "DistribucionSinTodasLasComidas")
        })
        {
            using var respuesta = await cliente.PostAsJsonAsync(ruta, solicitud);
            Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
            Assert.Contains(codigo, await respuesta.Content.ReadAsStringAsync());
        }
    }

    [Fact]
    public async Task PlanificacionGuardada_RespetaAislamientoArchivoYCopiaSinDatosPersonales()
    {
        await using var factory = new ApiPruebasFactory();
        var e = await CrearEscenarioAsync(factory);
        var (a, b) = await CrearCatalogoEditorAsync(factory, e.NutricionistaId);
        var ruta = $"/api/pacientes/{e.PacienteId}/dietas";
        var solicitud = SolicitudPersistirPlan(a, b);
        using var cliente = CrearCliente(factory, e.TokenNutricionista);
        using var paciente = CrearCliente(factory, e.TokenPaciente);
        using var anonimo = CrearCliente(factory);
        using var anonima = await anonimo.PostAsJsonAsync($"{ruta}/editor", solicitud);
        using var prohibida = await paciente.PostAsJsonAsync($"{ruta}/editor", solicitud);
        using var ajena = await cliente.PostAsJsonAsync($"/api/pacientes/{e.PacienteAjenoId}/dietas/editor", solicitud);
        Assert.Equal(HttpStatusCode.Unauthorized, anonima.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, prohibida.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, ajena.StatusCode);
        using var alta = await cliente.PostAsJsonAsync($"{ruta}/editor", solicitud);
        var editor = await LeerPlanEditor(alta, HttpStatusCode.Created);
        var id = editor.Dieta.Id;
        using var activada = await cliente.PatchAsync($"{ruta}/{id}/activar", null);
        activada.EnsureSuccessStatusCode();
        using var miPlan = await paciente.GetAsync("/api/paciente/mi-plan");
        miPlan.EnsureSuccessStatusCode();
        var datosPaciente = await miPlan.Content.ReadAsStringAsync();
        Assert.DoesNotContain("planificacionNutricional", datosPaciente);
        Assert.DoesNotContain("kcal-por-kg-peso", datosPaciente);
        using var copia = await cliente.PostAsync($"{ruta}/{id}/copiar-a/{e.OtroPacientePropioId}", null);
        copia.EnsureSuccessStatusCode();
        var copiaDto = (await copia.Content.ReadFromJsonAsync<DietaDetalleDto>())!;
        var guardada = await cliente.GetFromJsonAsync<DietaEditorDto>($"/api/pacientes/{e.OtroPacientePropioId}/dietas/{copiaDto.Id}/editor");
        Assert.Equal(2400m, guardada!.Dieta.ObjetivoCalorias);
        Assert.Null(guardada.PlanificacionNutricional);
        using var archivada = await cliente.PatchAsync($"{ruta}/{id}/archivar", null);
        archivada.EnsureSuccessStatusCode();
        using var leida = await cliente.GetAsync(alta.Headers.Location);
        var archivo = await LeerPlanEditor(leida);
        Assert.False(archivo.Editable);
        Assert.Equal(editor.PlanificacionNutricional!.Revision, archivo.PlanificacionNutricional!.Revision);
        using var editar = await EnviarGuardadoEditorAsync(cliente, alta.Headers.Location!, leida.Headers.ETag!.ToString(), ConvertirSolicitudEditor(archivo));
        Assert.Equal(HttpStatusCode.Conflict, editar.StatusCode);
    }

    private static JsonObject JsonSerializerNode(GuardarDietaEditorDto dto) =>
        System.Text.Json.JsonSerializer.SerializeToNode(dto, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))!.AsObject();

    private static async Task<DietaEditorDto> LeerPlanEditor(HttpResponseMessage respuesta, HttpStatusCode estado = HttpStatusCode.OK)
    {
        Assert.True(respuesta.StatusCode == estado, $"{respuesta.StatusCode}: {await respuesta.Content.ReadAsStringAsync()}");
        return (await respuesta.Content.ReadFromJsonAsync<DietaEditorDto>())!;
    }

    private static GuardarDietaEditorDto SolicitudPersistirPlan(int a, int b)
    {
        var anterior = SolicitudEditor(a, b);
        var primera = anterior.Comidas![0]! with { ClaveBorrador = "borrador:a" };
        return anterior with
        {
            Objetivos = new(1700m, null, 160m, null),
            Comidas = [primera, primera with { Nombre = "Cena", Tipo = "Cena", Orden = 20, ClaveBorrador = "borrador:b" }],
            PlanificacionNutricional = new(Antropometria: new(PesoKg: 80m, AlturaCm: 180m, EdadAnios: 35, KcalPorKgPeso: 30m),
                ObjetivoCalorico: new("mantenimiento", "kcal-por-kg-peso"),
                Macronutrientes: new(new("gramosAbsolutos", 120m), new("restante"), new("gramosAbsolutos", 80m)),
                Distribucion: new("porcentajeGeneral", [new("borrador:a", 30m), new("borrador:b", 70m)]))
        };
    }
}
