using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NutriApi.Services.Dietas;
using NutriApi.Tests.Infraestructura;
using NutriApp.Data;
using NutriApp.Enums;
using NutriApp.Enums.Notificaciones;

namespace NutriApi.Tests.Integracion.Auth;

public partial class AutorizacionHttpTests
{
    [Fact]
    public async Task ProgramacionInvalida_PacienteInactivoConservaProgramacionHastaReactivarse()
    {
        await using var factory = new ApiPruebasFactory();
        var e = await CrearEscenarioAsync(factory);
        var (alimento, otro) = await CrearCatalogoEditorAsync(factory, e.NutricionistaId);
        using var cliente = CrearCliente(factory, e.TokenNutricionista);
        var plan = await CrearDietaParaParidadAsync(cliente, e.PacienteId, SolicitudEditor(alimento, otro));
        using var alcance = factory.Services.CreateScope();
        var db = alcance.ServiceProvider.GetRequiredService<NutriAppDbContext>();
        var servicio = alcance.ServiceProvider.GetRequiredService<IDietaService>();
        var fecha = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-1));
        var paciente = await db.Pacientes.SingleAsync(p => p.Id == e.PacienteId);
        paciente.Activo = false;
        (await db.Dietas.SingleAsync(d => d.Id == plan.Dieta.Id)).FechaActivacionProgramada = fecha;
        await db.SaveChangesAsync();

        Assert.Equal(0, await servicio.ProcesarActivacionesProgramadasAsync());
        var pendiente = await db.Dietas.AsNoTracking().SingleAsync(d => d.Id == plan.Dieta.Id);
        Assert.Equal(EstadoDieta.Borrador, pendiente.Estado);
        Assert.Equal(fecha, pendiente.FechaActivacionProgramada);
        Assert.True(await db.Dietas.AnyAsync(d => d.Id == e.DietaId && d.Estado == EstadoDieta.Activa));
        Assert.False(await db.Notificaciones.AnyAsync(n => n.Tipo == TipoNotificacion.ActivacionDietaCancelada));

        (await db.Pacientes.SingleAsync(p => p.Id == e.PacienteId)).Activo = true;
        await db.SaveChangesAsync();
        Assert.Equal(1, await servicio.ProcesarActivacionesProgramadasAsync());
        Assert.Equal(0, await servicio.ProcesarActivacionesProgramadasAsync());
        var activa = await db.Dietas.AsNoTracking().SingleAsync(d => d.Id == plan.Dieta.Id);
        Assert.Equal(EstadoDieta.Activa, activa.Estado);
        Assert.Null(activa.FechaActivacionProgramada);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ProgramacionInvalida_LiberaAlVencerOAlProgramarOtroPlan(bool vencida)
    {
        await using var factory = new ApiPruebasFactory();
        var e = await CrearEscenarioAsync(factory);
        var (a, b) = await CrearCatalogoEditorAsync(factory, e.NutricionistaId);
        using var cliente = CrearCliente(factory, e.TokenNutricionista);
        var plan = await CrearDietaParaParidadAsync(cliente, e.PacienteId, SolicitudEditor(a, b));
        var otro = await CrearDietaParaParidadAsync(cliente, e.PacienteId, SolicitudEditor(a, b));
        var ruta = $"/api/pacientes/{e.PacienteId}/dietas";
        var fecha = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(4));
        Task<HttpResponseMessage> Programar(int id) =>
            cliente.PutAsJsonAsync($"{ruta}/{id}/programar-activacion", new { fechaActivacion = fecha });
        using var alta = await Programar(plan.Dieta.Id);
        alta.EnsureSuccessStatusCode();
        using var conflicto = await Programar(otro.Dieta.Id);
        Assert.Equal(HttpStatusCode.BadRequest, conflicto.StatusCode);

        using var alcance = factory.Services.CreateScope();
        var db = alcance.ServiceProvider.GetRequiredService<NutriAppDbContext>();
        var servicio = alcance.ServiceProvider.GetRequiredService<IDietaService>();
        using var baja = await cliente.DeleteAsync($"{ruta}/{plan.Dieta.Id}/comidas/{plan.Comidas[0].Id}");
        baja.EnsureSuccessStatusCode();
        Assert.Equal(0, await servicio.ProcesarActivacionesProgramadasAsync());
        var borrador = await db.Dietas.SingleAsync(d => d.Id == plan.Dieta.Id);
        Assert.Equal(fecha, borrador.FechaActivacionProgramada);
        var avisos = db.Notificaciones.AsNoTracking().Where(n => n.Tipo == TipoNotificacion.ActivacionDietaCancelada);
        Assert.Empty(await avisos.ToListAsync());
        if (vencida)
        {
            borrador.FechaActivacionProgramada = fecha.AddDays(-6);
            await db.SaveChangesAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                servicio.ProcesarActivacionesProgramadasAsync(new CancellationToken(true)));
            Assert.Equal(fecha.AddDays(-6), (await db.Dietas.AsNoTracking().SingleAsync(d => d.Id == plan.Dieta.Id)).FechaActivacionProgramada);
            Assert.Equal(0, await servicio.ProcesarActivacionesProgramadasAsync());
            Assert.Single(await avisos.ToListAsync());
        }
        using var reemplazo = await Programar(otro.Dieta.Id);
        reemplazo.EnsureSuccessStatusCode();
        Assert.Equal(0, await servicio.ProcesarActivacionesProgramadasAsync());
        var aviso = Assert.Single(await avisos.ToListAsync());
        Assert.Equal(e.NutricionistaId, aviso.UsuarioId);
        Assert.Equal(e.PacienteId, aviso.RecursoId);
        var dietas = await db.Dietas.AsNoTracking().Where(d => d.PacienteId == e.PacienteId).ToDictionaryAsync(d => d.Id);
        Assert.Null(dietas[plan.Dieta.Id].FechaActivacionProgramada);
        Assert.Equal(EstadoDieta.Borrador, dietas[plan.Dieta.Id].Estado);
        Assert.Equal(EstadoDieta.Activa, dietas[e.DietaId].Estado);
        Assert.Equal(fecha, dietas[otro.Dieta.Id].FechaActivacionProgramada);
    }
}
