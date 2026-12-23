using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NutriApi.DTOs.RegistroDiario;
using NutriApi.Services.RegistroDiario;
using NutriApi.Tests.Infraestructura;
using NutriApp.Data;
using NutriApp.Models.Pacientes;
using NutriApp.Models.Seguimiento;

namespace NutriApi.Tests.Integracion.Auth;

public partial class AutorizacionHttpTests
{
    private const string RutaDiariaPaciente = "/api/paciente/seguimiento-diario";
    private const string RangoSemana = "desde=2026-12-14&hasta=2026-12-16";

    [Fact]
    public async Task SeguimientoDiario_PasosUsanLaIdentidadDelJwtYCorrigenUnSoloRegistro()
    {
        var reloj = new RelojSeguimientoPrueba();
        await using var factory = new ApiPruebasFactory { Reloj = reloj };
        var escenario = await CrearEscenarioAsync(factory);
        using var paciente = CrearCliente(factory, escenario.TokenPaciente);
        using var profesional = CrearCliente(factory, escenario.TokenNutricionista);
        var rutaProfesional = RutaSeguimientoProfesional(escenario.PacienteId);

        using var deshabilitado = await paciente.PutAsJsonAsync(
            $"{RutaDiariaPaciente}/pasos", new { fecha = "2026-12-16", pasos = 0 }
        );
        Assert.Equal(HttpStatusCode.Conflict, deshabilitado.StatusCode);
        await GuardarCuerpoSeguimientoAsync<ConfiguracionSeguimientoDiarioDto>(
            profesional, $"{rutaProfesional}/configuracion", new ConfiguracionSeguimientoDiarioDto(4500, true, false, null, [])
        );

        var registrado = await GuardarCuerpoSeguimientoAsync<PasosDiariosDto>(
            paciente, $"{RutaDiariaPaciente}/pasos?pacienteId={escenario.OtroPacientePropioId}",
            new { fecha = "2026-12-16", pasos = 0, pacienteId = escenario.OtroPacientePropioId }
        );
        Assert.Equal(escenario.PacienteId, registrado.PacienteId);
        Assert.Equal(0, registrado.Pasos);
        Assert.Equal(reloj.GetUtcNow().UtcDateTime, registrado.FechaCreacion);
        Assert.Null(registrado.FechaActualizacion);

        reloj.Adelantar(TimeSpan.FromMinutes(10));
        var corregido = await GuardarCuerpoSeguimientoAsync<PasosDiariosDto>(
            paciente, $"{RutaDiariaPaciente}/pasos", new { fecha = "2026-12-16", pasos = 4500 }
        );
        Assert.Equal(registrado.FechaCreacion, corregido.FechaCreacion);
        Assert.Equal(reloj.GetUtcNow().UtcDateTime, corregido.FechaActualizacion);
        var historial = await profesional.GetFromJsonAsync<PasosDiariosDto[]>($"{rutaProfesional}/pasos?{RangoSemana}");
        Assert.Equal(corregido, Assert.Single(historial!));
        Assert.Empty((await profesional.GetFromJsonAsync<PasosDiariosDto[]>(
            $"{RutaSeguimientoProfesional(escenario.OtroPacientePropioId)}/pasos?{RangoSemana}"
        ))!);

        await GuardarCuerpoSeguimientoAsync<ConfiguracionSeguimientoDiarioDto>(
            profesional, $"{rutaProfesional}/configuracion", new ConfiguracionSeguimientoDiarioDto(4500, false, false, null, [])
        );
        using var correccionDeshabilitada = await paciente.PutAsJsonAsync(
            $"{RutaDiariaPaciente}/pasos", new { fecha = "2026-12-16", pasos = 2000 }
        );
        Assert.Equal(HttpStatusCode.Conflict, correccionDeshabilitada.StatusCode);
        Assert.Equal(corregido, Assert.Single((await paciente.GetFromJsonAsync<PasosDiariosDto[]>(
            $"{RutaDiariaPaciente}/pasos?{RangoSemana}"
        ))!));
    }

    [Fact]
    public async Task SeguimientoDiario_ResumenReusaPesosYCalculaSoloSobreDiasRegistrados()
    {
        await using var factory = new ApiPruebasFactory { Reloj = new RelojSeguimientoPrueba() };
        var escenario = await CrearEscenarioAsync(factory);
        using var paciente = CrearCliente(factory, escenario.TokenPaciente);
        using var profesional = CrearCliente(factory, escenario.TokenNutricionista);
        var rutaProfesional = RutaSeguimientoProfesional(escenario.PacienteId);
        using (var scope = factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<NutriAppDbContext>();
            context.PerfilesPacientes.Add(new PerfilPaciente
            {
                PacienteId = escenario.PacienteId,
                PesoInicial = 91
            });
            context.SeguimientosSemanalesPacientes.AddRange(
                new SeguimientoSemanalPaciente
                {
                    PacienteId = escenario.PacienteId,
                    FechaInicioSemana = new DateOnly(2026, 12, 7),
                    FechaFinSemana = new DateOnly(2026, 12, 13),
                    FechaRespuesta = new DateTime(2026, 12, 15, 2, 0, 0, DateTimeKind.Utc),
                    PesoActual = 81m
                },
                new SeguimientoSemanalPaciente
                {
                    PacienteId = escenario.PacienteId,
                    FechaInicioSemana = new DateOnly(2026, 12, 14),
                    FechaFinSemana = new DateOnly(2026, 12, 20),
                    FechaRespuesta = new DateTime(2026, 12, 16, 14, 0, 0, DateTimeKind.Utc),
                    PesoActual = 80m
                }
            );
            await context.SaveChangesAsync();
        }

        var semanal = await GuardarCuerpoSeguimientoAsync<PesoDiarioDto>(
            paciente, $"{RutaDiariaPaciente}/peso", new { fecha = "2026-12-14", pesoKg = 81m }
        );
        Assert.Equal("SeguimientoSemanal", semanal.Origen);
        var registro = await GuardarCuerpoSeguimientoAsync<RegistroDiarioPacienteDto>(
            paciente, "/api/paciente/registros-diarios", new { fecha = "2026-12-16", cinturaCm = 99m }
        );
        var peso = await GuardarCuerpoSeguimientoAsync<PesoDiarioDto>(
            paciente, $"{RutaDiariaPaciente}/peso", new { fecha = "2026-12-16", pesoKg = 79.25m }
        );
        Assert.Equal("RegistroDiario", peso.Origen);
        var diario = await paciente.GetFromJsonAsync<RegistroDiarioPacienteDto>("/api/paciente/registros-diarios/2026-12-16");
        Assert.Equal(registro.Id, diario!.Id);
        Assert.Equal(99m, diario.CinturaCm);
        Assert.Equal(79.25m, diario.PesoKg);
        var checkInActualizado = await GuardarCuerpoSeguimientoAsync<RegistroDiarioPacienteDto>(
            paciente, "/api/paciente/registros-diarios", new { fecha = "2026-12-16", cinturaCm = 98m }
        );
        Assert.Equal(79.25m, checkInActualizado.PesoKg);

        await GuardarCuerpoSeguimientoAsync<ConfiguracionSeguimientoDiarioDto>(
            profesional, $"{rutaProfesional}/configuracion", new ConfiguracionSeguimientoDiarioDto(4000, true, false, null, [])
        );
        await GuardarCuerpoSeguimientoAsync<PasosDiariosDto>(
            paciente, $"{RutaDiariaPaciente}/pasos", new { fecha = "2026-12-14", pasos = 0 }
        );
        await GuardarCuerpoSeguimientoAsync<PasosDiariosDto>(
            paciente, $"{RutaDiariaPaciente}/pasos", new { fecha = "2026-12-16", pasos = 4500 }
        );

        var resumen = await paciente.GetFromJsonAsync<ResumenSemanalSeguimientoDiarioDto>($"{RutaDiariaPaciente}/resumen-semanal");
        Assert.Equal(new DateOnly(2026, 12, 14), resumen!.Desde);
        Assert.Equal(new DateOnly(2026, 12, 20), resumen.Hasta);
        Assert.Equal(4000, resumen.ObjetivoDiarioPasos);
        Assert.Equal(2, resumen.DiasConPasos);
        Assert.Equal(1, resumen.DiasQueAlcanzaronObjetivo);
        Assert.Equal(4500L, resumen.TotalPasos);
        Assert.Equal(2250m, resumen.PromedioPasos);
        Assert.Equal(0, resumen.Pasos[0].Pasos);
        Assert.Equal(new[] { semanal, peso }, resumen.Pesos);
        Assert.Equal(-1.75m, resumen.EvolucionPeso!.VariacionKg);
        Assert.Equal(91m, resumen.PesoInicialProfesionalKg);

        var historial = await profesional.GetFromJsonAsync<PesoDiarioDto[]>($"{rutaProfesional}/peso?{RangoSemana}");
        Assert.Equal(resumen.Pesos, historial);
        using var comprobacion = factory.Services.CreateScope();
        var bd = comprobacion.ServiceProvider.GetRequiredService<NutriAppDbContext>();
        Assert.Equal(1, await bd.RegistrosDiariosPacientes.CountAsync(r => r.PacienteId == escenario.PacienteId));
        Assert.Equal(80m, await bd.SeguimientosSemanalesPacientes
            .Where(s => s.PacienteId == escenario.PacienteId && s.FechaInicioSemana == new DateOnly(2026, 12, 14))
            .Select(s => s.PesoActual).SingleAsync());

        var corregidoAlSemanal = await GuardarCuerpoSeguimientoAsync<PesoDiarioDto>(
            paciente, $"{RutaDiariaPaciente}/peso", new { fecha = "2026-12-16", pesoKg = 80m }
        );
        Assert.Equal("SeguimientoSemanal", corregidoAlSemanal.Origen);
        var checkInConservado = await paciente.GetFromJsonAsync<RegistroDiarioPacienteDto>("/api/paciente/registros-diarios/2026-12-16");
        Assert.Equal(registro.Id, checkInConservado!.Id);
        Assert.Equal(98m, checkInConservado.CinturaCm);
        Assert.Null(checkInConservado.PesoKg);
    }

    [Fact]
    public void SeguimientoDiario_RecordatoriosNpgsqlResuelveConfiguracionYRegistrosEnUnaConsulta()
    {
        var opciones = new DbContextOptionsBuilder<NutriAppDbContext>()
            .UseNpgsql("Host=localhost;Database=prueba")
            .Options;
        using var contexto = new NutriAppDbContext(opciones);
        var sql = new RegistroDiarioService(contexto)
            .ConsultarRecordatorios(1, new DateOnly(2026, 12, 16))
            .Take(2).ToQueryString();

        Assert.Contains("LEFT JOIN", sql);
        Assert.Equal(3, sql.Split("EXISTS (").Length - 1);
        Assert.DoesNotContain("ORDER BY", sql);
    }

    [Theory]
    [InlineData(16, 2, 59, false)]
    [InlineData(16, 3, 0, true)]
    [InlineData(17, 2, 59, true)]
    [InlineData(17, 3, 0, false)]
    public async Task SeguimientoDiario_RecordatoriosSinConfiguracionRespetanLimitesDelDiaLocal(
        int dia, int hora, int minuto, bool registrado)
    {
        await using var factory = new ApiPruebasFactory { Reloj = new RelojSeguimientoPrueba() };
        var escenario = await CrearEscenarioAsync(factory);
        await using var scope = factory.Services.CreateAsyncScope();
        var bd = scope.ServiceProvider.GetRequiredService<NutriAppDbContext>();
        bd.SeguimientosSemanalesPacientes.Add(new SeguimientoSemanalPaciente
        {
            PacienteId = escenario.PacienteId,
            FechaInicioSemana = new DateOnly(2026, 12, 14),
            FechaFinSemana = new DateOnly(2026, 12, 20),
            FechaRespuesta = new DateTime(2026, 12, dia, hora, minuto, 0, DateTimeKind.Utc),
            PesoActual = 78.5m
        });
        await bd.SaveChangesAsync();

        using var paciente = CrearCliente(factory, escenario.TokenPaciente);
        var estado = await paciente.GetFromJsonAsync<RecordatoriosSeguimientoDiarioDto>(
            $"{RutaDiariaPaciente}/recordatorios");
        Assert.NotNull(estado);
        Assert.Equal(registrado, estado.PesoRegistrado);
        Assert.False(estado.FaltaRegistrarPeso);
        Assert.False(estado.FaltaRegistrarPasos);
    }

    [Fact]
    public async Task SeguimientoDiario_RecordatoriosUsanDiaLocalYReconocenElRegistroDeCeroPasos()
    {
        var reloj = new RelojSeguimientoPrueba();
        await using var factory = new ApiPruebasFactory { Reloj = reloj };
        var escenario = await CrearEscenarioAsync(factory);
        using var paciente = CrearCliente(factory, escenario.TokenPaciente);
        using var profesional = CrearCliente(factory, escenario.TokenNutricionista);
        var ruta = $"{RutaDiariaPaciente}/recordatorios";
        var inicial = await paciente.GetFromJsonAsync<RecordatoriosSeguimientoDiarioDto>(ruta);
        // El reloj UTC ya está en jueves. En Buenos Aires todavía es miércoles.
        Assert.Equal(new DateOnly(2026, 12, 16), inicial!.Fecha);
        Assert.False(inicial.CorrespondeRegistrarPeso);
        Assert.False(inicial.FaltaRegistrarPasos);
        var resumenInicial = await paciente.GetFromJsonAsync<ResumenSemanalSeguimientoDiarioDto>(
            $"{RutaDiariaPaciente}/resumen-semanal"
        );
        Assert.Null(resumenInicial!.PromedioPasos);
        Assert.Null(resumenInicial.DiasQueAlcanzaronObjetivo);
        Assert.Null(resumenInicial.EvolucionPeso);
        Assert.Equal(0L, resumenInicial.TotalPasos);

        await GuardarCuerpoSeguimientoAsync<ConfiguracionSeguimientoDiarioDto>(
            profesional, $"{RutaSeguimientoProfesional(escenario.PacienteId)}/configuracion",
            new ConfiguracionSeguimientoDiarioDto(null, true, true, "DiasSeleccionados", [5, 3])
        );
        var pendiente = await paciente.GetFromJsonAsync<RecordatoriosSeguimientoDiarioDto>(ruta);
        Assert.True(pendiente!.CorrespondeRegistrarPeso);
        Assert.True(pendiente.FaltaRegistrarPeso);
        Assert.True(pendiente.FaltaRegistrarPasos);
        Assert.Equal(new[] { 3, 5 }, pendiente.Configuracion.DiasPesaje);

        await GuardarCuerpoSeguimientoAsync<PesoDiarioDto>(
            paciente, $"{RutaDiariaPaciente}/peso", new { fecha = "2026-12-16", pesoKg = 78m }
        );
        await GuardarCuerpoSeguimientoAsync<PasosDiariosDto>(
            paciente, $"{RutaDiariaPaciente}/pasos", new { fecha = "2026-12-16", pasos = 0 }
        );
        var completo = await paciente.GetFromJsonAsync<RecordatoriosSeguimientoDiarioDto>(ruta);
        Assert.True(completo!.PesoRegistrado);
        Assert.True(completo.CorrespondeRegistrarPeso);
        Assert.False(completo.FaltaRegistrarPeso);
        Assert.False(completo.FaltaRegistrarPasos);
        reloj.Adelantar(TimeSpan.FromHours(1));
        var jueves = await paciente.GetFromJsonAsync<RecordatoriosSeguimientoDiarioDto>(ruta);
        Assert.Equal(new DateOnly(2026, 12, 17), jueves!.Fecha);
        Assert.False(jueves.CorrespondeRegistrarPeso);
        Assert.False(jueves.PesoRegistrado);
        Assert.True(jueves.FaltaRegistrarPasos);
    }

    [Fact]
    public async Task SeguimientoDiario_UsaElPesoSemanalParaResolverElRecordatorio()
    {
        await using var factory = new ApiPruebasFactory { Reloj = new RelojSeguimientoPrueba() };
        var escenario = await CrearEscenarioAsync(factory);
        using var paciente = CrearCliente(factory, escenario.TokenPaciente);
        using var profesional = CrearCliente(factory, escenario.TokenNutricionista);
        var configuracion = $"{RutaSeguimientoProfesional(escenario.PacienteId)}/configuracion";
        await GuardarCuerpoSeguimientoAsync<ConfiguracionSeguimientoDiarioDto>(
            profesional, configuracion, new ConfiguracionSeguimientoDiarioDto(null, false, true, "Semanal", [5])
        );
        var otroDia = await paciente.GetFromJsonAsync<RecordatoriosSeguimientoDiarioDto>($"{RutaDiariaPaciente}/recordatorios");
        Assert.False(otroDia!.CorrespondeRegistrarPeso);

        await GuardarCuerpoSeguimientoAsync<ConfiguracionSeguimientoDiarioDto>(
            profesional, configuracion, new ConfiguracionSeguimientoDiarioDto(null, false, true, "Semanal", [3])
        );
        var diaDePesaje = await paciente.GetFromJsonAsync<RecordatoriosSeguimientoDiarioDto>($"{RutaDiariaPaciente}/recordatorios");
        Assert.True(diaDePesaje!.FaltaRegistrarPeso);

        using (var scope = factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<NutriAppDbContext>();
            context.SeguimientosSemanalesPacientes.Add(new SeguimientoSemanalPaciente
            {
                PacienteId = escenario.PacienteId,
                FechaInicioSemana = new DateOnly(2026, 12, 14),
                FechaFinSemana = new DateOnly(2026, 12, 20),
                FechaRespuesta = new DateTime(2026, 12, 17, 1, 0, 0, DateTimeKind.Utc),
                PesoActual = 78.5m
            });
            await context.SaveChangesAsync();
        }

        await GuardarCuerpoSeguimientoAsync<ConfiguracionSeguimientoDiarioDto>(
            profesional, configuracion, new ConfiguracionSeguimientoDiarioDto(null, false, true, "Diaria", [])
        );
        var registrado = await paciente.GetFromJsonAsync<RecordatoriosSeguimientoDiarioDto>($"{RutaDiariaPaciente}/recordatorios");
        Assert.True(registrado!.CorrespondeRegistrarPeso);
        Assert.True(registrado.PesoRegistrado);
        Assert.False(registrado.FaltaRegistrarPeso);
    }

    [Fact]
    public async Task SeguimientoDiario_RechazaDatosInvalidosYProtegeLasRutas()
    {
        await using var factory = new ApiPruebasFactory { Reloj = new RelojSeguimientoPrueba() };
        var escenario = await CrearEscenarioAsync(factory);
        using var paciente = CrearCliente(factory, escenario.TokenPaciente);
        using var profesional = CrearCliente(factory, escenario.TokenNutricionista);
        using var anonimo = CrearCliente(factory);
        var propia = RutaSeguimientoProfesional(escenario.PacienteId);
        var ajena = RutaSeguimientoProfesional(escenario.PacienteAjenoId);
        using var accesoAnonimo = await anonimo.GetAsync($"{RutaDiariaPaciente}/recordatorios");
        using var escrituraProfesional = await profesional.PutAsJsonAsync(
            $"{RutaDiariaPaciente}/pasos", new { fecha = "2026-12-16", pasos = 100 }
        );
        using var accesoPaciente = await paciente.GetAsync($"{propia}/configuracion");
        using var lecturaAjena = await profesional.GetAsync($"{ajena}/peso?{RangoSemana}");
        using var resumenAjeno = await profesional.GetAsync($"{ajena}/resumen-semanal");
        using var configuracionAjena = await profesional.PutAsJsonAsync(
            $"{ajena}/configuracion", new ConfiguracionSeguimientoDiarioDto(null, true, true, "Semanal", [3])
        );
        Assert.Equal(HttpStatusCode.Unauthorized, accesoAnonimo.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, escrituraProfesional.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, accesoPaciente.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, lecturaAjena.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, resumenAjeno.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, configuracionAjena.StatusCode);

        object[] pasosInvalidos =
        [
            new { fecha = "2026-12-16", pasos = -1 },
            new { fecha = "2026-12-16", pasos = 1.25 },
            new { fecha = "2026-12-16" },
            new { fecha = "2026-12-17", pasos = 1 }
        ];
        foreach (var dto in pasosInvalidos)
        {
            using var respuesta = await paciente.PutAsJsonAsync($"{RutaDiariaPaciente}/pasos", dto);
            Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
        }

        using var pesoInvalido = await paciente.PutAsJsonAsync(
            $"{RutaDiariaPaciente}/peso", new { fecha = "2026-12-16", pesoKg = 77.123m }
        );
        using var rangoInvertido = await paciente.GetAsync($"{RutaDiariaPaciente}/peso?desde=2026-12-16&hasta=2026-12-14");
        using var rangoIncompleto = await paciente.GetAsync($"{RutaDiariaPaciente}/pasos?desde=2026-12-14");
        Assert.Equal(HttpStatusCode.BadRequest, pesoInvalido.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, rangoInvertido.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, rangoIncompleto.StatusCode);

        ConfiguracionSeguimientoDiarioDto[] configuracionesInvalidas =
        [
            new(-100, true, false, null, []),
            new(null, true, true, null, []),
            new(null, true, true, "Semanal", [3, 5]),
            new(null, true, true, "Diaria", [3]),
            new(null, true, true, "DiasSeleccionados", [3, 3]),
            new(null, true, true, "1", [])
        ];
        foreach (var dto in configuracionesInvalidas)
        {
            using var respuesta = await profesional.PutAsJsonAsync($"{propia}/configuracion", dto);
            Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
        }
    }

    private static string RutaSeguimientoProfesional(int pacienteId) => $"/api/pacientes/{pacienteId}/seguimiento-diario";

    private static async Task<T> GuardarCuerpoSeguimientoAsync<T>(HttpClient cliente, string ruta, object dto)
    {
        using var respuesta = await cliente.PutAsJsonAsync(ruta, dto);
        Assert.True(respuesta.IsSuccessStatusCode, $"{(int)respuesta.StatusCode} {await respuesta.Content.ReadAsStringAsync()}");
        return (await respuesta.Content.ReadFromJsonAsync<T>())!;
    }

    private sealed class RelojSeguimientoPrueba : TimeProvider
    {
        private DateTimeOffset _ahora = new(2026, 12, 17, 2, 30, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => _ahora;

        public void Adelantar(TimeSpan intervalo) => _ahora = _ahora.Add(intervalo);
    }
}
