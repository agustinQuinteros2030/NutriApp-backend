using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NutriApi.Configuracion;
using NutriApi.DTOs.SeguimientoSemanal;
using NutriApi.Services.InteligenciaArtificial;
using NutriApi.Services.SeguimientoIA;
using NutriApi.Services.SeguimientoSemanal;
using NutriApp.Data;

namespace NutriApi.Tests.Integracion.Auth;

public partial class AutorizacionHttpTests
{
    [Fact]
    public async Task OptimizacionSeguimientoIA_ConservaHuellaDelResumenCompletoSinCargarPlanActual()
    {
        var proveedor = new ProveedorSeguimientoPrueba();
        await using var factory = FactoryAnalisisSeguimiento(proveedor, new RelojSeguimientoPrueba());
        var e = await CrearEscenarioAsync(factory);
        await SembrarAnalisisSeguimientoAsync(factory, e.PacienteId);
        using var cliente = CrearCliente(factory, e.TokenNutricionista);
        var ruta = RutaAnalisisSeguimiento(e.PacienteId);

        await using var scope = factory.Services.CreateAsyncScope();
        var servicios = scope.ServiceProvider;
        var lector = servicios.GetRequiredService<IResumenSeguimientoSemanalService>();
        var completo = (await lector.ObtenerAsync(e.NutricionistaId, e.PacienteId, null, default)).Datos!;
        var reducido = (await lector.ObtenerParaAnalisisAsync(e.NutricionistaId, e.PacienteId, null, default)).Datos!;
        Assert.Equal(7500, completo.Pasos.ObjetivoDiarioConfiguradoActual);
        Assert.NotNull(completo.Alimentacion.PlanActivoActual);
        Assert.NotNull(completo.Hidratacion.ObjetivoPlanActivoActual);
        Assert.Null(reducido.Pasos.ObjetivoDiarioConfiguradoActual);
        Assert.Null(reducido.Alimentacion.PlanActivoActual);
        Assert.Null(reducido.Hidratacion.ObjetivoPlanActivoActual);
        Assert.Empty(proveedor.Solicitudes);

        using var primera = await cliente.PostAsJsonAsync(ruta, new { });
        primera.EnsureSuccessStatusCode();
        var informe = (await primera.Content.ReadFromJsonAsync<InformeSeguimientoSemanalIADto>())!;
        var solicitud = Assert.Single(proveedor.Solicitudes);
        var opciones = servicios.GetRequiredService<IOptions<SeguimientoIAOpciones>>().Value;
        var huellaAnterior = HuellaConfirmacionIA.CalcularHash(new
        {
            VersionPrompt = "seguimiento-semanal-v1",
            completo.PeriodoAnalizado,
            completo.PeriodoComparacion,
            Contexto = ConstructorContextoSeguimientoIA.Crear(completo),
            solicitud.Instrucciones,
            solicitud.EsquemaJson,
            Proveedor = "Groq",
            opciones.Modelo,
            opciones.MaxTokensSalida
        });
        Assert.Equal(huellaAnterior, informe.HuellaContexto);

        var db = servicios.GetRequiredService<NutriAppDbContext>();
        (await db.ConfiguracionesSeguimientoDiarioPacientes.SingleAsync()).ObjetivoDiarioPasos = 9000;
        (await db.Dietas.SingleAsync(d => d.Id == e.DietaId)).ObjetivoCalorias = 2100;
        await db.SaveChangesAsync();
        proveedor.DisponibilidadLocal = EstadoProveedorIA.ProveedorNoDisponible;
        using var repetida = await cliente.PostAsJsonAsync(ruta, new { });
        repetida.EnsureSuccessStatusCode();
        var reutilizado = (await repetida.Content.ReadFromJsonAsync<InformeSeguimientoSemanalIADto>())!;
        Assert.True(reutilizado.Reutilizado);
        Assert.Equal(informe.InformeId, reutilizado.InformeId);

        await CambiarHorasAnalisisAsync(factory, e.PacienteId);
        using var cambio = await cliente.PostAsJsonAsync(ruta, new { });
        Assert.Equal(HttpStatusCode.ServiceUnavailable, cambio.StatusCode);
        Assert.Single(proveedor.Solicitudes);
        Assert.Equal(1, await db.OperacionesSeguimientoIA.CountAsync());
    }
}
