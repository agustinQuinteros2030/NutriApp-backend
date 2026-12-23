using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NutriApi.DTOs.SeguimientoSemanal;
using NutriApi.Models.dieta;
using NutriApi.Tests.Infraestructura;
using NutriApp.Data;
using NutriApp.Enums;
using NutriApp.Enums.Seguimiento;
using NutriApp.Models.Dietas;
using NutriApp.Models.Seguimiento;

namespace NutriApi.Tests.Integracion.Auth;

public partial class AutorizacionHttpTests
{
    [Fact]
    public async Task ResumenIntegralSemanal_ComparaLosMismosDiasLocalesYCalculaSobreLosDatosDisponibles()
    {
        var reloj = new RelojSeguimientoPrueba();
        reloj.Adelantar(TimeSpan.FromDays(2)); // Sábado UTC, viernes en Buenos Aires.
        await using var factory = new ApiPruebasFactory { Reloj = reloj };
        var escenario = await CrearEscenarioAsync(factory);
        await SembrarResumenIntegralAsync(factory, escenario.PacienteId);
        using var profesional = CrearCliente(factory, escenario.TokenNutricionista);

        using var respuesta = await profesional.GetAsync(RutaResumenIntegral(escenario.PacienteId));
        respuesta.EnsureSuccessStatusCode();
        var resumen = (await respuesta.Content.ReadFromJsonAsync<ResumenSeguimientoSemanalDto>())!;
        Assert.Equal(DiaResumen(18), resumen.FechaLocalConsulta);
        Assert.Equal(new PeriodoResumenSeguimientoDto(DiaResumen(14), DiaResumen(18), DiaResumen(20), 5, true, true), resumen.PeriodoAnalizado);
        Assert.Equal(new PeriodoResumenSeguimientoDto(DiaResumen(7), DiaResumen(11), DiaResumen(13), 5, true, false), resumen.PeriodoComparacion);

        Assert.Equal(2, resumen.Peso.Actual.DiasRegistrados);
        Assert.Equal(80m, resumen.Peso.Actual.PrimerPeso!.PesoKg);
        Assert.Equal(82m, resumen.Peso.Actual.UltimoPeso!.PesoKg);
        Assert.Equal(DiaResumen(18), resumen.Peso.Actual.UltimoPeso.Fecha);
        Assert.Equal("RegistroDiario", resumen.Peso.Actual.UltimoPeso.Origen);
        Assert.Equal("SeguimientoSemanal", resumen.Peso.Anterior.UltimoPeso!.Origen);
        Assert.Equal(81m, resumen.Peso.Actual.PromedioKg);
        Assert.Equal(80m, resumen.Peso.Anterior.PromedioKg);
        Assert.Equal(1m, resumen.Peso.VariacionAbsolutaKg);
        Assert.Equal(1.25m, resumen.Peso.VariacionPorcentual);

        Assert.Equal(new PasosPeriodoSeguimientoDto(8000, 4000m, 2, null, 0, null), resumen.Pasos.Actual with { Cumplimiento = null });
        Assert.Equal(new PasosPeriodoSeguimientoDto(16000, 8000m, 2, null, 0, null), resumen.Pasos.Anterior with { Cumplimiento = null });
        Assert.Equal(5, resumen.Pasos.Actual.Cumplimiento!.DiasSinObjetivoHistoricoConocido);
        Assert.Equal(5, resumen.Pasos.Anterior.Cumplimiento!.DiasSinObjetivoHistoricoConocido);
        Assert.Equal(5000, resumen.Pasos.ObjetivoDiarioConfiguradoActual);
        Assert.Equal(-8000L, resumen.Pasos.VariacionTotalPasos);
        Assert.Equal(-4000m, resumen.Pasos.VariacionPromedioDiario);

        Assert.Equal(new IndicadorBienestarPeriodoDto(4m, 2), resumen.Bienestar.HorasSueno.Actual);
        Assert.Equal(new IndicadorBienestarPeriodoDto(6m, 1), resumen.Bienestar.HorasSueno.Anterior);
        Assert.Equal(-2m, resumen.Bienestar.HorasSueno.VariacionPromedio);
        Assert.Equal(new IndicadorBienestarPeriodoDto(4m, 1), resumen.Bienestar.CalidadSueno.Actual);
        Assert.Equal(new IndicadorBienestarPeriodoDto(4m, 2), resumen.Bienestar.Energia.Actual);
        Assert.Equal(new IndicadorBienestarPeriodoDto(2m, 1), resumen.Bienestar.Estres.Actual);
        Assert.Equal(new IndicadorBienestarPeriodoDto(4m, 1), resumen.Bienestar.RecuperacionFisica.Actual);
        Assert.Equal(new IndicadorBienestarPeriodoDto(null, 0), resumen.Bienestar.RendimientoDeportivo.Actual);
        Assert.Equal(new IndicadorBienestarPeriodoDto(5m, 1), resumen.Bienestar.RendimientoDeportivo.Anterior);
        Assert.Null(resumen.Bienestar.RendimientoDeportivo.VariacionPromedio);
        Assert.Equal(new MedicionAntropometricaSeguimientoDto(DiaResumen(14), 86m, null, null, null),
            Assert.Single(resumen.Antropometria.Actual.Mediciones));
        Assert.Equal(1, resumen.Antropometria.Actual.DiasConCintura);
        Assert.Equal(0, resumen.Antropometria.Actual.DiasConGemelo);
        Assert.Equal(DiaResumen(7), Assert.Single(resumen.Antropometria.Anterior.Mediciones).Fecha);
    }

    [Fact]
    public async Task ResumenIntegralSemanal_SeparaLaPlanificacionDeLoInformadoYOmitirTextoPrivadoEsParteDelContrato()
    {
        var reloj = new RelojSeguimientoPrueba();
        reloj.Adelantar(TimeSpan.FromDays(2));
        await using var factory = new ApiPruebasFactory { Reloj = reloj };
        var escenario = await CrearEscenarioAsync(factory);
        await SembrarResumenIntegralAsync(factory, escenario.PacienteId);
        using var profesional = CrearCliente(factory, escenario.TokenNutricionista);

        using var respuesta = await profesional.GetAsync($"{RutaResumenIntegral(escenario.PacienteId)}?fecha=2026-12-18");
        respuesta.EnsureSuccessStatusCode();
        var json = await respuesta.Content.ReadAsStringAsync();
        Assert.DoesNotContain("TEXTO_PRIVADO", json);
        Assert.DoesNotContain("Paciente principal", json);
        Assert.DoesNotContain("paciente@test.local", json);
        Assert.DoesNotContain("pacienteId", json, StringComparison.OrdinalIgnoreCase);

        var resumen = (await respuesta.Content.ReadFromJsonAsync<ResumenSeguimientoSemanalDto>())!;
        Assert.Equal(new AlimentacionPeriodoSeguimientoDto(2, 1, 50m, new AdherenciaSemanalInformadaDto(DiaResumen(18), 8), null, null),
            resumen.Alimentacion.Actual);
        Assert.Equal(0m, resumen.Alimentacion.Anterior.PorcentajeDiasDeclaradosCumplidos);
        Assert.Equal(new PlanNutricionalActualSeguimientoDto(DiaResumen(17), null, 2, 2200m, 130m, null, null), resumen.Alimentacion.PlanActivoActual);
        Assert.Equal(new ObjetivoHidratacionActualSeguimientoDto(2400, null), resumen.Hidratacion.ObjetivoPlanActivoActual);
        Assert.Equal(new HidratacionSemanalInformadaDto(DiaResumen(18), "LaCumpliCasiSiempre"), resumen.Hidratacion.Actual.CumplimientoSemanalInformado);
        Assert.Equal(new HidratacionSemanalInformadaDto(DiaResumen(11), "LaCumpliParcialmente"), resumen.Hidratacion.Anterior.CumplimientoSemanalInformado);
        Assert.Null(resumen.Hidratacion.Actual.PromedioMililitrosConsumidos);
        Assert.Equal(0, resumen.Hidratacion.Actual.DiasConConsumoMedido);
        Assert.Equal(1, resumen.Suplementacion.ItemsIndicadosPlanActivoActual);
        Assert.Null(resumen.Suplementacion.Actual.TomasRegistradas);
        Assert.Null(resumen.Suplementacion.Anterior.PorcentajeCumplimiento);
        Assert.Equal(new DisponibilidadResumenSeguimientoDto(false, false, false, false), resumen.Disponibilidad);

        var semanaCerrada = (await profesional.GetFromJsonAsync<ResumenSeguimientoSemanalDto>(
            $"{RutaResumenIntegral(escenario.PacienteId)}?fecha=2026-12-08"))!;
        Assert.Equal(new PeriodoResumenSeguimientoDto(DiaResumen(7), DiaResumen(13), DiaResumen(13), 7, false, false),
            semanaCerrada.PeriodoAnalizado);
        Assert.Equal(new DateOnly(2026, 11, 30), semanaCerrada.PeriodoComparacion.Desde);
        Assert.Equal(3, semanaCerrada.Peso.Actual.DiasRegistrados);
        Assert.Equal(5000, semanaCerrada.Pasos.ObjetivoDiarioConfiguradoActual);
        Assert.Null(semanaCerrada.Pasos.Actual.PorcentajeCumplimiento);
        Assert.Equal(DiaResumen(17), semanaCerrada.Alimentacion.PlanActivoActual!.FechaInicio);
    }

    [Fact]
    public async Task ResumenIntegralSemanal_DistinguePlanActivoVacioDeAusenciaDePlan()
    {
        await using var factory = new ApiPruebasFactory { Reloj = new RelojSeguimientoPrueba() };
        var escenario = await CrearEscenarioAsync(factory);
        using var profesional = CrearCliente(factory, escenario.TokenNutricionista);
        var ruta = RutaResumenIntegral(escenario.PacienteId);

        var vacio = (await profesional.GetFromJsonAsync<ResumenSeguimientoSemanalDto>(ruta))!;
        Assert.NotNull(vacio.Alimentacion.PlanActivoActual);
        Assert.Equal(0, vacio.Alimentacion.PlanActivoActual.ComidasPlanificadas);
        Assert.Equal(0, vacio.Suplementacion.ItemsIndicadosPlanActivoActual);

        await using var scope = factory.Services.CreateAsyncScope();
        var bd = scope.ServiceProvider.GetRequiredService<NutriAppDbContext>();
        var dieta = await bd.Dietas.SingleAsync(d => d.Id == escenario.DietaId);
        dieta.Estado = EstadoDieta.Archivada;
        await bd.SaveChangesAsync();

        var sinPlan = (await profesional.GetFromJsonAsync<ResumenSeguimientoSemanalDto>(ruta))!;
        Assert.Null(sinPlan.Alimentacion.PlanActivoActual);
        Assert.Null(sinPlan.Suplementacion.ItemsIndicadosPlanActivoActual);
    }

    [Fact]
    public async Task ResumenIntegralSemanal_DevuelveCoberturaVaciaYDistingueUnRegistroRealDeCeroPasos()
    {
        await using var factory = new ApiPruebasFactory { Reloj = new RelojSeguimientoPrueba() };
        var escenario = await CrearEscenarioAsync(factory);
        using var profesional = CrearCliente(factory, escenario.TokenNutricionista);
        var ruta = RutaResumenIntegral(escenario.OtroPacientePropioId);
        var vacio = (await profesional.GetFromJsonAsync<ResumenSeguimientoSemanalDto>(ruta))!;
        Assert.Equal(new PasosPeriodoSeguimientoDto(null, null, 0, null, 0, null), vacio.Pasos.Actual with { Cumplimiento = null });
        Assert.Null(vacio.Peso.Actual.PromedioKg);
        Assert.Null(vacio.Peso.VariacionPorcentual);
        Assert.Equal(0, vacio.Peso.Actual.DiasRegistrados);
        Assert.Null(vacio.Alimentacion.Actual.PorcentajeDiasDeclaradosCumplidos);
        Assert.Null(vacio.Hidratacion.Actual.CumplimientoSemanalInformado);
        Assert.Equal(new IndicadorBienestarPeriodoDto(null, 0), vacio.Bienestar.HorasSueno.Actual);
        Assert.Empty(vacio.Antropometria.Actual.Mediciones);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var bd = scope.ServiceProvider.GetRequiredService<NutriAppDbContext>();
            bd.RegistrosPasosPacientes.Add(new RegistroPasosPaciente { PacienteId = escenario.OtroPacientePropioId, Fecha = DiaResumen(16), Pasos = 0 });
            await bd.SaveChangesAsync();
        }

        var conCero = (await profesional.GetFromJsonAsync<ResumenSeguimientoSemanalDto>(ruta))!;
        Assert.Equal(new PasosPeriodoSeguimientoDto(0, 0m, 1, null, 0, null), conCero.Pasos.Actual with { Cumplimiento = null });
        Assert.Null(conCero.Pasos.VariacionTotalPasos);
        Assert.Null(conCero.Pasos.VariacionPromedioDiario);
    }

    [Fact]
    public async Task ResumenIntegralSemanal_ExigeNutricionistaPropietarioYFechaValida()
    {
        await using var factory = new ApiPruebasFactory { Reloj = new RelojSeguimientoPrueba() };
        var escenario = await CrearEscenarioAsync(factory);
        using var profesional = CrearCliente(factory, escenario.TokenNutricionista);
        using var paciente = CrearCliente(factory, escenario.TokenPaciente);
        using var anonimo = CrearCliente(factory);
        var ruta = RutaResumenIntegral(escenario.PacienteId);
        using var sinSesion = await anonimo.GetAsync(ruta);
        using var rolIncorrecto = await paciente.GetAsync(ruta);
        using var ajeno = await profesional.GetAsync(RutaResumenIntegral(escenario.PacienteAjenoId));
        Assert.Equal(HttpStatusCode.Unauthorized, sinSesion.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, rolIncorrecto.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, ajeno.StatusCode);

        foreach (var fecha in new[] { "2026-12-17", "0001-01-01", "fecha-invalida" })
        {
            using var respuesta = await profesional.GetAsync($"{ruta}?fecha={fecha}");
            Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
        }
    }

    private static string RutaResumenIntegral(int pacienteId) => $"/api/pacientes/{pacienteId}/seguimiento/resumen-integral-semanal";

    private static DateOnly DiaResumen(int dia) => new(2026, 12, dia);

    private static async Task SembrarResumenIntegralAsync(ApiPruebasFactory factory, int pacienteId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var bd = scope.ServiceProvider.GetRequiredService<NutriAppDbContext>();
        bd.RegistrosDiariosPacientes.AddRange(
            new RegistroDiarioPaciente { PacienteId = pacienteId, Fecha = DiaResumen(7), PesoKg = 79m, CumplioPlan = false,
                HorasSueno = 6m, RendimientoDeportivo = 5, CaderaCm = 91m },
            new RegistroDiarioPaciente { PacienteId = pacienteId, Fecha = DiaResumen(12), PesoKg = 100m, HorasSueno = 24m },
            new RegistroDiarioPaciente { PacienteId = pacienteId, Fecha = DiaResumen(14), PesoKg = 80m, CumplioPlan = true,
                HorasSueno = 0m, Energia = 3, CinturaCm = 86m, ObservacionesBienestar = "TEXTO_PRIVADO" },
            new RegistroDiarioPaciente { PacienteId = pacienteId, Fecha = DiaResumen(15), Observaciones = "TEXTO_PRIVADO" },
            new RegistroDiarioPaciente { PacienteId = pacienteId, Fecha = DiaResumen(17), CumplioPlan = false,
                HorasSueno = 8m, CalidadSueno = 4, Energia = 5, Estres = 2, RecuperacionFisica = 4 },
            new RegistroDiarioPaciente { PacienteId = pacienteId, Fecha = DiaResumen(18), PesoKg = 82m },
            new RegistroDiarioPaciente { PacienteId = pacienteId, Fecha = DiaResumen(19), PesoKg = 101m, HorasSueno = 24m });
        bd.SeguimientosSemanalesPacientes.AddRange(
            new SeguimientoSemanalPaciente
            {
                PacienteId = pacienteId, FechaInicioSemana = DiaResumen(7), FechaFinSemana = DiaResumen(13),
                FechaRespuesta = new DateTime(2026, 12, 12, 1, 0, 0, DateTimeKind.Utc), PesoActual = 81m,
                Adherencia = 6, CumplimientoHidratacion = CumplimientoHidratacionSemanal.LaCumpliParcialmente
            },
            new SeguimientoSemanalPaciente
            {
                PacienteId = pacienteId, FechaInicioSemana = DiaResumen(14), FechaFinSemana = DiaResumen(20),
                FechaRespuesta = new DateTime(2026, 12, 19, 1, 0, 0, DateTimeKind.Utc), PesoActual = 95m,
                Adherencia = 8, CumplimientoHidratacion = CumplimientoHidratacionSemanal.LaCumpliCasiSiempre,
                DetalleDigestiones = "TEXTO_PRIVADO", RevisionNutricionista = "TEXTO_PRIVADO"
            });
        bd.RegistrosPasosPacientes.AddRange(new[] { (7, 6000), (11, 10000), (12, 120000), (14, 0), (18, 8000), (19, 150000) }
            .Select(p => new RegistroPasosPaciente { PacienteId = pacienteId, Fecha = DiaResumen(p.Item1), Pasos = p.Item2 }));
        bd.ConfiguracionesSeguimientoDiarioPacientes.Add(new ConfiguracionSeguimientoDiarioPaciente
            { PacienteId = pacienteId, ObjetivoDiarioPasos = 5000, SeguimientoPasosHabilitado = true });
        var dieta = await bd.Dietas.SingleAsync(d => d.PacienteId == pacienteId && d.Estado == EstadoDieta.Activa);
        dieta.FechaInicio = DiaResumen(17);
        dieta.ObjetivoCalorias = 2200m;
        dieta.ObjetivoProteinas = 130m;
        dieta.Comidas.Add(new Comida { Nombre = "TEXTO_PRIVADO", Tipo = TipoComida.Desayuno });
        dieta.Comidas.Add(new Comida { Nombre = "TEXTO_PRIVADO", Tipo = TipoComida.Cena });
        dieta.Hidratacion = new HidratacionDieta { MililitrosDiarios = 2400, Observaciones = "TEXTO_PRIVADO" };
        dieta.Suplementacion = new SuplementacionDieta { Items = [new ItemSuplementacion { Nombre = "TEXTO_PRIVADO" }] };
        await bd.SaveChangesAsync();
    }
}
