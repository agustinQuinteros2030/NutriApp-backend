using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NutriApi.DTOs.RegistroDiario;
using NutriApi.DTOs.SeguimientoSemanal;
using NutriApi.Tests.Infraestructura;
using NutriApp.Data;

namespace NutriApi.Tests.Integracion.Auth;

public partial class AutorizacionHttpTests
{
    [Fact]
    public async Task ObjetivosPasos_ConservaLaVigenciaAnteriorYActualizaUnaSolaVezPorFechaLocal()
    {
        var reloj = new RelojSeguimientoPrueba();
        reloj.Adelantar(TimeSpan.FromDays(-2));
        await using var factory = new ApiPruebasFactory { Reloj = reloj };
        var escenario = await CrearEscenarioAsync(factory);
        using var profesional = CrearCliente(factory, escenario.TokenNutricionista);
        using var paciente = CrearCliente(factory, escenario.TokenPaciente);
        var primeraCreacion = reloj.GetUtcNow().UtcDateTime;

        await ConfigurarObjetivoPasosAsync(profesional, escenario.PacienteId, 1000);
        await ConfigurarObjetivoPasosAsync(profesional, escenario.PacienteId, 1000);
        reloj.Adelantar(TimeSpan.FromDays(2));
        var segundaCreacion = reloj.GetUtcNow().UtcDateTime;
        await ConfigurarObjetivoPasosAsync(profesional, escenario.PacienteId, 2000);
        reloj.Adelantar(TimeSpan.FromMinutes(5));
        await ConfigurarObjetivoPasosAsync(profesional, escenario.PacienteId, 3000, habilitado: false);
        await ConfigurarObjetivoPasosAsync(profesional, escenario.PacienteId, 4000);
        await ConfigurarObjetivoPasosAsync(profesional, escenario.PacienteId, 4000);

        var primero = new VigenciaObjetivoPasosDto(DiaResumen(14), DiaResumen(15), 1000, true, primeraCreacion);
        var segundo = new VigenciaObjetivoPasosDto(DiaResumen(16), null, 4000, true, segundaCreacion);
        var ruta = $"{RutaSeguimientoProfesional(escenario.PacienteId)}/objetivos-pasos";
        Assert.Equal(new[] { primero, segundo }, await profesional.GetFromJsonAsync<VigenciaObjetivoPasosDto[]>(ruta));
        Assert.Equal(new[] { primero }, await paciente.GetFromJsonAsync<VigenciaObjetivoPasosDto[]>(
            $"{RutaDiariaPaciente}/objetivos-pasos?desde=2026-12-15&hasta=2026-12-15"));
        Assert.Equal(new[] { segundo }, await profesional.GetFromJsonAsync<VigenciaObjetivoPasosDto[]>($"{ruta}?desde=2026-12-16"));
        Assert.Empty((await profesional.GetFromJsonAsync<VigenciaObjetivoPasosDto[]>($"{ruta}?hasta=2026-12-13"))!);

        await using var scope = factory.Services.CreateAsyncScope();
        var bd = scope.ServiceProvider.GetRequiredService<NutriAppDbContext>();
        Assert.Equal(2, await bd.HistorialObjetivosPasos.CountAsync());
        Assert.Equal(4000, (await bd.ConfiguracionesSeguimientoDiarioPacientes.SingleAsync()).ObjetivoDiarioPasos);
    }

    [Fact]
    public async Task ObjetivosPasos_EvaluaConDatosHistoricosYDistingueCeroAusenciaYDesactivacion()
    {
        var reloj = new RelojSeguimientoPrueba();
        reloj.Adelantar(TimeSpan.FromDays(-1));
        await using var factory = new ApiPruebasFactory { Reloj = reloj };
        var escenario = await CrearEscenarioAsync(factory);
        using var profesional = CrearCliente(factory, escenario.TokenNutricionista);
        using var paciente = CrearCliente(factory, escenario.TokenPaciente);
        var pacienteId = escenario.PacienteId;

        await ConfigurarObjetivoPasosAsync(profesional, pacienteId, 0);
        await RegistrarPasosParaObjetivosAsync(paciente, 14, 12000);
        await RegistrarPasosParaObjetivosAsync(paciente, 15, 0);
        reloj.Adelantar(TimeSpan.FromDays(1));
        await ConfigurarObjetivoPasosAsync(profesional, pacienteId, 2000);
        reloj.Adelantar(TimeSpan.FromDays(1));
        await ConfigurarObjetivoPasosAsync(profesional, pacienteId, 5000);
        await RegistrarPasosParaObjetivosAsync(paciente, 17, 7000);
        await ConfigurarObjetivoPasosAsync(profesional, pacienteId, 5000, habilitado: false);
        reloj.Adelantar(TimeSpan.FromDays(1));
        await ConfigurarObjetivoPasosAsync(profesional, pacienteId, null);
        await RegistrarPasosParaObjetivosAsync(paciente, 18, 0);
        reloj.Adelantar(TimeSpan.FromDays(1));
        await ConfigurarObjetivoPasosAsync(profesional, pacienteId, 6000);
        await RegistrarPasosParaObjetivosAsync(paciente, 19, 5999);
        reloj.Adelantar(TimeSpan.FromDays(1));

        var semanal = (await paciente.GetFromJsonAsync<ResumenSemanalSeguimientoDiarioDto>($"{RutaDiariaPaciente}/resumen-semanal"))!;
        var cumplimiento = semanal.CumplimientoPasos!;
        Assert.Equal(24999, semanal.TotalPasos);
        Assert.Equal(4999.80m, semanal.PromedioPasos);
        Assert.Equal(1, semanal.DiasQueAlcanzaronObjetivo);
        Assert.Equal(new[]
        {
            new CumplimientoDiarioPasosDto(DiaResumen(14), 12000, null, null, null),
            new CumplimientoDiarioPasosDto(DiaResumen(15), 0, 0, true, true),
            new CumplimientoDiarioPasosDto(DiaResumen(16), null, 2000, true, null),
            new CumplimientoDiarioPasosDto(DiaResumen(17), 7000, 5000, false, null),
            new CumplimientoDiarioPasosDto(DiaResumen(18), 0, null, true, null),
            new CumplimientoDiarioPasosDto(DiaResumen(19), 5999, 6000, true, false),
            new CumplimientoDiarioPasosDto(DiaResumen(20), null, 6000, true, null)
        }, cumplimiento.Dias);
        Assert.Equal(5, cumplimiento.DiasRegistrados);
        Assert.Equal(4, cumplimiento.DiasConObjetivoConocidoYHabilitado);
        Assert.Equal(2, cumplimiento.DiasEvaluables);
        Assert.Equal(1, cumplimiento.DiasCumplidos);
        Assert.Equal(50m, cumplimiento.PorcentajeCumplimiento);
        Assert.Equal(2, cumplimiento.DiasSinRegistro);
        Assert.Equal(2, cumplimiento.DiasSinObjetivoHistoricoConocido);
        Assert.Equal(1, cumplimiento.DiasSinVigenciaHistorica);

        var integral = (await profesional.GetFromJsonAsync<ResumenSeguimientoSemanalDto>(RutaResumenIntegral(pacienteId)))!;
        Assert.True(integral.Disponibilidad.HistorialObjetivosPasos);
        Assert.Equal(2, integral.Pasos.Actual.DiasRegistradosConObjetivoVerificable);
        Assert.Equal(50m, integral.Pasos.Actual.PorcentajeCumplimiento);
        Assert.Equal(cumplimiento.Dias, integral.Pasos.Actual.Cumplimiento!.Dias);
        Assert.Equal(0, integral.Pasos.Anterior.Cumplimiento!.DiasEvaluables);
        Assert.Equal(7, integral.Pasos.Anterior.Cumplimiento.DiasSinVigenciaHistorica);
        Assert.Null(integral.Pasos.Anterior.PorcentajeCumplimiento);
    }

    [Fact]
    public async Task ObjetivosPasos_RestringeHistorialPorRolYPropiedadYValidaLosFiltros()
    {
        await using var factory = new ApiPruebasFactory { Reloj = new RelojSeguimientoPrueba() };
        var escenario = await CrearEscenarioAsync(factory);
        using var profesional = CrearCliente(factory, escenario.TokenNutricionista);
        using var paciente = CrearCliente(factory, escenario.TokenPaciente);
        using var anonimo = CrearCliente(factory);
        var propia = $"{RutaSeguimientoProfesional(escenario.PacienteId)}/objetivos-pasos";
        var ajena = $"{RutaSeguimientoProfesional(escenario.PacienteAjenoId)}/objetivos-pasos";
        await ConfigurarObjetivoPasosAsync(profesional, escenario.PacienteId, 4500);
        await ConfigurarObjetivoPasosAsync(profesional, escenario.OtroPacientePropioId, 9300);

        var autor = await paciente.GetFromJsonAsync<VigenciaObjetivoPasosDto[]>(
            $"{RutaDiariaPaciente}/objetivos-pasos?pacienteId={escenario.OtroPacientePropioId}");
        Assert.Equal(4500, Assert.Single(autor!).ObjetivoPasos);
        using var accesoAjeno = await profesional.GetAsync(ajena);
        using var rolPaciente = await paciente.GetAsync(propia);
        using var rolProfesional = await profesional.GetAsync($"{RutaDiariaPaciente}/objetivos-pasos");
        using var sinSesion = await anonimo.GetAsync(propia);
        using var rangoInvalido = await profesional.GetAsync($"{propia}?desde=2026-12-16&hasta=2026-12-15");
        using var rangoFuturo = await profesional.GetAsync($"{propia}?hasta=2026-12-17");
        Assert.Equal(HttpStatusCode.NotFound, accesoAjeno.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, rolPaciente.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, rolProfesional.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, sinSesion.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, rangoInvalido.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, rangoFuturo.StatusCode);
    }

    [Fact]
    public async Task ObjetivosPasos_ConservaInformesAnterioresYLaHuellaCambiaConElObjetivoAplicable()
    {
        var proveedor = new ProveedorSeguimientoPrueba();
        var reloj = new RelojSeguimientoPrueba();
        await using var factory = FactoryAnalisisSeguimiento(proveedor, reloj);
        var escenario = await CrearEscenarioAsync(factory);
        var pacienteId = escenario.PacienteId;
        await SembrarAnalisisSeguimientoAsync(factory, pacienteId);
        using var profesional = CrearCliente(factory, escenario.TokenNutricionista);
        using var paciente = CrearCliente(factory, escenario.TokenPaciente);
        var ruta = RutaAnalisisSeguimiento(pacienteId);
        reloj.Adelantar(TimeSpan.FromDays(7));

        using var solicitudHistorica = await profesional.PostAsJsonAsync(ruta, new { fecha = "2026-12-16" });
        solicitudHistorica.EnsureSuccessStatusCode();
        var anterior = (await solicitudHistorica.Content.ReadFromJsonAsync<InformeSeguimientoSemanalIADto>())!;
        Assert.Null(Assert.Single(anterior.Indicadores, i => i.Codigo == "pasos").Actual.CumplimientoDiarioPasos);

        // La fila preexistente de configuración carecía de una fecha comprobable para la semana analizada.
        await ConfigurarObjetivoPasosAsync(profesional, pacienteId, 4500);
        using var solicitudReutilizada = await profesional.PostAsJsonAsync(ruta, new { fecha = "2026-12-16" });
        solicitudReutilizada.EnsureSuccessStatusCode();
        var reutilizado = (await solicitudReutilizada.Content.ReadFromJsonAsync<InformeSeguimientoSemanalIADto>())!;
        Assert.True(reutilizado.Reutilizado);
        Assert.Equal(anterior.InformeId, reutilizado.InformeId);
        Assert.Equal(anterior.HuellaContexto, reutilizado.HuellaContexto);
        Assert.Single(proveedor.Solicitudes);

        await RegistrarPasosParaObjetivosAsync(paciente, 23, 5000);
        await GuardarCuerpoSeguimientoAsync<BienestarDiarioDto>(paciente, $"{RutaDiariaPaciente}/bienestar",
            new { fecha = "2026-12-23", horasSueno = 8m });
        using var primeraVersion = await profesional.PostAsJsonAsync(ruta, new { });
        primeraVersion.EnsureSuccessStatusCode();
        var informe = (await primeraVersion.Content.ReadFromJsonAsync<InformeSeguimientoSemanalIADto>())!;
        var pasos = Assert.Single(informe.Indicadores, i => i.Codigo == "pasos").Actual;
        Assert.Equal(100m, pasos.Valores["porcentajeCumplimiento"]);
        Assert.Equal(4500, pasos.CumplimientoDiarioPasos![2].ObjetivoPasos);

        await ConfigurarObjetivoPasosAsync(profesional, pacienteId, 4800);
        using var segundaVersion = await profesional.PostAsJsonAsync(ruta, new { });
        segundaVersion.EnsureSuccessStatusCode();
        var nuevo = (await segundaVersion.Content.ReadFromJsonAsync<InformeSeguimientoSemanalIADto>())!;
        Assert.Equal(2, nuevo.VersionSemana);
        Assert.NotEqual(informe.HuellaContexto, nuevo.HuellaContexto);
        Assert.Equal(100m, Assert.Single(nuevo.Indicadores, i => i.Codigo == "pasos").Actual.Valores["porcentajeCumplimiento"]);

        using var contexto = JsonDocument.Parse(proveedor.Solicitudes.Last().Contexto);
        Assert.True(contexto.RootElement.GetProperty("disponibilidad").GetProperty("historialObjetivosPasos").GetBoolean());
        Assert.DoesNotContain("2026-12", contexto.RootElement.GetRawText());
        var guardado = (await profesional.GetFromJsonAsync<InformeSeguimientoSemanalIADto>(
            $"{RutaHistorialSeguimientoIA(pacienteId)}/{informe.InformeId}"))!;
        Assert.Equal(4500, Assert.Single(guardado.Indicadores, i => i.Codigo == "pasos").Actual.CumplimientoDiarioPasos![2].ObjetivoPasos);
        Assert.Equal(3, proveedor.Solicitudes.Count);
    }

    private static Task<ConfiguracionSeguimientoDiarioDto> ConfigurarObjetivoPasosAsync(HttpClient profesional,
        int pacienteId, int? objetivo, bool habilitado = true) => GuardarCuerpoSeguimientoAsync<ConfiguracionSeguimientoDiarioDto>(
            profesional, $"{RutaSeguimientoProfesional(pacienteId)}/configuracion", new ConfiguracionSeguimientoDiarioDto(objetivo, habilitado, false, null, []));

    private static Task<PasosDiariosDto> RegistrarPasosParaObjetivosAsync(HttpClient paciente, int dia, int pasos) =>
        GuardarCuerpoSeguimientoAsync<PasosDiariosDto>(paciente, $"{RutaDiariaPaciente}/pasos", new { fecha = DiaResumen(dia), pasos });
}
