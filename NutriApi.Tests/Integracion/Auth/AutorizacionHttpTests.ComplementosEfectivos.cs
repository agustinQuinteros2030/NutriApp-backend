using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NutriApi.DTOs.Dietas;
using NutriApi.DTOs.RegistroDiario;
using NutriApi.DTOs.SeguimientoSemanal;
using NutriApi.Services.Auth;
using NutriApi.Services.InteligenciaArtificial;
using NutriApi.Tests.Infraestructura;
using NutriApp.Data;
using NutriApp.Enums;
using NutriApp.Models.Alimentos;
using NutriApp.Models.Dietas;

namespace NutriApi.Tests.Integracion.Auth;

public partial class AutorizacionHttpTests
{
    private const string AguaPropia = RutaDiariaPaciente + "/hidratacion";
    private const string SuplementosPropios = RutaDiariaPaciente + "/suplementacion";

    [Fact]
    public async Task ComplementosEfectivos_AguaAdmiteConsumosMultiplesCorreccionEliminacionYCeroExplicito()
    {
        var reloj = new RelojSeguimientoPrueba();
        await using var factory = new ApiPruebasFactory { Reloj = reloj };
        var escenario = await CrearEscenarioAsync(factory);
        using var paciente = CrearCliente(factory, escenario.TokenPaciente);
        var fecha = DiaResumen(16);
        var primero = new CrearConsumoAguaDto(fecha, 400, Guid.NewGuid());
        var creado = await PostComplementoAsync<RegistroHidratacionDto>(paciente, AguaPropia, primero);
        var repetido = await PostComplementoAsync<RegistroHidratacionDto>(paciente, AguaPropia, primero);
        Assert.Equal(creado, repetido);
        using var conflicto = await paciente.PostAsJsonAsync(AguaPropia, primero with { Mililitros = 401 });
        Assert.Equal(HttpStatusCode.Conflict, conflicto.StatusCode);
        var segundo = await PostComplementoAsync<RegistroHidratacionDto>(paciente, AguaPropia, new CrearConsumoAguaDto(fecha, 600, Guid.NewGuid()));
        reloj.Adelantar(TimeSpan.FromMinutes(5));
        var editado = await GuardarCuerpoSeguimientoAsync<RegistroHidratacionDto>(paciente, $"{AguaPropia}/{creado.Id}", new { mililitros = 700 });
        Assert.Equal(reloj.GetUtcNow().UtcDateTime, editado.FechaActualizacionUtc);
        Assert.Equal(creado.FechaCreacionUtc, editado.FechaCreacionUtc);
        Assert.Equal(editado, await PostComplementoAsync<RegistroHidratacionDto>(paciente, AguaPropia, primero));

        var dia = Assert.Single((await paciente.GetFromJsonAsync<HidratacionDiaDto[]>(AguaPropia))!);
        Assert.Equal(1300, dia.TotalMililitros);
        Assert.Equal(2, dia.CantidadRegistros);
        Assert.Null(dia.ObjetivoMililitros);
        Assert.Null(dia.PorcentajeAlcanzado);
        Assert.Null(dia.MililitrosRestantes);
        Assert.Null(dia.ObjetivoAlcanzado);
        using var ceroEnConflicto = await paciente.PutAsJsonAsync($"{AguaPropia}/consumo-cero", new DeclararConsumoCeroDto(fecha, true));
        Assert.Equal(HttpStatusCode.Conflict, ceroEnConflicto.StatusCode);

        using var bajaPrimero = await paciente.DeleteAsync($"{AguaPropia}/{creado.Id}");
        using var bajaSegundo = await paciente.DeleteAsync($"{AguaPropia}/{segundo.Id}");
        Assert.Equal(HttpStatusCode.NoContent, bajaPrimero.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, bajaSegundo.StatusCode);
        using var replayDeBaja = await paciente.PostAsJsonAsync(AguaPropia, primero);
        Assert.Equal(HttpStatusCode.Conflict, replayDeBaja.StatusCode);
        Assert.Null(Assert.Single((await paciente.GetFromJsonAsync<HidratacionDiaDto[]>(AguaPropia))!).TotalMililitros);

        var cero = await GuardarCuerpoSeguimientoAsync<HidratacionDiaDto>(paciente, $"{AguaPropia}/consumo-cero", new DeclararConsumoCeroDto(fecha, true));
        Assert.True(cero.ConsumoCeroDeclarado);
        Assert.Equal(0, cero.TotalMililitros);
        Assert.Empty(cero.Registros);
        var corregido = await GuardarCuerpoSeguimientoAsync<HidratacionDiaDto>(paciente, $"{AguaPropia}/consumo-cero", new DeclararConsumoCeroDto(fecha, false));
        Assert.Null(corregido.TotalMililitros);
    }

    [Fact]
    public async Task ComplementosEfectivos_AislaUsuariosYValidaFechasCantidadesYReferencias()
    {
        await using var factory = new ApiPruebasFactory { Reloj = new RelojSeguimientoPrueba() };
        var escenario = await CrearEscenarioAsync(factory);
        using var paciente = CrearCliente(factory, escenario.TokenPaciente);
        using var profesional = CrearCliente(factory, escenario.TokenNutricionista);
        var tokenAjeno = await TokenPacienteComplementosAsync(factory, escenario.OtroPacientePropioId);
        using var otroPaciente = CrearCliente(factory, tokenAjeno);
        var presente = DiaResumen(16);
        var registro = await PostComplementoAsync<RegistroHidratacionDto>(paciente, AguaPropia, new CrearConsumoAguaDto(presente, 100, Guid.NewGuid()));
        Assert.Null(Assert.Single((await otroPaciente.GetFromJsonAsync<HidratacionDiaDto[]>(AguaPropia))!).TotalMililitros);
        using var correccionAjena = await otroPaciente.PutAsJsonAsync($"{AguaPropia}/{registro.Id}", new { mililitros = 200 });
        using var bajaAjena = await otroPaciente.DeleteAsync($"{AguaPropia}/{registro.Id}");
        using var hayAjeno = await profesional.GetAsync($"{RutaSeguimientoProfesional(escenario.PacienteAjenoId)}/hidratacion");
        using var profesionalEscribe = await profesional.PostAsJsonAsync(AguaPropia, new { });
        using var exceso = await paciente.PostAsJsonAsync(AguaPropia, new CrearConsumoAguaDto(presente, 10001, Guid.NewGuid()));
        using var cero = await paciente.PostAsJsonAsync(AguaPropia, new CrearConsumoAguaDto(presente, 0, Guid.NewGuid()));
        using var futuro = await paciente.PostAsJsonAsync(AguaPropia, new CrearConsumoAguaDto(DiaResumen(17), 200, Guid.NewGuid()));
        using var rangoInvalido = await paciente.GetAsync($"{AguaPropia}?fecha=2026-12-16&desde=2026-12-15");
        Assert.Equal(HttpStatusCode.NotFound, correccionAjena.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, bajaAjena.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, hayAjeno.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, profesionalEscribe.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, exceso.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, cero.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, futuro.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, rangoInvalido.StatusCode);

        var item = await AgregarIndicacionAsync(profesional, escenario.PacienteId, escenario.DietaId, "Suplemento privado", 1);
        using var referenciaAjena = await otroPaciente.PutAsJsonAsync(SuplementosPropios,
            new GuardarTomaSuplementoDto(presente, escenario.DietaId, item.Id, "Realizada"));
        using var tiempoFuturo = await paciente.PutAsJsonAsync(SuplementosPropios,
            new GuardarTomaSuplementoDto(presente, escenario.DietaId, item.Id, "Realizada", new DateTimeOffset(2026, 12, 17, 2, 45, 0, TimeSpan.Zero)));
        using var lecturaProfesionalAjena = await profesional.GetAsync($"{RutaSeguimientoProfesional(escenario.PacienteAjenoId)}/suplementacion");
        Assert.Equal(HttpStatusCode.NotFound, referenciaAjena.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, tiempoFuturo.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, lecturaProfesionalAjena.StatusCode);
    }

    [Fact]
    public async Task ComplementosEfectivos_ConservaMetasEIndicacionesAnteEdicionBajaCambioYArchivadoDelPlan()
    {
        var reloj = new RelojSeguimientoPrueba();
        await using var factory = new ApiPruebasFactory { Reloj = reloj };
        var escenario = await CrearEscenarioAsync(factory);
        using var paciente = CrearCliente(factory, escenario.TokenPaciente);
        using var profesional = CrearCliente(factory, escenario.TokenNutricionista);
        var id = escenario.PacienteId;
        var dietaId = escenario.DietaId;
        var fecha = DiaResumen(16);
        await IndicarMetaAguaAsync(profesional, id, dietaId, 1000);
        var item = await AgregarIndicacionAsync(profesional, id, dietaId, "Indicación anterior", 1);
        var desconocido = Assert.Single((await paciente.GetFromJsonAsync<HidratacionDiaDto[]>($"{AguaPropia}?fecha=2026-12-15"))!);
        Assert.Null(desconocido.ObjetivoMililitros);
        var consumo = await PostComplementoAsync<RegistroHidratacionDto>(paciente, AguaPropia, new CrearConsumoAguaDto(fecha, 1500, Guid.NewGuid()));
        var realizada = await GuardarCuerpoSeguimientoAsync<TomaSuplementoDto>(paciente, SuplementosPropios,
            new GuardarTomaSuplementoDto(fecha, dietaId, item.Id, "Realizada"));
        Assert.Equal(fecha, realizada.FechaEjecucion);
        Assert.Equal(reloj.GetUtcNow().UtcDateTime, realizada.FechaEjecucionUtc);

        await IndicarMetaAguaAsync(profesional, id, dietaId, 2000);
        using var bajaItem = await profesional.DeleteAsync($"{RutaIndicacionesComplementos(id, dietaId)}/suplementacion/items/{item.Id}");
        bajaItem.EnsureSuccessStatusCode();

        var dietaNueva = await SembrarDietaNuevaComplementosAsync(factory, escenario.NutricionistaId, id);
        reloj.Adelantar(TimeSpan.FromDays(1));
        using var activa = await profesional.PatchAsync($"/api/pacientes/{id}/dietas/{dietaNueva}/activar", null);
        Assert.True(activa.IsSuccessStatusCode, await activa.Content.ReadAsStringAsync());
        Assert.Equal(2500, Assert.Single((await paciente.GetFromJsonAsync<HidratacionDiaDto[]>(AguaPropia))!).ObjetivoMililitros);
        var indicacionNueva = Assert.Single(Assert.Single((await paciente.GetFromJsonAsync<SuplementacionDiaDto[]>(SuplementosPropios))!).Tomas);
        Assert.Equal("Indicación nueva", indicacionNueva.Indicacion.Nombre);
        Assert.False(indicacionNueva.Prevista);

        reloj.Adelantar(TimeSpan.FromDays(1));
        using var archivada = await profesional.PatchAsync($"/api/pacientes/{id}/dietas/{dietaNueva}/archivar", null);
        archivada.EnsureSuccessStatusCode();
        Assert.Null(Assert.Single((await paciente.GetFromJsonAsync<HidratacionDiaDto[]>(AguaPropia))!).ObjetivoMililitros);
        Assert.Empty(Assert.Single((await paciente.GetFromJsonAsync<SuplementacionDiaDto[]>(SuplementosPropios))!).Tomas);
        var pasado = Assert.Single((await paciente.GetFromJsonAsync<HidratacionDiaDto[]>($"{AguaPropia}?fecha=2026-12-16"))!);
        Assert.Equal(1000, pasado.ObjetivoMililitros);
        Assert.Equal(150m, pasado.PorcentajeAlcanzado);
        Assert.Equal(0, pasado.MililitrosRestantes);
        Assert.Equal(consumo.Id, Assert.Single(pasado.Registros).Id);
        var historial = Assert.Single((await profesional.GetFromJsonAsync<SuplementacionDiaDto[]>(
            $"{RutaSeguimientoProfesional(id)}/suplementacion?fecha=2026-12-16"))!);
        Assert.Equal(dietaId, historial.DietaId);
        Assert.Equal(realizada, Assert.Single(historial.Tomas));
    }

    [Fact]
    public async Task ComplementosEfectivos_ResumeSemanasComparablesYNoCuentaPendientesComoOmisiones()
    {
        var reloj = new RelojSeguimientoPrueba();
        reloj.Adelantar(TimeSpan.FromDays(-7));
        await using var factory = new ApiPruebasFactory { Reloj = reloj };
        var escenario = await CrearEscenarioAsync(factory);
        using var paciente = CrearCliente(factory, escenario.TokenPaciente);
        using var profesional = CrearCliente(factory, escenario.TokenNutricionista);
        var id = escenario.PacienteId;
        var dieta = escenario.DietaId;
        await IndicarMetaAguaAsync(profesional, id, dieta, 1000);
        var manana = await AgregarIndicacionAsync(profesional, id, dieta, "Mismo suplemento", 1);
        var tarde = await AgregarIndicacionAsync(profesional, id, dieta, "Mismo suplemento", 2);
        var noche = await AgregarIndicacionAsync(profesional, id, dieta, "Mismo suplemento", 3);
        var anterior = DiaResumen(9);
        await PostComplementoAsync<RegistroHidratacionDto>(paciente, AguaPropia, new CrearConsumoAguaDto(anterior, 800, Guid.NewGuid()));
        await GuardarCuerpoSeguimientoAsync<TomaSuplementoDto>(paciente, SuplementosPropios, new GuardarTomaSuplementoDto(anterior, dieta, tarde.Id, "Omitida"));

        reloj.Adelantar(TimeSpan.FromDays(7));
        var actual = DiaResumen(16);
        await PostComplementoAsync<RegistroHidratacionDto>(paciente, AguaPropia, new CrearConsumoAguaDto(actual, 1200, Guid.NewGuid()));
        await GuardarCuerpoSeguimientoAsync<HidratacionDiaDto>(paciente, $"{AguaPropia}/consumo-cero", new DeclararConsumoCeroDto(DiaResumen(15), true));
        await GuardarCuerpoSeguimientoAsync<TomaSuplementoDto>(paciente, SuplementosPropios, new GuardarTomaSuplementoDto(actual, dieta, manana.Id, "Realizada"));
        await GuardarCuerpoSeguimientoAsync<TomaSuplementoDto>(paciente, SuplementosPropios, new GuardarTomaSuplementoDto(actual, dieta, tarde.Id, "Omitida"));
        await GuardarCuerpoSeguimientoAsync<TomaSuplementoDto>(paciente, SuplementosPropios, new GuardarTomaSuplementoDto(actual, dieta, noche.Id, "Realizada"));
        var pendiente = await GuardarCuerpoSeguimientoAsync<TomaSuplementoDto>(paciente, SuplementosPropios, new GuardarTomaSuplementoDto(actual, dieta, noche.Id, "SinInformar"));
        Assert.True(pendiente.Prevista);
        Assert.Null(pendiente.FechaEjecucionUtc);

        var integral = (await profesional.GetFromJsonAsync<ResumenSeguimientoSemanalDto>(RutaResumenIntegral(id)))!;
        Assert.Equal(new HidratacionEfectivaDto(1200, 600, 2, 2, 1, 50), integral.Hidratacion.Actual.ConsumoEfectivo);
        Assert.Equal(new HidratacionEfectivaDto(800, 800, 1, 1, 0, 0), integral.Hidratacion.Anterior.ConsumoEfectivo);
        Assert.Equal(new SuplementacionEfectivaDto(3, 1, 1, 1, 2, 50, 66.67m), integral.Suplementacion.Actual.Ejecucion);
        Assert.Equal(new SuplementacionEfectivaDto(1, 0, 1, 0, 1, 0, 100), integral.Suplementacion.Anterior.Ejecucion);
        Assert.True(integral.Disponibilidad.HidratacionCuantitativa);
        Assert.True(integral.Disponibilidad.RegistroTomasSuplementos);

        var diario = (await paciente.GetFromJsonAsync<ResumenSemanalSeguimientoDiarioDto>($"{RutaDiariaPaciente}/resumen-semanal"))!;
        Assert.Equal(integral.Hidratacion.Actual.ConsumoEfectivo, diario.Hidratacion);
        Assert.Equal(integral.Suplementacion.Anterior.Ejecucion, diario.ComplementosSemanaAnterior!.Suplementacion);
        Assert.Equal(DiaResumen(9), diario.ComplementosSemanaAnterior.Hasta);
    }

    [Fact]
    public async Task ComplementosEfectivos_EnviaSoloEstadisticasAIYPreservaElInformeConfirmado()
    {
        const string narrativa = """
            {"resumenGeneral":"Hay información efectiva de agua y suplementos.","indicadoresResumen":["hidratacionRegistrada","suplementacionRegistrada"],"evolucion":[],"aspectosPositivos":[],"aspectosParaRevisar":[],"preguntasSugeridas":[],"limitaciones":[]}
            """;
        var proveedor = new ProveedorSeguimientoPrueba { Responder = (_, _) => Task.FromResult(new ResultadoProveedorIA(EstadoProveedorIA.Exito, narrativa)) };
        await using var factory = FactoryAnalisisSeguimiento(proveedor, new RelojSeguimientoPrueba());
        var escenario = await CrearEscenarioAsync(factory);
        using var paciente = CrearCliente(factory, escenario.TokenPaciente);
        using var profesional = CrearCliente(factory, escenario.TokenNutricionista);
        var id = escenario.PacienteId;
        var dieta = escenario.DietaId;
        var fecha = DiaResumen(16);
        await IndicarMetaAguaAsync(profesional, id, dieta, 1000);
        var item = await AgregarIndicacionAsync(profesional, id, dieta, "SUPLEMENTO_PRIVADO", 1);
        var agua = await PostComplementoAsync<RegistroHidratacionDto>(paciente, AguaPropia, new CrearConsumoAguaDto(fecha, 800, Guid.NewGuid()));
        await GuardarCuerpoSeguimientoAsync<TomaSuplementoDto>(paciente, SuplementosPropios, new GuardarTomaSuplementoDto(fecha, dieta, item.Id, "Realizada"));
        var anterior = await PostComplementoAsync<InformeSeguimientoSemanalIADto>(profesional, RutaAnalisisSeguimiento(id), new { fecha });
        using var contexto = JsonDocument.Parse(Assert.Single(proveedor.Solicitudes).Contexto);
        Assert.DoesNotContain("SUPLEMENTO_PRIVADO", contexto.RootElement.GetRawText());
        Assert.DoesNotContain("TEXTO_PRIVADO_COMPLEMENTO", contexto.RootElement.GetRawText());
        Assert.DoesNotContain("cantidad", contexto.RootElement.GetRawText());
        Assert.Equal(1, Assert.Single(anterior.Indicadores, i => i.Codigo == "suplementacionRegistrada").Actual.Valores["tomasRealizadas"]);
        await GuardarCuerpoSeguimientoAsync<RegistroHidratacionDto>(paciente, $"{AguaPropia}/{agua.Id}", new { mililitros = 1250 });
        var actual = await PostComplementoAsync<InformeSeguimientoSemanalIADto>(profesional, RutaAnalisisSeguimiento(id), new { fecha });
        Assert.NotEqual(anterior.HuellaContexto, actual.HuellaContexto);
        var archivado = (await profesional.GetFromJsonAsync<InformeSeguimientoSemanalIADto>($"{RutaHistorialSeguimientoIA(id)}/{anterior.InformeId}"))!;
        Assert.Equal(800, Assert.Single(archivado.Indicadores, i => i.Codigo == "hidratacionRegistrada").Actual.Valores["totalMililitros"]);
        Assert.Equal(2, proveedor.Solicitudes.Count);
    }

    private static string RutaIndicacionesComplementos(int pacienteId, int dietaId) => $"/api/pacientes/{pacienteId}/dietas/{dietaId}/complementos";

    private static Task<HidratacionDietaDto> IndicarMetaAguaAsync(HttpClient profesional, int pacienteId, int dietaId, int mililitros) =>
        GuardarCuerpoSeguimientoAsync<HidratacionDietaDto>(profesional, $"{RutaIndicacionesComplementos(pacienteId, dietaId)}/hidratacion",
            new { mililitrosDiarios = mililitros });

    private static Task<ItemSuplementacionDto> AgregarIndicacionAsync(HttpClient profesional, int pacienteId, int dietaId, string nombre, int orden) =>
        PostComplementoAsync<ItemSuplementacionDto>(profesional, $"{RutaIndicacionesComplementos(pacienteId, dietaId)}/suplementacion/items",
            new { nombre, cantidad = 3, unidad = "unidad", momento = $"Momento {orden}", indicaciones = "TEXTO_PRIVADO_COMPLEMENTO", orden });

    private static async Task<T> PostComplementoAsync<T>(HttpClient cliente, string ruta, object dto)
    {
        using var respuesta = await cliente.PostAsJsonAsync(ruta, dto);
        Assert.True(respuesta.IsSuccessStatusCode, await respuesta.Content.ReadAsStringAsync());
        return (await respuesta.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task<string> TokenPacienteComplementosAsync(ApiPruebasFactory factory, int pacienteId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var contexto = scope.ServiceProvider.GetRequiredService<NutriAppDbContext>();
        var paciente = await contexto.Pacientes.SingleAsync(p => p.Id == pacienteId);
        return (await scope.ServiceProvider.GetRequiredService<ITokenService>().GenerarTokenAsync(paciente)).Token;
    }

    private static async Task<int> SembrarDietaNuevaComplementosAsync(ApiPruebasFactory factory, int nutricionistaId, int pacienteId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var contexto = scope.ServiceProvider.GetRequiredService<NutriAppDbContext>();
        var categoria = new CategoriaAlimento { NutricionistaId = nutricionistaId, Nombre = "Catálogo de complementos" };
        var alimento = new Alimento { NutricionistaId = nutricionistaId, Categoria = categoria, Nombre = "Alimento de prueba",
            CantidadBase = 100, UnidadBase = UnidadMedida.Gramos };
        var dieta = new Dieta
        {
            PacienteId = pacienteId, Nombre = "Dieta nueva", Version = 2, FechaInicio = DiaResumen(17), Estado = EstadoDieta.Borrador,
            Hidratacion = new HidratacionDieta { MililitrosDiarios = 2500 },
            Suplementacion = new SuplementacionDieta { Items = [new ItemSuplementacion { Nombre = "Indicación nueva", Orden = 1 }] },
            Comidas = [new Comida { Nombre = "Almuerzo", Tipo = TipoComida.Almuerzo, Secciones = [new SeccionComida
            {
                Nombre = "General", Tipo = TipoSeccionComida.General, Opciones = [new OpcionSeccionComida
                { Items = [new ItemOpcionComida { Alimento = alimento, Cantidad = 100, UnidadMedida = UnidadMedida.Gramos }] }]
            }]}]
        };
        contexto.Dietas.Add(dieta);
        await contexto.SaveChangesAsync();
        return dieta.Id;
    }
}
