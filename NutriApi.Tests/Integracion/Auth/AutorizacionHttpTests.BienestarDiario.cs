using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NutriApi.DTOs.RegistroDiario;
using NutriApi.Tests.Infraestructura;
using NutriApp.Data;

namespace NutriApi.Tests.Integracion.Auth;

public partial class AutorizacionHttpTests
{
    private const string RutaBienestarPaciente = RutaDiariaPaciente + "/bienestar";

    [Fact]
    public async Task BienestarDiario_CorrigeUnaSolaFilaYConservaElCheckInYElPeso()
    {
        var reloj = new RelojSeguimientoPrueba();
        await using var factory = new ApiPruebasFactory { Reloj = reloj };
        var escenario = await CrearEscenarioAsync(factory);
        using var paciente = CrearCliente(factory, escenario.TokenPaciente);
        const string fecha = "2026-12-16";
        const string rutaDiarios = "/api/paciente/registros-diarios";
        var dia = await GuardarCuerpoSeguimientoAsync<RegistroDiarioPacienteDto>(paciente, rutaDiarios,
            new { fecha, cumplioPlan = true, cinturaCm = 98m, observaciones = "Nota del check-in" });
        await GuardarCuerpoSeguimientoAsync<PesoDiarioDto>(paciente, $"{RutaDiariaPaciente}/peso", new { fecha, pesoKg = 80m });

        var primero = await GuardarCuerpoSeguimientoAsync<BienestarDiarioDto>(
            paciente, $"{RutaBienestarPaciente}?pacienteId={escenario.OtroPacientePropioId}",
            new { fecha, pacienteId = escenario.OtroPacientePropioId, horasSueno = 0, energia = 3, observaciones = "  Nota de bienestar  " });
        Assert.Equal(0m, primero.HorasSueno);
        Assert.Null(primero.RendimientoDeportivo);
        Assert.Equal("Nota de bienestar", primero.Observaciones);

        reloj.Adelantar(TimeSpan.FromMinutes(10));
        var corregido = await GuardarCuerpoSeguimientoAsync<BienestarDiarioDto>(paciente, RutaBienestarPaciente,
            new { fecha, horasSueno = 24m, calidadSueno = 5, rendimientoDeportivo = 1 });
        Assert.Equal(24m, corregido.HorasSueno);
        Assert.Equal(5, corregido.CalidadSueno);
        Assert.Equal(1, corregido.RendimientoDeportivo);
        Assert.Null(corregido.Energia);
        Assert.Null(corregido.Observaciones);

        var diario = await paciente.GetFromJsonAsync<RegistroDiarioPacienteDto>($"{rutaDiarios}/{fecha}");
        Assert.Equal(dia.Id, diario!.Id);
        Assert.Equal(dia.FechaCreacion, diario.FechaCreacion);
        Assert.Equal(reloj.GetUtcNow().UtcDateTime, diario.FechaActualizacion);
        Assert.True(diario.CumplioPlan);
        Assert.Equal(98m, diario.CinturaCm);
        Assert.Equal("Nota del check-in", diario.Observaciones);
        Assert.Equal(80m, diario.PesoKg);

        await GuardarCuerpoSeguimientoAsync<RegistroDiarioPacienteDto>(paciente, rutaDiarios, new { fecha, cumplioPlan = false });
        await GuardarCuerpoSeguimientoAsync<PesoDiarioDto>(paciente, $"{RutaDiariaPaciente}/peso", new { fecha, pesoKg = 81m });
        var historial = await paciente.GetFromJsonAsync<ResumenBienestarDiarioDto>($"{RutaBienestarPaciente}?{RangoSemana}");
        Assert.Equal(corregido, Assert.Single(historial!.Registros));

        await GuardarCuerpoSeguimientoAsync<BienestarDiarioDto>(paciente, RutaBienestarPaciente, new { fecha });
        await GuardarCuerpoSeguimientoAsync<BienestarDiarioDto>(paciente, RutaBienestarPaciente,
            new { fecha = "2026-12-15", observaciones = "  " });
        var vacio = await paciente.GetFromJsonAsync<ResumenBienestarDiarioDto>($"{RutaBienestarPaciente}?{RangoSemana}");
        Assert.Empty(vacio!.Registros);
        Assert.Equal(0, vacio.DiasRegistrados);

        using var scope = factory.Services.CreateScope();
        var bd = scope.ServiceProvider.GetRequiredService<NutriAppDbContext>();
        var fila = Assert.Single(await bd.RegistrosDiariosPacientes.AsNoTracking().ToListAsync());
        Assert.Equal(escenario.PacienteId, fila.PacienteId);
        Assert.Equal(dia.Id, fila.Id);
        Assert.Equal(81m, fila.PesoKg);
        Assert.False(fila.CumplioPlan);
    }

    [Fact]
    public async Task BienestarDiario_ResumeCadaIndicadorConSusPropiosDiasRegistrados()
    {
        await using var factory = new ApiPruebasFactory { Reloj = new RelojSeguimientoPrueba() };
        var escenario = await CrearEscenarioAsync(factory);
        using var paciente = CrearCliente(factory, escenario.TokenPaciente);
        using var profesional = CrearCliente(factory, escenario.TokenNutricionista);
        var rutaProfesional = $"{RutaSeguimientoProfesional(escenario.PacienteId)}/bienestar";

        await GuardarCuerpoSeguimientoAsync<BienestarDiarioDto>(paciente, RutaBienestarPaciente,
            new { fecha = "2026-12-16", horasSueno = 7.5m, energia = 5, estres = 2, recuperacionFisica = 4 });
        await GuardarCuerpoSeguimientoAsync<BienestarDiarioDto>(paciente, RutaBienestarPaciente,
            new { fecha = "2026-12-14", horasSueno = 0, calidadSueno = 2, estres = 5 });
        await GuardarCuerpoSeguimientoAsync<BienestarDiarioDto>(paciente, RutaBienestarPaciente,
            new { fecha = "2026-12-15", observaciones = "Día de descanso" });
        await GuardarCuerpoSeguimientoAsync<RegistroDiarioPacienteDto>(paciente, "/api/paciente/registros-diarios",
            new { fecha = "2026-12-13", observaciones = "Solo check-in" });
        await GuardarCuerpoSeguimientoAsync<BienestarDiarioDto>(paciente, RutaBienestarPaciente,
            new { fecha = "2026-12-12", rendimientoDeportivo = 5 });

        var resumen = await profesional.GetFromJsonAsync<ResumenBienestarDiarioDto>($"{rutaProfesional}?{RangoSemana}");
        Assert.Equal(3, resumen!.DiasRegistrados);
        Assert.Equal(new[] { 14, 15, 16 }, resumen.Registros.Select(r => r.Fecha.Day));
        Assert.Equal(0m, resumen.Registros[0].HorasSueno);
        Assert.Null(resumen.Registros[1].HorasSueno);
        Assert.All(resumen.Registros, r => Assert.Null(r.RendimientoDeportivo));
        Assert.Equal(new PromediosBienestarDiarioDto(3.75m, 2m, 5m, 3.5m, 4m, null), resumen.Promedios);

        var propio = await paciente.GetFromJsonAsync<ResumenBienestarDiarioDto>($"{RutaBienestarPaciente}?{RangoSemana}");
        var semanaLocal = await paciente.GetFromJsonAsync<ResumenBienestarDiarioDto>($"{RutaBienestarPaciente}/resumen-semanal");
        Assert.Equal(resumen.Registros, propio!.Registros);
        Assert.Equal(resumen.Promedios, propio.Promedios);
        Assert.Equal(resumen.Registros, semanaLocal!.Registros);
        Assert.Equal(resumen.Desde, semanaLocal.Desde);
        Assert.Equal(new DateOnly(2026, 12, 20), semanaLocal.Hasta);
        Assert.Equal(resumen.Promedios, semanaLocal.Promedios);

        var anterior = await profesional.GetFromJsonAsync<ResumenBienestarDiarioDto>(
            $"{rutaProfesional}/resumen-semanal?fecha=2026-12-13");
        Assert.Equal(new DateOnly(2026, 12, 7), anterior!.Desde);
        Assert.Equal(new DateOnly(2026, 12, 13), anterior.Hasta);
        Assert.Equal(12, Assert.Single(anterior.Registros).Fecha.Day);
        Assert.Equal(1, anterior.DiasRegistrados);
        Assert.Equal(new PromediosBienestarDiarioDto(null, null, null, null, null, 5m), anterior.Promedios);

        var otroPaciente = await profesional.GetFromJsonAsync<ResumenBienestarDiarioDto>(
            $"{RutaSeguimientoProfesional(escenario.OtroPacientePropioId)}/bienestar?{RangoSemana}");
        Assert.Empty(otroPaciente!.Registros);
        Assert.Equal(0, otroPaciente.DiasRegistrados);
        Assert.Equal(new PromediosBienestarDiarioDto(null, null, null, null, null, null), otroPaciente.Promedios);
    }

    [Fact]
    public async Task BienestarDiario_ValidaFechasRangosEscalasYObservaciones()
    {
        await using var factory = new ApiPruebasFactory { Reloj = new RelojSeguimientoPrueba() };
        var escenario = await CrearEscenarioAsync(factory);
        using var paciente = CrearCliente(factory, escenario.TokenPaciente);
        const string fecha = "2026-12-16";
        object[] invalidos =
        [
            new { energia = 3 },
            new { fecha = "2026-12-17", energia = 3 },
            new { fecha, horasSueno = -0.01m },
            new { fecha, horasSueno = 24.01m },
            new { fecha, calidadSueno = 0 },
            new { fecha, energia = 6 },
            new { fecha, estres = 2.5m },
            new { fecha, recuperacionFisica = 0 },
            new { fecha, rendimientoDeportivo = 6 },
            new { fecha, observaciones = new string('a', 1001) }
        ];
        foreach (var dto in invalidos)
        {
            using var respuesta = await paciente.PutAsJsonAsync(RutaBienestarPaciente, dto);
            Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
        }

        string[] consultasInvalidas =
        [
            "?desde=2026-12-16",
            "?desde=2026-12-16&hasta=2026-12-15",
            "?desde=2026-12-16&hasta=2026-12-17",
            "/resumen-semanal?fecha=2026-12-17"
        ];
        foreach (var consulta in consultasInvalidas)
        {
            using var respuesta = await paciente.GetAsync(RutaBienestarPaciente + consulta);
            Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
        }

        var valido = await GuardarCuerpoSeguimientoAsync<BienestarDiarioDto>(paciente, RutaBienestarPaciente,
            new { fecha, horasSueno = 7.125m, observaciones = new string('a', 1000) });
        Assert.Equal(7.125m, valido.HorasSueno);
        Assert.Equal(1000, valido.Observaciones!.Length);
    }

    [Fact]
    public async Task BienestarDiario_ProtegeRutasPorRolYPropiedad()
    {
        await using var factory = new ApiPruebasFactory { Reloj = new RelojSeguimientoPrueba() };
        var escenario = await CrearEscenarioAsync(factory);
        using var paciente = CrearCliente(factory, escenario.TokenPaciente);
        using var profesional = CrearCliente(factory, escenario.TokenNutricionista);
        using var anonimo = CrearCliente(factory);
        var propia = $"{RutaSeguimientoProfesional(escenario.PacienteId)}/bienestar";
        var ajena = $"{RutaSeguimientoProfesional(escenario.PacienteAjenoId)}/bienestar";

        using var sinSesion = await anonimo.GetAsync($"{RutaBienestarPaciente}/resumen-semanal");
        using var escrituraProfesional = await profesional.PutAsJsonAsync(RutaBienestarPaciente, new { fecha = "2026-12-16" });
        using var accesoPaciente = await paciente.GetAsync($"{propia}?{RangoSemana}");
        using var lecturaAjena = await profesional.GetAsync($"{ajena}?{RangoSemana}");
        using var resumenAjeno = await profesional.GetAsync($"{ajena}/resumen-semanal");

        Assert.Equal(HttpStatusCode.Unauthorized, sinSesion.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, escrituraProfesional.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, accesoPaciente.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, lecturaAjena.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, resumenAjeno.StatusCode);
    }
}
