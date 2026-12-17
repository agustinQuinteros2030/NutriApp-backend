using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NutriApi.Configuracion;
using NutriApi.DTOs.SeguimientoSemanal;
using NutriApi.Services.Auth;
using NutriApi.Services.InteligenciaArtificial;
using NutriApp.Data;
using NutriApp.Models.InteligenciaArtificial;

namespace NutriApi.Tests.Integracion.Auth;

public partial class AutorizacionHttpTests
{
    private const string RutaConsumoSeguimientoIA = "/api/seguimiento/ia/consumo";

    [Fact]
    public async Task HistorialSeguimientoIA_PaginaFiltraYRecuperaVersionesConGeneracionDeshabilitada()
    {
        var proveedor = new ProveedorSeguimientoPrueba();
        var reloj = new RelojSeguimientoPrueba();
        await using var factory = FactoryAnalisisSeguimiento(proveedor, reloj);
        var escenario = await CrearEscenarioAsync(factory);
        await SembrarAnalisisSeguimientoAsync(factory, escenario.PacienteId);
        using var profesional = CrearCliente(factory, escenario.TokenNutricionista);
        var analisis = RutaAnalisisSeguimiento(escenario.PacienteId);
        var historial = RutaHistorialSeguimientoIA(escenario.PacienteId);

        using var primero = await profesional.PostAsJsonAsync(analisis, new { });
        primero.EnsureSuccessStatusCode();
        var original = (await primero.Content.ReadFromJsonAsync<InformeSeguimientoSemanalIADto>())!;

        reloj.Adelantar(TimeSpan.FromHours(2)); // Cambia el día de Buenos Aires, pero el día UTC sigue siendo el mismo.
        using var segundo = await profesional.PostAsJsonAsync(analisis, new { });
        segundo.EnsureSuccessStatusCode();
        var nuevo = (await segundo.Content.ReadFromJsonAsync<InformeSeguimientoSemanalIADto>())!;
        Assert.Equal(original.PeriodoAnalizado.Desde, nuevo.PeriodoAnalizado.Desde);
        Assert.Equal(2, nuevo.VersionSemana);
        Assert.NotEqual(original.HuellaContexto, nuevo.HuellaContexto);

        factory.Services.GetRequiredService<IOptions<SeguimientoIAOpciones>>().Value.Habilitada = false;
        using var pagina = await profesional.GetAsync($"{historial}?pagina=1&tamanoPagina=1");
        pagina.EnsureSuccessStatusCode();
        var paginado = (await pagina.Content.ReadFromJsonAsync<HistorialSeguimientoIADto>())!;
        Assert.Equal(2, paginado.Total);
        Assert.Equal(nuevo.InformeId, Assert.Single(paginado.Informes).InformeId);
        Assert.DoesNotContain("resumenGeneral", await pagina.Content.ReadAsStringAsync());
        Assert.DoesNotContain("indicadores", await pagina.Content.ReadAsStringAsync());

        var segundaPagina = await profesional.GetFromJsonAsync<HistorialSeguimientoIADto>($"{historial}?pagina=2&tamanoPagina=1");
        Assert.Equal(original.InformeId, Assert.Single(segundaPagina!.Informes).InformeId);
        var filtrados = await profesional.GetFromJsonAsync<HistorialSeguimientoIADto>($"{historial}?desde=2026-12-16&hasta=2026-12-16");
        Assert.Equal(1, filtrados!.Total);
        Assert.Equal(original.InformeId, Assert.Single(filtrados.Informes).InformeId);
        using var rangoInverso = await profesional.GetAsync($"{historial}?desde=2026-12-17&hasta=2026-12-16");
        using var paginaInvalida = await profesional.GetAsync($"{historial}?tamanoPagina=101");
        Assert.Equal(HttpStatusCode.BadRequest, rangoInverso.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, paginaInvalida.StatusCode);

        var detalle = await profesional.GetFromJsonAsync<InformeSeguimientoSemanalIADto>($"{historial}/{original.InformeId}");
        Assert.Equal(original.FechaGeneracion, detalle!.FechaGeneracion);
        Assert.Equal(original.ResumenGeneral, detalle.ResumenGeneral);
        Assert.Equal(original.HuellaContexto, detalle.HuellaContexto);

        using var cache = await profesional.PostAsJsonAsync(analisis, new { });
        cache.EnsureSuccessStatusCode();
        var reutilizado = (await cache.Content.ReadFromJsonAsync<InformeSeguimientoSemanalIADto>())!;
        Assert.True(reutilizado.Reutilizado);
        Assert.Equal(nuevo.InformeId, reutilizado.InformeId);

        await CambiarHorasAnalisisAsync(factory, escenario.PacienteId);
        using var sinCache = await profesional.PostAsJsonAsync(analisis, new { });
        Assert.Equal(HttpStatusCode.ServiceUnavailable, sinCache.StatusCode);
        var consumo = await profesional.GetFromJsonAsync<ConsumoSeguimientoIADto>(RutaConsumoSeguimientoIA);
        Assert.False(consumo!.GeneracionHabilitada);
        Assert.Equal(2, consumo.Diario.Consumido);
        Assert.Equal(2, proveedor.Solicitudes.Count);
    }

    [Fact]
    public async Task HistorialSeguimientoIA_RestringeInformesYConsumoAlNutricionistaAutorizado()
    {
        var proveedor = new ProveedorSeguimientoPrueba();
        await using var factory = FactoryAnalisisSeguimiento(proveedor, new RelojSeguimientoPrueba());
        var escenario = await CrearEscenarioAsync(factory);
        await SembrarAnalisisSeguimientoAsync(factory, escenario.PacienteId);
        using var profesional = CrearCliente(factory, escenario.TokenNutricionista);
        using var paciente = CrearCliente(factory, escenario.TokenPaciente);
        using var anonimo = CrearCliente(factory);

        using var creado = await profesional.PostAsJsonAsync(RutaAnalisisSeguimiento(escenario.PacienteId), new { });
        creado.EnsureSuccessStatusCode();
        var informe = (await creado.Content.ReadFromJsonAsync<InformeSeguimientoSemanalIADto>())!;
        var ruta = RutaHistorialSeguimientoIA(escenario.PacienteId);

        string tokenAjeno;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var bd = scope.ServiceProvider.GetRequiredService<NutriAppDbContext>();
            var ajeno = await bd.Pacientes.AsNoTracking().SingleAsync(p => p.Id == escenario.PacienteAjenoId);
            var nutricionista = await bd.Nutricionistas.SingleAsync(n => n.Id == ajeno.NutricionistaId);
            tokenAjeno = (await scope.ServiceProvider.GetRequiredService<ITokenService>().GenerarTokenAsync(nutricionista)).Token;
        }

        using var otroProfesional = CrearCliente(factory, tokenAjeno);
        using var listaAjena = await otroProfesional.GetAsync(ruta);
        using var informeAjeno = await otroProfesional.GetAsync($"{ruta}/{informe.InformeId}");
        using var rutaCruzada = await profesional.GetAsync($"{RutaHistorialSeguimientoIA(escenario.OtroPacientePropioId)}/{informe.InformeId}");
        using var lecturaPaciente = await paciente.GetAsync($"{ruta}/{informe.InformeId}");
        using var consumoPaciente = await paciente.GetAsync(RutaConsumoSeguimientoIA);
        using var consumoAnonimo = await anonimo.GetAsync(RutaConsumoSeguimientoIA);
        Assert.Equal(HttpStatusCode.NotFound, listaAjena.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, informeAjeno.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, rutaCruzada.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, lecturaPaciente.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, consumoPaciente.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, consumoAnonimo.StatusCode);

        var consumoAjeno = await otroProfesional.GetFromJsonAsync<ConsumoSeguimientoIADto>(
            $"{RutaConsumoSeguimientoIA}?nutricionistaId={escenario.NutricionistaId}");
        Assert.Equal(0, consumoAjeno!.Diario.Consumido);
        Assert.Equal(0, consumoAjeno.Mensual.Consumido);
        Assert.Single(proveedor.Solicitudes);
    }

    [Fact]
    public async Task HistorialSeguimientoIA_ConservaCuotasSeparadasYRenuevaLasVentanasUtc()
    {
        var proveedor = new ProveedorSeguimientoPrueba();
        var reloj = new RelojSeguimientoPrueba();
        await using var factory = FactoryAnalisisSeguimiento(proveedor, reloj, o =>
        {
            o.Consumo.LimiteDiarioNutricionista = 1;
            o.Consumo.LimiteMensualNutricionista = 2;
        });
        var escenario = await CrearEscenarioAsync(factory);
        await SembrarAnalisisSeguimientoAsync(factory, escenario.PacienteId);
        using var profesional = CrearCliente(factory, escenario.TokenNutricionista);
        var ruta = RutaAnalisisSeguimiento(escenario.PacienteId);
        var fecha = new { fecha = "2026-12-16" };

        using var inicial = await profesional.PostAsJsonAsync(ruta, fecha);
        inicial.EnsureSuccessStatusCode();
        await CambiarHorasAnalisisAsync(factory, escenario.PacienteId);
        using var cuotaDiaria = await profesional.PostAsJsonAsync(ruta, fecha);
        Assert.Equal(HttpStatusCode.TooManyRequests, cuotaDiaria.StatusCode);
        var diario = await profesional.GetFromJsonAsync<ConsumoSeguimientoIADto>(RutaConsumoSeguimientoIA);
        Assert.False(diario!.DisponiblePorCuota);
        Assert.Equal(new VentanaConsumoSeguimientoIADto(1, 1, 0, new DateTime(2026, 12, 18, 0, 0, 0, DateTimeKind.Utc)), diario.Diario);

        reloj.Adelantar(TimeSpan.FromDays(1));
        using var siguiente = await profesional.PostAsJsonAsync(ruta, fecha);
        siguiente.EnsureSuccessStatusCode();
        reloj.Adelantar(TimeSpan.FromDays(1));
        await CambiarHorasAnalisisAsync(factory, escenario.PacienteId);
        using var cuotaMensual = await profesional.PostAsJsonAsync(ruta, fecha);
        Assert.Equal(HttpStatusCode.TooManyRequests, cuotaMensual.StatusCode);
        var mensual = await profesional.GetFromJsonAsync<ConsumoSeguimientoIADto>(RutaConsumoSeguimientoIA);
        Assert.False(mensual!.DisponiblePorCuota);
        Assert.Equal(0, mensual.Diario.Consumido);
        Assert.Equal(new VentanaConsumoSeguimientoIADto(2, 2, 0, new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc)), mensual.Mensual);

        reloj.Adelantar(TimeSpan.FromDays(13));
        using var nuevoMes = await profesional.PostAsJsonAsync(ruta, fecha);
        nuevoMes.EnsureSuccessStatusCode();
        var renovado = await profesional.GetFromJsonAsync<ConsumoSeguimientoIADto>(RutaConsumoSeguimientoIA);
        Assert.Equal(1, renovado!.Mensual.Consumido);
        Assert.Equal(3, proveedor.Solicitudes.Count);
    }

    [Fact]
    public async Task HistorialSeguimientoIA_ConservaLaReservaVencidaYEvitaReenviarUnResultadoDesconocido()
    {
        var proveedor = new ProveedorSeguimientoPrueba();
        var reloj = new RelojSeguimientoPrueba();
        await using var factory = FactoryAnalisisSeguimiento(proveedor, reloj);
        var escenario = await CrearEscenarioAsync(factory);
        await SembrarAnalisisSeguimientoAsync(factory, escenario.PacienteId);
        using var profesional = CrearCliente(factory, escenario.TokenNutricionista);
        var ruta = RutaAnalisisSeguimiento(escenario.PacienteId);

        using var inicial = await profesional.PostAsJsonAsync(ruta, new { });
        inicial.EnsureSuccessStatusCode();
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var bd = scope.ServiceProvider.GetRequiredService<NutriAppDbContext>();
            var fila = await bd.OperacionesSeguimientoIA.SingleAsync();
            fila.Estado = EstadoOperacionSeguimientoIA.Pendiente;
            fila.FechaFinalizacionUtc = null;
            fila.VersionSemana = null;
            fila.InformeJson = null;
            await bd.SaveChangesAsync();
        }

        reloj.Adelantar(TimeSpan.FromMinutes(4));
        for (var consulta = 0; consulta < 2; consulta++)
        {
            using var repetido = await profesional.PostAsJsonAsync(ruta, new { });
            Assert.Equal(HttpStatusCode.Conflict, repetido.StatusCode);
            Assert.Equal("ResultadoIncierto", (await LeerJsonAsync(repetido)).GetProperty("codigo").GetString());
        }

        await using var comprobacion = factory.Services.CreateAsyncScope();
        var context = comprobacion.ServiceProvider.GetRequiredService<NutriAppDbContext>();
        var pendiente = await context.OperacionesSeguimientoIA.SingleAsync();
        Assert.Equal(EstadoOperacionSeguimientoIA.Incierta, pendiente.Estado);
        Assert.True(pendiente.CuentaParaCuota);
        Assert.Single(proveedor.Solicitudes);
    }

    [Fact]
    public async Task HistorialSeguimientoIA_UnRechazoLocalConfirmadoNoConsumeCuotaNiBloqueaLaHuella()
    {
        var proveedor = new ProveedorSeguimientoPrueba
        {
            DisponibilidadLocal = EstadoProveedorIA.ProveedorNoDisponible,
            Responder = (_, _) => Task.FromResult(new ResultadoProveedorIA(EstadoProveedorIA.ProveedorNoDisponible) { SolicitudEnviada = false })
        };
        await using var factory = FactoryAnalisisSeguimiento(proveedor, new RelojSeguimientoPrueba(), o => o.Consumo.LimiteDiarioNutricionista = 1);
        var escenario = await CrearEscenarioAsync(factory);
        await SembrarAnalisisSeguimientoAsync(factory, escenario.PacienteId);
        using var profesional = CrearCliente(factory, escenario.TokenNutricionista);
        var ruta = RutaAnalisisSeguimiento(escenario.PacienteId);

        using var noConfigurado = await profesional.PostAsJsonAsync(ruta, new { });
        Assert.Equal(HttpStatusCode.ServiceUnavailable, noConfigurado.StatusCode);
        Assert.Empty(proveedor.Solicitudes);
        proveedor.DisponibilidadLocal = EstadoProveedorIA.Exito;

        using var noEnviada = await profesional.PostAsJsonAsync(ruta, new { });
        Assert.Equal(HttpStatusCode.ServiceUnavailable, noEnviada.StatusCode);
        var consumo = await profesional.GetFromJsonAsync<ConsumoSeguimientoIADto>(RutaConsumoSeguimientoIA);
        Assert.Equal(0, consumo!.Diario.Consumido);

        proveedor.Responder = (_, _) => Task.FromResult(new ResultadoProveedorIA(EstadoProveedorIA.Exito, NarrativaPrueba));
        using var nuevo = await profesional.PostAsJsonAsync(ruta, new { });
        nuevo.EnsureSuccessStatusCode();
        await using var scope = factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<NutriAppDbContext>();
        Assert.Equal(2, await context.OperacionesSeguimientoIA.CountAsync());
        Assert.Equal(1, await context.OperacionesSeguimientoIA.CountAsync(o => o.CuentaParaCuota));
    }

    private static string RutaHistorialSeguimientoIA(int pacienteId) => $"/api/pacientes/{pacienteId}/seguimiento/ia/informes";
}
