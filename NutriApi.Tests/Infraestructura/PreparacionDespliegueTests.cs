using System.Data;
using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using NutriApi.Services.Pagos;
using NutriApp.Data;
using NutriApp.Models.Pagos;
using NutriApp.Models.Usuarios;

namespace NutriApi.Tests.Infraestructura;

public class PreparacionDespliegueTests
{
    [Fact]
    public void Indices_GeneraSoloDosAltasYPermiteRevertirSinConectarse()
    {
        using var db = new NutriAppDbContext(new DbContextOptionsBuilder<NutriAppDbContext>()
            .UseNpgsql("Host=127.0.0.1;Port=1;Database=offline").Options);
        const string anterior = "20261218201132_AgregarPlanificacionNutricionalDieta";
        const string actual = "20261223175743_OptimizarActivacionesYHistorialPagos";
        var migrador = db.GetService<IMigrator>();
        var alta = migrador.GenerateScript(anterior, actual);
        var baja = migrador.GenerateScript(actual, anterior);
        Assert.Equal(2, alta.Split("CREATE INDEX").Length - 1);
        Assert.Contains("WHERE \"Estado\" = 1 AND \"FechaActivacionProgramada\" IS NOT NULL", alta);
        Assert.Contains("(\"PacienteId\", \"FechaPago\" DESC, \"Id\" DESC)", alta);
        Assert.DoesNotContain("DROP ", alta);
        Assert.DoesNotContain("ALTER TABLE", alta);
        Assert.Contains("DROP INDEX \"IX_Dietas_ActivacionesPendientes\"", baja);
        Assert.Contains("DROP INDEX \"IX_PagosPacientes_PacienteId_FechaPago_Id\"", baja);
        Assert.False(db.Database.HasPendingModelChanges());
        Assert.Equal(ConnectionState.Closed, db.Database.GetDbConnection().State);
    }

    [Fact]
    public async Task Vida_RespondeSinAutenticacionNiDetallesInternos()
    {
        await using var factory = new ApiPruebasFactory();
        using var cliente = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false
        });
        using var respuesta = await cliente.GetAsync("/health/live");
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Equal("Healthy", await respuesta.Content.ReadAsStringAsync());
        Assert.True(respuesta.Headers.CacheControl?.NoStore);
        using var privada = await cliente.GetAsync("/api/pacientes");
        Assert.Equal(HttpStatusCode.Unauthorized, privada.StatusCode);
    }

    [Fact]
    public async Task Recordatorios_AvanzaSinSaltarCuotasCuandoCambianLasReservas()
    {
        await using var factory = new ApiPruebasFactory();
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<NutriAppDbContext>();
        var servicio = scope.ServiceProvider.GetRequiredService<RecordatorioCuotaService>();
        var fecha = new DateOnly(2030, 2, 1);
        db.Pacientes.Add(new Paciente
        {
            Id = 501, Activo = true, EmailConfirmed = true, Email = "prueba@example.invalid"
        });
        for (var i = 1; i <= 85; i++)
            db.CuotasPacientes.Add(new CuotaPaciente
            {
                Id = i, PacienteId = 501, Periodo = fecha.AddMonths(-i),
                FechaVencimiento = fecha, Monto = 100, Concepto = "Cuota", Anulada = i == 85
            });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var ids = new List<int>();
        await foreach (var fila in servicio.LeerCandidatosAsync(fecha, CancellationToken.None))
        {
            ids.Add(fila.Id);
            if (ids.Count != 1) continue;
            foreach (var id in new[] { 1, 70 })
                db.RecordatoriosCuotas.Add(new RecordatorioCuota
                {
                    CuotaPacienteId = id, FechaVencimiento = fecha, FechaReservaUtc = DateTime.UtcNow
                });
            await db.SaveChangesAsync();
        }
        Assert.Equal(Enumerable.Range(1, 84).Where(id => id != 70), ids);
        using var cancelacion = new CancellationTokenSource();
        await using var cursor = servicio.LeerCandidatosAsync(fecha, cancelacion.Token).GetAsyncEnumerator();
        Assert.True(await cursor.MoveNextAsync());
        cancelacion.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cursor.MoveNextAsync().AsTask());
    }
}
