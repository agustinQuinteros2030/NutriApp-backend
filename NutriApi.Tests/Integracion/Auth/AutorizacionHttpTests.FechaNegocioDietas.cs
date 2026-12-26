using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NutriApi.Services.Dietas;
using NutriApi.Tests.Infraestructura;
using NutriApp.Data;

namespace NutriApi.Tests.Integracion.Auth;

public partial class AutorizacionHttpTests
{
    private sealed class RelojDietas(DateTimeOffset instante) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => instante;
    }

    [Theory]
    [InlineData(0, 0, false)]
    [InlineData(2, 59, false)]
    [InlineData(3, 0, false)]
    [InlineData(2, 59, true)]
    public async Task FechaNegocioDietas_ArchivoUsaDiaArgentinoYAuditoriaUtc(
        int hora, int minuto, bool finExplicito)
    {
        var instante = new DateTimeOffset(2028, 1, 1, hora, minuto, 0, TimeSpan.Zero);
        await using var factory = new ApiPruebasFactory();
        var e = await CrearEscenarioAsync(factory);
        using var alcance = factory.Services.CreateScope();
        var db = alcance.ServiceProvider.GetRequiredService<NutriAppDbContext>();
        var dieta = await db.Dietas.SingleAsync(d => d.Id == e.DietaId);
        DateOnly? fin = finExplicito ? new DateOnly(2028, 1, 15) : null;
        dieta.FechaFin = fin;
        await db.SaveChangesAsync();

        var servicio = new DietaService(db, new RelojDietas(instante));
        var resultado = await servicio.ArchivarAsync(e.NutricionistaId, e.PacienteId, e.DietaId);
        Assert.True(resultado.Exitoso, resultado.Error);
        var guardada = await db.Dietas.AsNoTracking().SingleAsync(d => d.Id == e.DietaId);
        var diaLocal = hora < 3 ? new DateOnly(2027, 12, 31) : new DateOnly(2028, 1, 1);
        Assert.Equal(fin ?? diaLocal, guardada.FechaFin);
        Assert.Equal(instante.UtcDateTime, guardada.FechaActualizacion);
    }
}
