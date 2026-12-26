using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NutriApi.Services.Competencias;
using NutriApi.Services.SolicitudesCompetencias;
using NutriApi.Tests.Infraestructura;
using NutriApp.Data;
using NutriApp.Enums.Competencias;
using NutriApp.Enums.Notificaciones;
using NutriApp.Models.Competencias;
using NutriApp.Models.Notificaciones;

namespace NutriApi.Tests.Integracion.Auth;

public partial class AutorizacionHttpTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task AvisosCompetencias_CambioYNotificacionSeGuardanJuntos(bool cancelar, bool falla)
    {
        await using var factory = new ApiPruebasFactory();
        var e = await CrearEscenarioAsync(factory);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<NutriAppDbContext>();
        var servicio = scope.ServiceProvider.GetRequiredService<ICompetenciaService>();
        var fecha = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(10));
        var alta = await servicio.CrearAsync(e.NutricionistaId, e.PacienteId,
            new() { Nombre = "Carrera", Disciplina = "Atletismo", FechaInicio = fecha });
        Assert.True(alta.Exitoso, alta.Error);
        var id = alta.Datos!.Id;
        var edicion = await servicio.EditarAsync(e.NutricionistaId, e.PacienteId, id,
            new() { Nombre = "Carrera local", Disciplina = "Atletismo", FechaInicio = fecha });
        Assert.True(edicion.Exitoso, edicion.Error);
        db.SavingChanges += (_, _) =>
        {
            if (falla && db.ChangeTracker.Entries<Notificacion>().Any(n => n.State == EntityState.Added))
                throw new DbUpdateException("Fallo simulado al guardar el aviso");
        };
        async Task Cambiar()
        {
            var resultado = cancelar
                ? await servicio.CancelarAsync(e.NutricionistaId, e.PacienteId, id)
                : await servicio.EditarAsync(e.NutricionistaId, e.PacienteId, id,
                    new() { Nombre = "Carrera local", Disciplina = "Atletismo", FechaInicio = fecha.AddDays(1) });
            Assert.True(resultado.Exitoso, resultado.Error);
        }
        if (falla)
            await Assert.ThrowsAsync<DbUpdateException>(Cambiar);
        else
            await Cambiar();

        Assert.False(db.ChangeTracker.HasChanges());
        var actual = await db.Competencias.AsNoTracking().SingleAsync(c => c.Id == id);
        Assert.Equal(!falla && cancelar ? EstadoCompetencia.Cancelada : EstadoCompetencia.Programada, actual.Estado);
        Assert.Equal(!falla && !cancelar ? fecha.AddDays(1) : fecha, actual.FechaInicio);
        var avisos = await db.Notificaciones.AsNoTracking()
            .Where(n => n.RecursoTipo == "Competencia" && n.RecursoId == id).OrderBy(n => n.Id).ToListAsync();
        Assert.Equal(falla ? 1 : 2, avisos.Count);
        Assert.Equal(TipoNotificacion.CompetenciaProgramada, avisos[0].Tipo);
        if (!falla)
            Assert.Equal(cancelar ? TipoNotificacion.CompetenciaCancelada : TipoNotificacion.CompetenciaReprogramada,
                avisos[1].Tipo);
        Assert.All(avisos, n =>
        {
            Assert.Equal(e.PacienteId, n.UsuarioId);
            Assert.Equal(e.NutricionistaId, n.EmisorNutricionistaId);
        });
    }

    [Fact]
    public async Task AvisosCompetencias_SolicitudNotificaAlProfesionalConIdGenerado()
    {
        await using var factory = new ApiPruebasFactory();
        var e = await CrearEscenarioAsync(factory);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<NutriAppDbContext>();
        var servicio = scope.ServiceProvider.GetRequiredService<ISolicitudCompetenciaService>();
        // InMemory no genera las dos columnas calculadas de PostgreSQL.
        db.SavingChanges += (_, _) =>
        {
            foreach (var fila in db.ChangeTracker.Entries<SolicitudCompetencia>().Where(s => s.State == EntityState.Added))
            {
                fila.Property("NombreNormalizado").CurrentValue = fila.Entity.Nombre.Trim().ToLowerInvariant();
                fila.Property("DisciplinaNormalizada").CurrentValue = fila.Entity.Disciplina.Trim().ToLowerInvariant();
            }
        };
        var solicitud = await servicio.CrearAsync(e.PacienteId,
            new() { Nombre = "Carrera", Disciplina = "Atletismo", FechaInicio = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(10)) });
        Assert.True(solicitud.Exitoso, solicitud.Error);
        var aviso = await db.Notificaciones.SingleAsync(n => n.RecursoTipo == "SolicitudCompetencia"
            && n.RecursoId == solicitud.Datos!.Id);
        Assert.Equal(e.NutricionistaId, aviso.UsuarioId);
        Assert.Equal(TipoNotificacion.SolicitudCompetenciaRecibida, aviso.Tipo);
    }
}
