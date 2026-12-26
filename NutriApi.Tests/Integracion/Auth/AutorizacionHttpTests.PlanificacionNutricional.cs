using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NutriApi.Configuracion;
using NutriApi.DTOs.Dietas;
using NutriApi.Services.Dietas;
using NutriApi.Services.InteligenciaArtificial;
using NutriApi.Tests.Infraestructura;
using NutriApp.Data;
using NutriApp.Enums;
using NutriApp.Enums.Alimentos;
using NutriApp.Models.Dietas;
using NutriApp.Models.Pacientes;
using NutriApp.Models.Seguimiento;

namespace NutriApi.Tests.Integracion.Auth;

public partial class AutorizacionHttpTests
{
    [Fact]
    public async Task PlanificacionNutricional_ContextoConsolidaLosPesosYDevuelveSoloDatosDisponibles()
    {
        await using var factory = new ApiPruebasFactory { Reloj = new RelojPlanificacion() };
        var e = await CrearEscenarioAsync(factory);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<NutriAppDbContext>();
        var paciente = await db.Pacientes.FindAsync(e.PacienteId);
        paciente!.FechaNacimiento = new(1996, 12, 16);
        db.PerfilesPacientes.Add(new PerfilPaciente
        {
            PacienteId = e.PacienteId, PesoInicial = 78m, Altura = 1.75m, FechaInicio = new(2026, 11, 1),
            TipoActividad = TipoActividad.Running, ObservacionesGenerales = "dato clínico privado"
        });
        db.RegistrosDiariosPacientes.AddRange(
            new RegistroDiarioPaciente { PacienteId = e.PacienteId, Fecha = new(2026, 12, 14), PesoKg = 72m },
            new RegistroDiarioPaciente { PacienteId = e.PacienteId, Fecha = new(2026, 12, 16), PesoKg = 60m });
        db.SeguimientosSemanalesPacientes.Add(new SeguimientoSemanalPaciente
        {
            PacienteId = e.PacienteId, FechaRespuesta = new(2026, 12, 15, 2, 0, 0, DateTimeKind.Utc), PesoActual = 74m
        });
        var dieta = await db.Dietas.FindAsync(e.DietaId);
        dieta!.ObjetivoCalorias = 1850m;
        dieta.ObjetivoProteinas = 110m;
        await db.SaveChangesAsync();
        using var cliente = CrearCliente(factory, e.TokenNutricionista);
        using var respuesta = await cliente.GetAsync($"{RutaPlanificacion(e.PacienteId)}/contexto");
        respuesta.EnsureSuccessStatusCode();
        Assert.DoesNotContain("dato clínico privado", await respuesta.Content.ReadAsStringAsync());
        var datos = (await respuesta.Content.ReadFromJsonAsync<ContextoPlanificacionNutricionalDto>())!;
        Assert.Equal(new DateOnly(2026, 12, 15), datos.FechaLocal);
        Assert.Equal(new MedicionPlanificacionDto(72m, new(2026, 12, 14), "RegistroDiario"), datos.PesoActual);
        Assert.Equal(78m, datos.PesoInicial!.Valor);
        Assert.Equal("PerfilInicial", datos.PesoInicial.Origen);
        Assert.Null(datos.PesoInicial.Fecha);
        Assert.Equal(175m, datos.AlturaCm);
        Assert.Equal(29, datos.EdadAnios);
        Assert.Null(datos.Sexo);
        Assert.Null(datos.GrasaCorporal);
        Assert.Null(datos.PesoObjetivoKg);
        Assert.Null(datos.FactorActividad);
        Assert.Equal(1850m, datos.ObjetivosVigentes!.Calorias);
        Assert.Equal(5, datos.MetodosEnergeticos.Count);
        Assert.Contains("factorActividad", Assert.Single(datos.MetodosEnergeticos, m => m.Id == "mifflin-st-jeor").DatosAdicionalesParaGastoDiario);
        Assert.Equal(20, datos.Limites.Comidas);

        db.SeguimientosSemanalesPacientes.Add(new SeguimientoSemanalPaciente
        {
            PacienteId = e.PacienteId, FechaRespuesta = new(2026, 12, 15, 3, 0, 0, DateTimeKind.Utc), PesoActual = 73m
        });
        await db.SaveChangesAsync();
        var actualizado = await cliente.GetFromJsonAsync<ContextoPlanificacionNutricionalDto>($"{RutaPlanificacion(e.PacienteId)}/contexto");
        Assert.Equal(new MedicionPlanificacionDto(73m, new(2026, 12, 15), "SeguimientoSemanal"), actualizado!.PesoActual);
        var vacio = await cliente.GetFromJsonAsync<ContextoPlanificacionNutricionalDto>($"{RutaPlanificacion(e.OtroPacientePropioId)}/contexto");
        Assert.Null(vacio!.PesoActual);
        Assert.Null(vacio.PesoInicial);
        Assert.Null(vacio.AlturaCm);
        Assert.Null(vacio.EdadAnios);
    }

    [Fact]
    public async Task PlanificacionNutricional_ExigeAutenticacionRolYPropiedadEnLasDosRutas()
    {
        await using var factory = new ApiPruebasFactory();
        var e = await CrearEscenarioAsync(factory);
        using var anonimo = CrearCliente(factory);
        using var paciente = CrearCliente(factory, e.TokenPaciente);
        using var nutricionista = CrearCliente(factory, e.TokenNutricionista);
        await ComprobarAccesoPlanificacion(anonimo, e.PacienteId, HttpStatusCode.Unauthorized);
        await ComprobarAccesoPlanificacion(paciente, e.PacienteId, HttpStatusCode.Forbidden);
        await ComprobarAccesoPlanificacion(nutricionista, e.PacienteAjenoId, HttpStatusCode.NotFound);
        await ComprobarAccesoPlanificacion(nutricionista, int.MaxValue, HttpStatusCode.NotFound);
        await ComprobarAccesoPlanificacion(nutricionista, e.PacienteId, HttpStatusCode.OK);
    }

    [Fact]
    public async Task PlanificacionNutricional_CalculaEtapasIndependientesYNoModificaDatosNiUsaIA()
    {
        var proveedor = new ProveedorPlanificacionPrueba();
        await using var factory = new ApiPruebasFactory
        {
            ConfigurarServiciosDePrueba = s =>
            {
                s.AddSingleton<IProveedorIA>(proveedor);
                s.AddKeyedSingleton<IProveedorIA>(SeguimientoIAOpciones.Seccion, proveedor);
            }
        };
        var e = await CrearEscenarioAsync(factory);
        using var cliente = CrearCliente(factory, e.TokenNutricionista);
        var ruta = $"{RutaPlanificacion(e.PacienteId)}/calcular";
        var soloEnergia = await CalcularPlanificacion(cliente, ruta, new(Antropometria: new(PesoKg: 80m, KcalPorKgPeso: 30m)));
        Assert.Equal(2400m, Assert.Single(soloEnergia.Energia!.Metodos, m => m.Id == "kcal-por-kg-peso").EstimacionDiariaKcal);
        Assert.Null(soloEnergia.ObjetivoCalorico);
        Assert.Null(soloEnergia.Distribucion);

        var completo = await CalcularPlanificacion(cliente, ruta, new(ObjetivoCalorico: new("manual", ObjetivoManualKcal: 3000m),
            Macronutrientes: new(new("gramosAbsolutos", 180m), new("restante"), new("gramosAbsolutos", 80m)),
            Distribucion: new("porcentajeGeneral", [new("borrador:a", 20m), new("borrador:b", 80m)])));
        Assert.Equal(3000m, completo.ObjetivoCalorico!.ObjetivoKcal);
        Assert.Equal(390m, completo.Macronutrientes!.Carbohidratos.GramosDiarios);
        Assert.Equal(600m, completo.Distribucion!.Comidas[0].ObjetivoCaloricoKcal);
        Assert.Null(completo.Energia);

        var parcial = await CalcularPlanificacion(cliente, ruta, new(Macronutrientes: new(Proteinas: new("gramosAbsolutos", 0m),
            Carbohidratos: new("porcentaje", 50m), Grasas: new("gramosAbsolutos", 5m))));
        Assert.Equal("parcial", parcial.Macronutrientes!.Estado);
        Assert.Equal(0m, parcial.Macronutrientes.Proteinas.GramosDiarios);
        Assert.Null(parcial.Macronutrientes.TotalEnergeticoKcal);
        Assert.Equal(45m, parcial.Macronutrientes.SubtotalEnergeticoKcal);

        using var alcance = factory.Services.CreateScope();
        var db = alcance.ServiceProvider.GetRequiredService<NutriAppDbContext>();
        Assert.Equal(3, await db.Dietas.CountAsync());
        Assert.Null((await db.Dietas.FindAsync(e.DietaId))!.ObjetivoCalorias);
        Assert.Empty(await db.PerfilesPacientes.ToListAsync());
        Assert.Empty(await db.RegistrosDiariosPacientes.ToListAsync());
        Assert.Empty(await db.OperacionesGeneracionIA.ToListAsync());
        Assert.Empty(await db.OperacionesSeguimientoIA.ToListAsync());
        Assert.Equal(0, proveedor.Llamadas);
    }

    [Fact]
    public async Task PlanificacionNutricional_DistingueSolicitudEstructuralDeResultadoParcial()
    {
        await using var factory = new ApiPruebasFactory();
        var e = await CrearEscenarioAsync(factory);
        using var cliente = CrearCliente(factory, e.TokenNutricionista);
        var ruta = $"{RutaPlanificacion(e.PacienteId)}/calcular";
        var solicitudes = new (SolicitudPlanificacionNutricionalDto, string)[]
        {
            (new(), "SolicitudVacia"),
            (new(ObjetivoCalorico: new("98")), "ModalidadDesconocida"),
            (new(ObjetivoCalorico: new("manual", ObjetivoManualKcal: 1800m, AjusteKcal: 20m)), "ParametroIncompatible"),
            (new(Distribucion: new("equitativa", Enumerable.Range(0, 21).Select(i => new ComidaDistribucionPlanificacionDto($"a:{i}")).ToArray())), "LimiteDeComidas"),
            (new(Distribucion: new("equitativa", [new("a"), new("a")])), "ClaveComidaDuplicada"),
            (new(Distribucion: new("equitativa", [new("menu:1")])), "ClaveInvalida"),
            (new(Distribucion: new("equitativa", [new("a", Gramos: new(0m))])), "ParametroIncompatible")
        };
        foreach (var (solicitud, codigo) in solicitudes)
        {
            using var respuesta = await cliente.PostAsJsonAsync(ruta, solicitud);
            Assert.True(respuesta.StatusCode == HttpStatusCode.BadRequest, $"La solicitud debe devolver {codigo}.");
            var errores = await respuesta.Content.ReadFromJsonAsync<ErrorPlanificacionNutricionalDto>();
            Assert.Contains(errores!.Errores, err => err.Codigo == codigo && err.Gravedad == "error");
        }
        using var malformada = await cliente.PostAsync(ruta, new StringContent("{", System.Text.Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, malformada.StatusCode);
        var parcial = await CalcularPlanificacion(cliente, ruta, new(ObjetivoCalorico: new("mantenimiento", "mifflin-st-jeor")));
        Assert.Equal("noDisponible", parcial.ObjetivoCalorico!.Estado);
        Assert.Contains(parcial.ObjetivoCalorico.Diagnosticos, d => d.Codigo == "GastoDiarioNoDisponible");
    }

    [Fact]
    public async Task PlanificacionNutricional_PrevisualizaBorradoresConClavesSinAlterarLaPreviaAnterior()
    {
        await using var factory = new ApiPruebasFactory();
        var e = await CrearEscenarioAsync(factory);
        var (alimento, otro) = await CrearCatalogoEditorAsync(factory, e.NutricionistaId);
        using var cliente = CrearCliente(factory, e.TokenNutricionista);
        var ruta = $"/api/pacientes/{e.PacienteId}/dietas/editor/previsualizar";
        var anterior = SolicitudEditor(alimento, otro);
        using var previaAnterior = await cliente.PostAsJsonAsync(ruta, anterior);
        previaAnterior.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await previaAnterior.Content.ReadAsStringAsync());
        Assert.False(json.RootElement.TryGetProperty("planificacionNutricional", out _));
        var comida = anterior.Comidas![0]!;
        var solicitud = anterior with
        {
            Comidas = [comida with { ClaveBorrador = "temporal:desayuno", Menus = [
                comida.Menus![1]! with { ClaveBorrador = "temporal:segundo" },
                comida.Menus[0]! with { ClaveBorrador = "temporal:primero" }] }],
            PlanificacionNutricional = new(Distribucion: new("porcentajeGeneral",
                [new("temporal:desayuno", 100m)], new(Calorias: 180m)))
        };
        using var previa = await cliente.PostAsJsonAsync(ruta, solicitud);
        previa.EnsureSuccessStatusCode();
        var datos = (await previa.Content.ReadFromJsonAsync<PrevisualizacionDietaEditorDto>())!;
        Assert.Equal(200.5m, datos.Totales.Calorias);
        var comparacion = Assert.Single(datos.PlanificacionNutricional!.ComparacionMenus!.Comidas);
        Assert.Equal("temporal:desayuno", comparacion.ClaveComida);
        Assert.Equal(180m, comparacion.Objetivos.Calorias);
        Assert.Equal(new[] { "temporal:primero", "temporal:segundo" }, comparacion.Menus.Select(m => m.ClaveMenu));
        Assert.Equal(new decimal?[] { 20.5m, -100m }, comparacion.Menus.Select(m => m.Evaluacion.Nutrientes.Calorias.Diferencia));
        Assert.Equal(80m, comparacion.Rango.Calorias.Minimo.Valor);
        Assert.Equal(200.5m, comparacion.Rango.Calorias.Maximo.Valor);
        Assert.Null(comparacion.Rango.Proteinas.Maximo.Valor);

        var duplicada = solicitud with { Comidas = [solicitud.Comidas[0], solicitud.Comidas[0]] };
        using var error = await cliente.PostAsJsonAsync(ruta, duplicada);
        Assert.Equal(HttpStatusCode.BadRequest, error.StatusCode);
        Assert.Contains("ClaveComidaDuplicada", await error.Content.ReadAsStringAsync());
        using var alcance = factory.Services.CreateScope();
        var db = alcance.ServiceProvider.GetRequiredService<NutriAppDbContext>();
        Assert.Equal(3, await db.Dietas.CountAsync());
        Assert.Empty(await db.Comidas.ToListAsync());
    }

    [Fact]
    public async Task PlanificacionNutricional_PrevisualizaDietaExistenteConMembresiasVigentesYRechazaCruces()
    {
        await using var factory = new ApiPruebasFactory();
        var e = await CrearEscenarioAsync(factory);
        var (alimento, otro) = await CrearCatalogoEditorAsync(factory, e.NutricionistaId);
        using var cliente = CrearCliente(factory, e.TokenNutricionista);
        var raiz = $"/api/pacientes/{e.PacienteId}/dietas";
        using var alta = await cliente.PostAsJsonAsync($"{raiz}/editor", SolicitudEditor(alimento, otro));
        alta.EnsureSuccessStatusCode();
        var editor = (await alta.Content.ReadFromJsonAsync<DietaEditorDto>())!;
        var comida = editor.Comidas[0];
        var item = comida.Menus[0].Items[0];
        using var alcance = factory.Services.CreateScope();
        var db = alcance.ServiceProvider.GetRequiredService<NutriAppDbContext>();
        var grupo = new NutriApp.Models.Alimentos.GrupoEquivalencia
        {
            NutricionistaId = e.NutricionistaId, Nombre = "Equivalencia de prueba", Criterio = CriterioEquivalencia.Calorias
        };
        var membresia = new NutriApp.Models.Alimentos.EquivalenciaAlimento { GrupoEquivalencia = grupo, AlimentoId = otro };
        var alternativa = new AlternativaItemComida { AlimentoId = otro, ItemOpcionComidaId = item.Id, GrupoEquivalencia = grupo };
        db.AddRange(alternativa, membresia,
            new NutriApp.Models.Alimentos.EquivalenciaAlimento { GrupoEquivalencia = grupo, AlimentoId = alimento });
        await db.SaveChangesAsync();
        var solicitud = ConvertirSolicitudEditor(editor) with
        {
            PlanificacionNutricional = new(Distribucion: new("porcentajeGeneral",
                [new($"comida:{comida.Id}", 80m), new("comida:987654", 20m)], new(Calorias: 500m)))
        };
        var ruta = $"{raiz}/{editor.Dieta.Id}/editor/previsualizar";
        using var respuesta = await cliente.PostAsJsonAsync(ruta, solicitud);
        respuesta.EnsureSuccessStatusCode();
        var previa = (await respuesta.Content.ReadFromJsonAsync<PrevisualizacionDietaEditorDto>())!;
        var calculo = previa.PlanificacionNutricional!.ComparacionMenus!;
        Assert.Contains(calculo.Diagnosticos, d => d.Codigo == "ReferenciaPlanificacionObsoleta" && d.ClaveComida == "comida:987654");
        var menu = calculo.Comidas[0].Menus[0];
        Assert.Equal($"menu:{comida.Menus[0].Id}", menu.ClaveMenu);
        Assert.Equal(400m, menu.Evaluacion.Nutrientes.Calorias.Objetivo);
        Assert.Equal(alternativa.Id, Assert.Single(menu.Reemplazos).AlternativaId);
        Assert.Equal(250.62m, menu.Reemplazos[0].Cantidad);
        Assert.Equal(200.50m, menu.Reemplazos[0].Evaluacion.Nutrientes.Calorias.Valor);
        membresia.Activa = false;
        await db.SaveChangesAsync();
        using var sinMembresia = await cliente.PostAsJsonAsync(ruta, solicitud);
        sinMembresia.EnsureSuccessStatusCode();
        var sinDatos = (await sinMembresia.Content.ReadFromJsonAsync<PrevisualizacionDietaEditorDto>())!;
        Assert.Empty(sinDatos.PlanificacionNutricional!.ComparacionMenus!.Comidas[0].Menus[0].Reemplazos);
        Assert.Contains(sinDatos.PlanificacionNutricional.ComparacionMenus.Comidas[0].Menus[0].Diagnosticos,
            d => d.Codigo == "ReemplazoNoAplicable");
        var otraDieta = await db.Dietas.SingleAsync(d => d.Id == e.DietaId);
        otraDieta.Estado = NutriApp.Enums.EstadoDieta.Borrador;
        await db.SaveChangesAsync();
        using var cruzada = await cliente.PostAsJsonAsync($"{raiz}/{e.DietaId}/editor/previsualizar", solicitud);
        Assert.Equal(HttpStatusCode.BadRequest, cruzada.StatusCode);
        using var ajena = await cliente.PostAsJsonAsync($"/api/pacientes/{e.PacienteAjenoId}/dietas/{e.DietaAjenaId}/editor/previsualizar", solicitud);
        Assert.Equal(HttpStatusCode.NotFound, ajena.StatusCode);

        var almacenada = await db.Comidas.AsNoTracking().SingleAsync(c => c.Id == comida.Id);
        Assert.Equal(450m, almacenada.ObjetivoCalorias);
        Assert.Equal(4, await db.Dietas.CountAsync());
        var duenoAjeno = await db.Pacientes.Where(p => p.Id == e.PacienteAjenoId).Select(p => p.NutricionistaId).SingleAsync();
        grupo.NutricionistaId = duenoAjeno;
        await db.SaveChangesAsync();
        using var catalogoAjeno = await cliente.PostAsJsonAsync(ruta, solicitud);
        Assert.Equal(HttpStatusCode.NotFound, catalogoAjeno.StatusCode);
    }

    [Fact]
    public async Task PlanificacionNutricional_PropagaLaCancelacionDeLaSolicitud()
    {
        var bloqueo = new PlanificacionCancelacionPrueba();
        await using var factory = new ApiPruebasFactory { ConfigurarServiciosDePrueba = s => s.AddSingleton<IPlanificacionNutricionalService>(bloqueo) };
        var e = await CrearEscenarioAsync(factory);
        using var cliente = CrearCliente(factory, e.TokenNutricionista);
        using var origen = new CancellationTokenSource();
        var solicitud = cliente.GetAsync($"{RutaPlanificacion(e.PacienteId)}/contexto", origen.Token);
        await bloqueo.Inicio.Task.WaitAsync(TimeSpan.FromSeconds(8));
        await origen.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await solicitud);
        await bloqueo.Cancelado.Task.WaitAsync(TimeSpan.FromSeconds(8));
    }

    private static string RutaPlanificacion(int pacienteId) => $"/api/pacientes/{pacienteId}/planificacion-nutricional";

    private static async Task ComprobarAccesoPlanificacion(HttpClient cliente, int pacienteId, HttpStatusCode estado)
    {
        using var contexto = await cliente.GetAsync($"{RutaPlanificacion(pacienteId)}/contexto");
        using var calculo = await cliente.PostAsJsonAsync($"{RutaPlanificacion(pacienteId)}/calcular",
            new SolicitudPlanificacionNutricionalDto(Antropometria: new()));
        Assert.Equal(estado, contexto.StatusCode);
        Assert.Equal(estado, calculo.StatusCode);
    }

    private static async Task<ResultadoPlanificacionNutricionalDto> CalcularPlanificacion(HttpClient cliente, string ruta,
        SolicitudPlanificacionNutricionalDto solicitud)
    {
        using var respuesta = await cliente.PostAsJsonAsync(ruta, solicitud);
        respuesta.EnsureSuccessStatusCode();
        return (await respuesta.Content.ReadFromJsonAsync<ResultadoPlanificacionNutricionalDto>())!;
    }

    private sealed class RelojPlanificacion : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 12, 15, 12, 0, 0, TimeSpan.Zero);
    }

    private sealed class ProveedorPlanificacionPrueba : IProveedorIA
    {
        internal int Llamadas { get; private set; }
        public Task<ResultadoProveedorIA> GenerarAsync(SolicitudProveedorIA solicitud, CancellationToken cancellationToken = default)
        {
            Llamadas++;
            throw new InvalidOperationException("No corresponde invocar IA en la planificación.");
        }
    }

    private sealed class PlanificacionCancelacionPrueba : IPlanificacionNutricionalService
    {
        internal TaskCompletionSource Inicio { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource Cancelado { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<ContextoPlanificacionNutricionalDto?> ObtenerContextoAsync(int nutricionistaId, int pacienteId, CancellationToken token)
        {
            Inicio.TrySetResult();
            try
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
                return null;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                Cancelado.TrySetResult();
                throw;
            }
        }

        public Task<ResultadoSolicitudPlanificacion?> CalcularAsync(int nutricionistaId, int pacienteId,
            SolicitudPlanificacionNutricionalDto solicitud, CancellationToken token) => throw new NotSupportedException();
    }
}
