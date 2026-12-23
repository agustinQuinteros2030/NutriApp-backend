using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NutriApi.Configuracion;
using NutriApi.DTOs.SeguimientoSemanal;
using NutriApi.Services.Auth;
using NutriApi.Services.InteligenciaArtificial;
using NutriApi.Tests.Infraestructura;
using NutriApp.Data;
using NutriApp.Models.InteligenciaArtificial;
using NutriApp.Models.Seguimiento;

namespace NutriApi.Tests.Integracion.Auth;

public partial class AutorizacionHttpTests
{
    private const string NarrativaPrueba = """
        {
          "resumenGeneral": "Hay registros de pasos y sueño con cobertura limitada.",
          "indicadoresResumen": ["pasos", "horasSueno"],
          "evolucion": [{"texto":"Se dispone de un registro diario de pasos.","indicadores":["pasos"]}],
          "aspectosPositivos": [],
          "aspectosParaRevisar": [{"texto":"Conviene conversar sobre el descanso registrado.","indicadores":["horasSueno"]}],
          "preguntasSugeridas": ["¿Qué circunstancias influyeron en tu descanso?"],
          "limitaciones": ["La cobertura de registros limita la comparación entre semanas."]
        }
        """;

    [Fact]
    public async Task AnalisisSeguimientoIA_GeneraConContextoMinimoYConservaLosValoresDelBackend()
    {
        var proveedor = new ProveedorSeguimientoPrueba();
        var reloj = new RelojSeguimientoPrueba();
        await using var factory = FactoryAnalisisSeguimiento(proveedor, reloj);
        var escenario = await CrearEscenarioAsync(factory);
        await SembrarAnalisisSeguimientoAsync(factory, escenario.PacienteId);
        using var profesional = CrearCliente(factory, escenario.TokenNutricionista);
        var ruta = RutaAnalisisSeguimiento(escenario.PacienteId);
        using var respuesta = await profesional.PostAsync(ruta, null);
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);

        var informe = (await respuesta.Content.ReadFromJsonAsync<InformeSeguimientoSemanalIADto>())!;
        Assert.NotEqual(Guid.Empty, informe.InformeId);
        Assert.False(informe.Reutilizado);
        Assert.Equal(1, informe.VersionSemana);
        Assert.Equal(reloj.GetUtcNow().UtcDateTime, informe.FechaGeneracion);
        Assert.Equal(new DateOnly(2026, 12, 14), informe.PeriodoAnalizado.Desde);
        Assert.Equal(new DateOnly(2026, 12, 16), informe.PeriodoAnalizado.Hasta);
        Assert.Equal("seguimiento-semanal-v1", informe.VersionPrompt);
        Assert.Matches("^[0-9A-F]{64}$", informe.HuellaContexto);
        Assert.Equal(new[] { "pasos", "horasSueno" }, informe.IndicadoresResumen);
        Assert.Equal("pasos", Assert.Single(Assert.Single(informe.Evolucion).Indicadores));
        Assert.Equal("horasSueno", Assert.Single(Assert.Single(informe.AspectosParaRevisar).Indicadores));
        var pasos = Assert.Single(informe.Indicadores, i => i.Codigo == "pasos");
        Assert.Equal(0m, pasos.Actual.Valores["total"]);
        Assert.Equal(1m, pasos.Actual.Valores["diasRegistrados"]);
        Assert.Null(pasos.Actual.Valores["porcentajeCumplimiento"]);
        Assert.Null(pasos.Anterior.Valores["total"]);
        Assert.Empty(informe.AspectosPositivos);
        Assert.DoesNotContain(informe.Indicadores, i => i.Codigo == "suplementacionRegistrada");

        var solicitud = Assert.Single(proveedor.Solicitudes);
        using var contexto = JsonDocument.Parse(solicitud.Contexto);
        Assert.Equal(new[] { "periodoAnalizado", "periodoComparacion", "indicadores", "disponibilidad" },
            contexto.RootElement.EnumerateObject().Select(p => p.Name));
        var referencias = solicitud.EsquemaJson.GetProperty("properties").GetProperty("indicadoresResumen")
            .GetProperty("items").GetProperty("enum").EnumerateArray().Select(r => r.GetString());
        Assert.Equal(new[] { "pasos", "horasSueno" }, referencias);
        foreach (var dato in new[] { "TEXTO_CLINICO_PRIVADO", "paciente@test.local", "Paciente principal", "2026-12", "pacienteId", "7500", "2400", "objetivoPlanActivoActual" })
        {
            Assert.DoesNotContain(dato, solicitud.Contexto, StringComparison.OrdinalIgnoreCase);
        }

        reloj.Adelantar(TimeSpan.FromMinutes(3));
        using var equivalente = await profesional.PostAsJsonAsync(ruta, new { fecha = "2026-12-14" });
        Assert.Equal(HttpStatusCode.OK, equivalente.StatusCode);
        var reutilizado = (await equivalente.Content.ReadFromJsonAsync<InformeSeguimientoSemanalIADto>())!;
        Assert.True(reutilizado.Reutilizado);
        Assert.Equal(informe.InformeId, reutilizado.InformeId);
        Assert.Equal(informe.FechaGeneracion, reutilizado.FechaGeneracion);
        Assert.Equal(informe.HuellaContexto, reutilizado.HuellaContexto);
        Assert.Single(proveedor.Solicitudes);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var bd = scope.ServiceProvider.GetRequiredService<NutriAppDbContext>();
            var registro = await bd.RegistrosDiariosPacientes.SingleAsync();
            registro.HorasSueno = 7m;
            await bd.SaveChangesAsync();
            Assert.Empty(await bd.OperacionesGeneracionIA.ToListAsync());
            var fila = Assert.Single(await bd.OperacionesSeguimientoIA.ToListAsync());
            Assert.Equal(EstadoOperacionSeguimientoIA.Completada, fila.Estado);
            Assert.Equal(informe.InformeId, fila.Id);
            Assert.DoesNotContain("TEXTO_CLINICO_PRIVADO", fila.InformeJson);
            Assert.DoesNotContain("Sos un asistente", fila.InformeJson);
        }

        reloj.Adelantar(TimeSpan.FromMinutes(3));
        using var cambio = await profesional.PostAsJsonAsync(ruta, new { });
        Assert.Equal(HttpStatusCode.OK, cambio.StatusCode);
        var segundaVersion = (await cambio.Content.ReadFromJsonAsync<InformeSeguimientoSemanalIADto>())!;
        Assert.NotEqual(informe.HuellaContexto, segundaVersion.HuellaContexto);
        Assert.NotEqual(informe.InformeId, segundaVersion.InformeId);
        Assert.Equal(2, segundaVersion.VersionSemana);
        Assert.Equal(2, proveedor.Solicitudes.Count);
    }

    [Fact]
    public async Task AnalisisSeguimientoIA_ProtegeRolesPropiedadYFechaAntesDeInvocarElProveedor()
    {
        var proveedor = new ProveedorSeguimientoPrueba();
        await using var factory = FactoryAnalisisSeguimiento(proveedor, new RelojSeguimientoPrueba());
        var escenario = await CrearEscenarioAsync(factory);
        await SembrarAnalisisSeguimientoAsync(factory, escenario.PacienteAjenoId);
        using var profesional = CrearCliente(factory, escenario.TokenNutricionista);
        using var paciente = CrearCliente(factory, escenario.TokenPaciente);
        using var anonimo = CrearCliente(factory);
        var ruta = RutaAnalisisSeguimiento(escenario.PacienteAjenoId);

        using var sinSesion = await anonimo.PostAsJsonAsync(ruta, new { });
        using var rolIncorrecto = await paciente.PostAsJsonAsync(ruta, new { });
        using var ajeno = await profesional.PostAsJsonAsync(ruta, new { pacienteId = escenario.PacienteId });
        using var futuro = await profesional.PostAsJsonAsync(RutaAnalisisSeguimiento(escenario.PacienteId), new { fecha = "2026-12-17" });
        Assert.Equal(HttpStatusCode.Unauthorized, sinSesion.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, rolIncorrecto.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, ajeno.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, futuro.StatusCode);
        Assert.Empty(proveedor.Solicitudes);
    }

    [Fact]
    public async Task AnalisisSeguimientoIA_ElPlanOUnRegistroDeLaSemanaAnteriorNoHabilitanElAnalisis()
    {
        var proveedor = new ProveedorSeguimientoPrueba();
        await using var factory = FactoryAnalisisSeguimiento(proveedor, new RelojSeguimientoPrueba());
        var escenario = await CrearEscenarioAsync(factory);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var bd = scope.ServiceProvider.GetRequiredService<NutriAppDbContext>();
            bd.RegistrosDiariosPacientes.AddRange(
                new RegistroDiarioPaciente { PacienteId = escenario.PacienteId, Fecha = new DateOnly(2026, 12, 7), PesoKg = 81m },
                new RegistroDiarioPaciente { PacienteId = escenario.PacienteId, Fecha = new DateOnly(2026, 12, 16), Observaciones = "TEXTO_CLINICO_PRIVADO" });
            await bd.SaveChangesAsync();
        }

        using var profesional = CrearCliente(factory, escenario.TokenNutricionista);
        using var respuesta = await profesional.PostAsJsonAsync(RutaAnalisisSeguimiento(escenario.PacienteId), new { });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, respuesta.StatusCode);
        Assert.Equal("SinDatos", (await LeerJsonAsync(respuesta)).GetProperty("codigo").GetString());
        Assert.Empty(proveedor.Solicitudes);
    }

    [Fact]
    public async Task AnalisisSeguimientoIA_RespetaDeshabilitacionExplicita()
    {
        var proveedor = new ProveedorSeguimientoPrueba();
        await using var factory = FactoryAnalisisSeguimiento(proveedor, new RelojSeguimientoPrueba(), habilitar: false);
        var escenario = await CrearEscenarioAsync(factory);
        await SembrarAnalisisSeguimientoAsync(factory, escenario.PacienteId);
        using var profesional = CrearCliente(factory, escenario.TokenNutricionista);

        using var respuesta = await profesional.PostAsJsonAsync(RutaAnalisisSeguimiento(escenario.PacienteId), new { });
        Assert.Equal(HttpStatusCode.ServiceUnavailable, respuesta.StatusCode);
        Assert.Equal("Deshabilitado", (await LeerJsonAsync(respuesta)).GetProperty("codigo").GetString());
        Assert.Empty(proveedor.Solicitudes);
    }

    [Fact]
    public async Task AnalisisSeguimientoIA_LimitaPorProfesionalSinBloquearLecturasNiConsumirCuota()
    {
        var proveedor = new ProveedorSeguimientoPrueba();
        await using var factory = FactoryAnalisisSeguimiento(proveedor, new RelojSeguimientoPrueba());
        var escenario = await CrearEscenarioAsync(factory);
        await SembrarAnalisisSeguimientoAsync(factory, escenario.PacienteId);
        await SembrarAnalisisSeguimientoAsync(factory, escenario.PacienteAjenoId);
        using var profesional = CrearCliente(factory, escenario.TokenNutricionista);
        var ruta = RutaAnalisisSeguimiento(escenario.PacienteId);
        for (var i = 0; i < 6; i++)
        {
            using var respuesta = await profesional.PostAsJsonAsync(ruta, new { });
            Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        }

        await CambiarHorasAnalisisAsync(factory, escenario.PacienteId);
        using var exceso = await profesional.PostAsJsonAsync(ruta, new { });
        using var otroPaciente = await profesional.PostAsJsonAsync(
            RutaAnalisisSeguimiento(escenario.OtroPacientePropioId), new { });
        Assert.Equal(HttpStatusCode.TooManyRequests, exceso.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, otroPaciente.StatusCode);
        Assert.Single(proveedor.Solicitudes);

        using var historial = await profesional.GetAsync(RutaHistorialSeguimientoIA(escenario.PacienteId));
        using var consumo = await profesional.GetAsync(RutaConsumoSeguimientoIA);
        Assert.Equal(HttpStatusCode.OK, historial.StatusCode);
        Assert.Equal(HttpStatusCode.OK, consumo.StatusCode);

        await using var scope = factory.Services.CreateAsyncScope();
        var bd = scope.ServiceProvider.GetRequiredService<NutriAppDbContext>();
        Assert.Equal(1, await bd.OperacionesSeguimientoIA.CountAsync());
        var segundo = await bd.Nutricionistas.SingleAsync(n => n.Id != escenario.NutricionistaId);
        var token = await scope.ServiceProvider.GetRequiredService<ITokenService>().GenerarTokenAsync(segundo);
        using var otroProfesional = CrearCliente(factory, token.Token);
        using var independiente = await otroProfesional.PostAsJsonAsync(
            RutaAnalisisSeguimiento(escenario.PacienteAjenoId), new { });
        Assert.Equal(HttpStatusCode.OK, independiente.StatusCode);
        Assert.Equal(2, proveedor.Solicitudes.Count);
    }

    [Theory]
    [MemberData(nameof(NarrativasInvalidas))]
    public async Task AnalisisSeguimientoIA_RechazaNarrativasInvalidasSinDevolverElContenidoBruto(string? narrativa)
    {
        var proveedor = new ProveedorSeguimientoPrueba();
        var reloj = new RelojSeguimientoPrueba();
        await using var factory = FactoryAnalisisSeguimiento(proveedor, reloj, o =>
        {
            o.Consumo.LimiteDiarioNutricionista = 20;
            o.MaxBytesSalida = 1500;
        });
        var escenario = await CrearEscenarioAsync(factory);
        await SembrarAnalisisSeguimientoAsync(factory, escenario.PacienteId);
        using var profesional = CrearCliente(factory, escenario.TokenNutricionista);
        var ruta = RutaAnalisisSeguimiento(escenario.PacienteId);
        proveedor.Responder = (_, _) => Task.FromResult(new ResultadoProveedorIA(EstadoProveedorIA.Exito, narrativa));
        using var respuesta = await profesional.PostAsJsonAsync(ruta, new { });
        Assert.Equal(HttpStatusCode.BadGateway, respuesta.StatusCode);
        Assert.DoesNotContain("TEXTO_CLINICO_PRIVADO", await respuesta.Content.ReadAsStringAsync());
        Assert.Single(proveedor.Solicitudes);
    }

    public static IEnumerable<object?[]> NarrativasInvalidas()
    {
        string?[] invalidas =
        [
            null,
            "{\"resumenGeneral\":",
            "{\"resumenGeneral\":\"Solo el resumen\"}",
            NarrativaPrueba.Replace("\"horasSueno\"", "\"energia\""),
            NarrativaPrueba.Replace("\"horasSueno\"", "\"pasos\""),
            NarrativaPrueba.Insert(1, "\"evolucion\":[],"),
            NarrativaPrueba.Insert(1, "\"pasosInventados\":42,"),
            NarrativaPrueba.Replace("Hay registros", "&lt;b&gt;TEXTO_CLINICO_PRIVADO&lt;/b&gt; Hay registros"),
            NarrativaPrueba.Replace("Hay registros", "\\ud800"),
            NarrativaPrueba.Replace("Hay registros", "Hay 100 mil registros"),
            NarrativaPrueba.Replace("Hay registros", "Hay dos registros"),
            NarrativaPrueba.Replace("Hay registros", new string('x', 501)),
            NarrativaPrueba.Replace("\"aspectosPositivos\": []", "\"aspectosPositivos\": [null,null,null,null,null,null]"),
            NarrativaPrueba + new string(' ', 1500)
        ];

        return invalidas.Select(narrativa => new object?[] { narrativa });
    }

    [Fact]
    public async Task AnalisisSeguimientoIA_AplicaTimeoutYMapeaErroresSinReintentar()
    {
        var proveedor = new ProveedorSeguimientoPrueba();
        var reloj = new RelojSeguimientoPrueba();
        await using var factory = FactoryAnalisisSeguimiento(proveedor, reloj, o => o.TimeoutSegundos = 1);
        var escenario = await CrearEscenarioAsync(factory);
        await SembrarAnalisisSeguimientoAsync(factory, escenario.PacienteId);
        using var profesional = CrearCliente(factory, escenario.TokenNutricionista);
        var ruta = RutaAnalisisSeguimiento(escenario.PacienteId);

        foreach (var (estado, http) in new[]
        {
            (EstadoProveedorIA.LimiteAlcanzado, HttpStatusCode.TooManyRequests),
            (EstadoProveedorIA.ProveedorNoDisponible, HttpStatusCode.ServiceUnavailable),
            (EstadoProveedorIA.RespuestaInvalida, HttpStatusCode.BadGateway)
        })
        {
            proveedor.Responder = (_, _) => Task.FromResult(new ResultadoProveedorIA(estado, "TEXTO_CLINICO_PRIVADO"));
            using var respuesta = await profesional.PostAsJsonAsync(ruta, new { });
            Assert.Equal(http, respuesta.StatusCode);
            Assert.DoesNotContain("TEXTO_CLINICO_PRIVADO", await respuesta.Content.ReadAsStringAsync());
            await CambiarHorasAnalisisAsync(factory, escenario.PacienteId);
        }

        proveedor.Responder = (_, _) => throw new HttpRequestException("TEXTO_CLINICO_PRIVADO");
        using var excepcion = await profesional.PostAsJsonAsync(ruta, new { });
        Assert.Equal(HttpStatusCode.ServiceUnavailable, excepcion.StatusCode);
        Assert.DoesNotContain("TEXTO_CLINICO_PRIVADO", await excepcion.Content.ReadAsStringAsync());
        await CambiarHorasAnalisisAsync(factory, escenario.PacienteId);

        proveedor.Responder = async (_, token) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return new ResultadoProveedorIA(EstadoProveedorIA.Exito, NarrativaPrueba);
        };
        using var timeout = await profesional.PostAsJsonAsync(ruta, new { });
        Assert.Equal(HttpStatusCode.GatewayTimeout, timeout.StatusCode);
        using var inmediato = await profesional.PostAsJsonAsync(ruta, new { });
        Assert.Equal(HttpStatusCode.Conflict, inmediato.StatusCode);
        Assert.Equal("ResultadoIncierto", (await LeerJsonAsync(inmediato)).GetProperty("codigo").GetString());
        using var resumen = await profesional.GetAsync(RutaResumenIntegral(escenario.PacienteId));
        Assert.Equal(HttpStatusCode.OK, resumen.StatusCode);
        Assert.Equal(5, proveedor.Solicitudes.Count);
        await using var scope = factory.Services.CreateAsyncScope();
        var bd = scope.ServiceProvider.GetRequiredService<NutriAppDbContext>();
        Assert.Equal(3, await bd.OperacionesSeguimientoIA.CountAsync(o => o.Estado == EstadoOperacionSeguimientoIA.Incierta));
        Assert.Equal(2, await bd.OperacionesSeguimientoIA.CountAsync(o => o.Estado == EstadoOperacionSeguimientoIA.Fallida));
        Assert.Equal(5, await bd.OperacionesSeguimientoIA.CountAsync(o => o.CuentaParaCuota && o.InformeJson == null));
    }

    [Fact]
    public async Task AnalisisSeguimientoIA_BloqueaDuplicadosSimultaneosYLimitaElConsumoPorNutricionista()
    {
        var proveedor = new ProveedorSeguimientoPrueba();
        var reloj = new RelojSeguimientoPrueba();
        var inicio = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finalizar = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        proveedor.Responder = async (_, token) =>
        {
            inicio.TrySetResult();
            await finalizar.Task.WaitAsync(token);
            return new ResultadoProveedorIA(EstadoProveedorIA.Exito, NarrativaPrueba);
        };
        await using var factory = FactoryAnalisisSeguimiento(proveedor, reloj, o => o.Consumo.LimiteDiarioNutricionista = 1);
        var escenario = await CrearEscenarioAsync(factory);
        await SembrarAnalisisSeguimientoAsync(factory, escenario.PacienteId);
        await SembrarAnalisisSeguimientoAsync(factory, escenario.OtroPacientePropioId);
        using var profesional = CrearCliente(factory, escenario.TokenNutricionista);
        var ruta = RutaAnalisisSeguimiento(escenario.PacienteId);
        var consulta = profesional.PostAsJsonAsync(ruta, new { fecha = "2026-12-14" });
        try
        {
            await inicio.Task.WaitAsync(TimeSpan.FromSeconds(10));
            using var duplicada = await profesional.PostAsJsonAsync(ruta, new { fecha = "2026-12-16" });
            Assert.Equal(HttpStatusCode.Conflict, duplicada.StatusCode);
        }
        finally
        {
            finalizar.TrySetResult();
        }

        using var original = await consulta;
        Assert.Equal(HttpStatusCode.OK, original.StatusCode);
        using var reutilizado = await profesional.PostAsJsonAsync(ruta, new { });
        Assert.Equal(HttpStatusCode.OK, reutilizado.StatusCode);
        Assert.True((await reutilizado.Content.ReadFromJsonAsync<InformeSeguimientoSemanalIADto>())!.Reutilizado);
        using var otroPaciente = await profesional.PostAsJsonAsync(RutaAnalisisSeguimiento(escenario.OtroPacientePropioId), new { });
        Assert.Equal(HttpStatusCode.TooManyRequests, otroPaciente.StatusCode);
        Assert.Single(proveedor.Solicitudes);
    }

    [Fact]
    public async Task AnalisisSeguimientoIA_ValidaElLimiteDeEntradaAntesDeConsumir()
    {
        var proveedor = new ProveedorSeguimientoPrueba();
        await using var factory = FactoryAnalisisSeguimiento(proveedor, new RelojSeguimientoPrueba(), o => o.MaxBytesEntrada = 1024);
        var escenario = await CrearEscenarioAsync(factory);
        await SembrarAnalisisSeguimientoAsync(factory, escenario.PacienteId);
        using var profesional = CrearCliente(factory, escenario.TokenNutricionista);

        using var respuesta = await profesional.PostAsJsonAsync(RutaAnalisisSeguimiento(escenario.PacienteId), new { });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, respuesta.StatusCode);
        Assert.Equal("ContextoDemasiadoGrande", (await LeerJsonAsync(respuesta)).GetProperty("codigo").GetString());
        Assert.Empty(proveedor.Solicitudes);
    }

    [Fact]
    public async Task AnalisisSeguimientoIA_SinClave_NoEnviaSolicitudes()
    {
        var handler = new TransporteGroqSeguimientoPrueba();
        await using var factory = new ApiPruebasFactory
        {
            Reloj = new RelojSeguimientoPrueba(),
            ConfigurarServiciosDePrueba = servicios =>
            {
                servicios.PostConfigure<SeguimientoIAOpciones>(o => o.Habilitada = true);
                servicios.PostConfigure<InteligenciaArtificialOpciones>(o => o.ApiKey = "");
                servicios.AddHttpClient(SeguimientoIAOpciones.Seccion).ConfigurePrimaryHttpMessageHandler(() => handler);
            }
        };
        var escenario = await CrearEscenarioAsync(factory);
        await SembrarAnalisisSeguimientoAsync(factory, escenario.PacienteId);
        using var profesional = CrearCliente(factory, escenario.TokenNutricionista);
        using var respuesta = await profesional.PostAsJsonAsync(RutaAnalisisSeguimiento(escenario.PacienteId), new { });
        Assert.Equal(HttpStatusCode.ServiceUnavailable, respuesta.StatusCode);
        Assert.Equal("ProveedorNoDisponible", (await LeerJsonAsync(respuesta)).GetProperty("codigo").GetString());
        using var resumen = await profesional.GetAsync(RutaResumenIntegral(escenario.PacienteId));
        Assert.Equal(HttpStatusCode.OK, resumen.StatusCode);
        Assert.Empty(handler.Solicitudes);
    }

    [Fact]
    public async Task AnalisisSeguimientoIA_ReutilizaElClienteGroqConModeloPropioYRechazaLaSalidaTruncada()
    {
        var reloj = new RelojSeguimientoPrueba();
        var handler = new TransporteGroqSeguimientoPrueba();
        await using var factory = new ApiPruebasFactory
        {
            Reloj = reloj,
            ConfigurarServiciosDePrueba = servicios =>
            {
                servicios.PostConfigure<InteligenciaArtificialOpciones>(o =>
                {
                    o.Habilitada = false;
                    o.ApiKey = "credencial-simulada";
                });
                servicios.PostConfigure<SeguimientoIAOpciones>(o =>
                {
                    o.Habilitada = true;
                    o.Modelo = "modelo-semanal-simulado";
                    o.MaxTokensSalida = 1500;
                });
                servicios.AddHttpClient(SeguimientoIAOpciones.Seccion).ConfigurePrimaryHttpMessageHandler(() => handler);
            }
        };
        var escenario = await CrearEscenarioAsync(factory);
        await SembrarAnalisisSeguimientoAsync(factory, escenario.PacienteId);
        using var profesional = CrearCliente(factory, escenario.TokenNutricionista);
        var ruta = RutaAnalisisSeguimiento(escenario.PacienteId);

        Assert.Empty(handler.Solicitudes);
        using var valida = await profesional.PostAsJsonAsync(ruta, new { });
        Assert.Equal(HttpStatusCode.OK, valida.StatusCode);
        var payload = Assert.Single(handler.Solicitudes);
        Assert.Equal("modelo-semanal-simulado", payload.GetProperty("model").GetString());
        Assert.Equal(1500, payload.GetProperty("max_completion_tokens").GetInt32());
        Assert.True(payload.GetProperty("response_format").GetProperty("json_schema").GetProperty("strict").GetBoolean());
        Assert.DoesNotContain("TEXTO_CLINICO_PRIVADO", payload.GetRawText());
        Assert.DoesNotContain("credencial-simulada", payload.GetRawText());

        handler.FinishReason = "length";
        await CambiarHorasAnalisisAsync(factory, escenario.PacienteId);
        using var truncada = await profesional.PostAsJsonAsync(ruta, new { });
        Assert.Equal(HttpStatusCode.BadGateway, truncada.StatusCode);
        Assert.Equal(2, handler.Solicitudes.Count);
    }

    private static string RutaAnalisisSeguimiento(int pacienteId) => $"/api/pacientes/{pacienteId}/seguimiento/ia/analizar-semana";

    private static async Task CambiarHorasAnalisisAsync(ApiPruebasFactory factory, int pacienteId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var bd = scope.ServiceProvider.GetRequiredService<NutriAppDbContext>();
        var registro = await bd.RegistrosDiariosPacientes.SingleAsync(r => r.PacienteId == pacienteId);
        registro.HorasSueno = registro.HorasSueno.GetValueOrDefault() + 1m;
        await bd.SaveChangesAsync();
    }

    private static ApiPruebasFactory FactoryAnalisisSeguimiento(ProveedorSeguimientoPrueba proveedor, TimeProvider reloj,
        Action<SeguimientoIAOpciones>? configurar = null, bool habilitar = true) => new()
    {
        Reloj = reloj,
        ConfigurarServiciosDePrueba = servicios =>
        {
            if (habilitar)
            {
                servicios.PostConfigure<InteligenciaArtificialOpciones>(o => o.ApiKey = "credencial-simulada");
                servicios.PostConfigure<SeguimientoIAOpciones>(o =>
                {
                    o.Habilitada = true;
                    o.Modelo = "modelo-simulado";
                    configurar?.Invoke(o);
                });
            }

            servicios.RemoveAllKeyed<IProveedorIA>(SeguimientoIAOpciones.Seccion);
            servicios.AddKeyedSingleton<IProveedorIA>(SeguimientoIAOpciones.Seccion, proveedor);
        }
    };

    private static async Task SembrarAnalisisSeguimientoAsync(ApiPruebasFactory factory, int pacienteId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var bd = scope.ServiceProvider.GetRequiredService<NutriAppDbContext>();
        var fecha = new DateOnly(2026, 12, 16);
        bd.RegistrosDiariosPacientes.Add(new RegistroDiarioPaciente
            { PacienteId = pacienteId, Fecha = fecha, HorasSueno = 0m, ObservacionesBienestar = "TEXTO_CLINICO_PRIVADO" });
        bd.RegistrosPasosPacientes.Add(new RegistroPasosPaciente { PacienteId = pacienteId, Fecha = fecha, Pasos = 0 });
        bd.ConfiguracionesSeguimientoDiarioPacientes.Add(new ConfiguracionSeguimientoDiarioPaciente
            { PacienteId = pacienteId, ObjetivoDiarioPasos = 7500 });
        var dieta = await bd.Dietas.SingleAsync(d => d.PacienteId == pacienteId);
        dieta.Hidratacion = new() { MililitrosDiarios = 2400, Observaciones = "TEXTO_CLINICO_PRIVADO" };
        await bd.SaveChangesAsync();
    }

    private sealed class ProveedorSeguimientoPrueba : IProveedorIA
    {
        public System.Collections.Concurrent.ConcurrentQueue<SolicitudProveedorIA> Solicitudes { get; } = new();

        public EstadoProveedorIA DisponibilidadLocal { get; set; } = EstadoProveedorIA.Exito;

        public Func<SolicitudProveedorIA, CancellationToken, Task<ResultadoProveedorIA>> Responder { get; set; } =
            (_, _) => Task.FromResult(new ResultadoProveedorIA(EstadoProveedorIA.Exito, NarrativaPrueba));

        public Task<ResultadoProveedorIA> GenerarAsync(SolicitudProveedorIA solicitud, CancellationToken cancellationToken)
        {
            Solicitudes.Enqueue(solicitud);
            return Responder(solicitud, cancellationToken);
        }
    }

    private sealed class TransporteGroqSeguimientoPrueba : HttpMessageHandler
    {
        public List<JsonElement> Solicitudes { get; } = [];
        public string FinishReason { get; set; } = "stop";

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("https://api.groq.com/openai/v1/chat/completions", request.RequestUri?.AbsoluteUri);
            Assert.Equal("Bearer", request.Headers.Authorization?.Scheme);
            Assert.Equal("credencial-simulada", request.Headers.Authorization?.Parameter);
            using var payload = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
            Solicitudes.Add(payload.RootElement.Clone());

            var body = JsonSerializer.Serialize(new
            {
                choices = new[] { new { finish_reason = FinishReason, message = new { content = NarrativaPrueba } } }
            });
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }
}
