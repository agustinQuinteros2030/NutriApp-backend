using Microsoft.EntityFrameworkCore;
using NutriApi.Services.InteligenciaArtificial;
using NutriApi.Tests.Infraestructura;
using NutriApp.Data;
using NutriApp.Models.InteligenciaArtificial;
using NutriApp.Models.Usuarios;
using Xunit;

namespace NutriApi.Tests.Integracion.InteligenciaArtificial;

public class ConsultasReservaIATests
{
    private static readonly DateTime Mes = new(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Dia = Mes.AddDays(15);

    [Fact]
    public void NpgsqlTraduceLosCuatroContadoresYLaPertenencia()
    {
        var opciones = new DbContextOptionsBuilder<NutriAppDbContext>()
            .UseNpgsql("Host=localhost;Database=prueba")
            .Options;
        using var db = new NutriAppDbContext(opciones);
        var consumo = ControlConsumoIAService.ConsultarConsumo(db, 1, Dia, Mes).ToQueryString();
        Assert.Equal(4, consumo.Split("count(*)").Length - 1);
        Assert.Equal(3, consumo.Split("FILTER (WHERE").Length - 1);
        Assert.Contains("GROUP BY", consumo);
        var autorizacion = ControlConsumoIAService.ConsultarPacienteAutorizado(db, 1, 2).ToQueryString();
        Assert.Contains("INNER JOIN", autorizacion);
        Assert.DoesNotContain("PasswordHash", autorizacion);
    }

    [Fact]
    public async Task Consumo_MantieneLimitesUtcYCuentaTodosLosEstados()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();
        await using var db = bd.CrearContexto();
        var consulta = ControlConsumoIAService.ConsultarConsumo(db, 1, Dia, Mes);
        Assert.Null(await consulta.SingleOrDefaultAsync());

        void Agregar(int profesional, DateTime fecha, EstadoOperacionGeneracionIA estado)
        {
            db.OperacionesGeneracionIA.Add(new OperacionGeneracionIA
            {
                Id = Guid.NewGuid(), NutricionistaId = profesional, Estado = estado,
                ClaveIdempotencia = Guid.NewGuid(), FechaCreacionUtc = fecha,
                BloqueoHastaUtc = fecha.AddMinutes(10)
            });
        }
        Agregar(1, Mes.AddSeconds(-1), EstadoOperacionGeneracionIA.Reservada);
        Agregar(1, Mes, EstadoOperacionGeneracionIA.Fallida);
        Agregar(2, Dia.AddSeconds(-1), EstadoOperacionGeneracionIA.Completada);
        Agregar(1, Dia, EstadoOperacionGeneracionIA.Incierta);
        Agregar(2, Dia.AddHours(1), EstadoOperacionGeneracionIA.Reservada);
        Agregar(2, Dia.AddHours(2), EstadoOperacionGeneracionIA.Completada);
        await db.SaveChangesAsync();

        Assert.Equal(new ContadoresConsumoIA(1, 2, 3, 5, false), await consulta.SingleAsync());
        Assert.Equal(new ContadoresConsumoIA(0, 0, 3, 5, false),
            await ControlConsumoIAService.ConsultarConsumo(db, 3, Dia, Mes).SingleAsync());
    }

    [Fact]
    public async Task Pertenencia_ExigeProfesionalExistenteYPacientePropio()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();
        await using var db = bd.CrearContexto();
        db.Nutricionistas.AddRange(new Nutricionista { Id = 1 }, new Nutricionista { Id = 2 });
        db.Pacientes.Add(new Paciente { Id = 3, NutricionistaId = 1 });
        await db.SaveChangesAsync();

        Assert.True(await ControlConsumoIAService.ConsultarPacienteAutorizado(db, 1, 3).AnyAsync());
        Assert.False(await ControlConsumoIAService.ConsultarPacienteAutorizado(db, 2, 3).AnyAsync());
        Assert.False(await ControlConsumoIAService.ConsultarPacienteAutorizado(db, 1, 4).AnyAsync());
        Assert.False(await ControlConsumoIAService.ConsultarPacienteAutorizado(db, 4, 3).AnyAsync());
    }
}
