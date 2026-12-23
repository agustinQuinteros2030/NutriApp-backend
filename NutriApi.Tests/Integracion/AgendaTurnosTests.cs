using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NutriApi.Services.Notificaciones;
using NutriApi.Services.Turnos;
using NutriApi.Tests.Infraestructura;
using NutriApp.Data;
using NutriApp.Models.Usuarios;

namespace NutriApi.Tests.Integracion;

public class AgendaTurnosTests
{
    private static readonly DateTime Fecha = new(2030, 1, 1, 12, 0, 0, DateTimeKind.Utc);

    private static TurnoService Servicio(NutriAppDbContext db) =>
        new(db, new NotificacionService(db), NullLogger<TurnoService>.Instance);

    [Fact]
    public void NpgsqlIncluyeLaColisionEnAmbasConsultas()
    {
        using var db = new NutriAppDbContext(new DbContextOptionsBuilder<NutriAppDbContext>()
            .UseNpgsql("Host=localhost;Database=prueba").Options);
        var servicio = Servicio(db);
        var alta = servicio.ConsultarAlta(1, 2, Fecha).ToQueryString();
        var edicion = servicio.ConsultarEdicion(1, 2, 3, Fecha).ToQueryString();
        Assert.Contains("EXISTS", alta);
        Assert.Contains("EXISTS", edicion);
        Assert.Contains("xmin", edicion);
        Assert.DoesNotContain("PasswordHash", alta + edicion);
    }

    [Theory]
    [InlineData(1, EstadoTurno.Programado, true)]
    [InlineData(1, EstadoTurno.Cancelado, false)]
    [InlineData(1, EstadoTurno.Realizado, false)]
    [InlineData(2, EstadoTurno.Programado, false)]
    public async Task DisponibilidadRespetaAgendaEstadoYTurnoActual(
        int otroProfesional, EstadoTurno estado, bool ocupado
    )
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();
        await using var db = bd.CrearContexto();
        db.Pacientes.AddRange(
            new Paciente { Id = 3, NutricionistaId = 1, Activo = true },
            new Paciente { Id = 4, NutricionistaId = otroProfesional });
        db.Turnos.AddRange(
            new Turno { Id = 5, PacienteId = 3, FechaHora = Fecha, Estado = EstadoTurno.Programado },
            new Turno { Id = 6, PacienteId = 4, FechaHora = Fecha.AddHours(1), Estado = estado });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var servicio = Servicio(db);
        var destino = Fecha.AddHours(1);
        Assert.Null(await servicio.ConsultarAlta(2, 3, Fecha).SingleOrDefaultAsync());
        Assert.Null(await servicio.ConsultarEdicion(2, 3, 5, Fecha).SingleOrDefaultAsync());
        Assert.True((await servicio.ConsultarAlta(1, 3, Fecha).SingleAsync()).HorarioOcupado);
        Assert.Equal(ocupado, (await servicio.ConsultarAlta(1, 3, destino).SingleAsync()).HorarioOcupado);
        Assert.False((await servicio.ConsultarEdicion(1, 3, 5, Fecha).SingleAsync()).HorarioOcupado);
        var edicion = await servicio.ConsultarEdicion(1, 3, 5, destino).SingleAsync();
        Assert.Equal(ocupado, edicion.HorarioOcupado);
        Assert.Same(edicion.Turno, Assert.Single(db.ChangeTracker.Entries()).Entity);
    }
}
