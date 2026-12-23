using Microsoft.EntityFrameworkCore;
using NutriApi.Services.Dashboard;
using NutriApi.Tests.Infraestructura;
using NutriApp.Data;
using NutriApp.Models.Pagos;
using NutriApp.Models.Usuarios;
using Xunit;

namespace NutriApi.Tests.Integracion.Dashboard;

public class VencimientosDashboardTests
{
    [Fact]
    public void NpgsqlAgrupaYCalculaElPrimerVencimientoEnSql()
    {
        var opciones = new DbContextOptionsBuilder<NutriAppDbContext>()
            .UseNpgsql("Host=localhost;Database=prueba")
            .Options;
        using var contexto = new NutriAppDbContext(opciones);
        var sql = new DashboardNutricionistaService(contexto)
            .ConsultarVencimientosPorPaciente(10)
            .ToQueryString();

        Assert.Contains("GROUP BY", sql);
        Assert.Contains("min(", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("sum(", sql, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task PanelUsaPrimeraCuotaConSaldoYReservaElHistoricoParaPacientesSinCuotas()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();
        await using var contexto = bd.CrearContexto();
        var hoy = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-3));
        for (var id = 1; id <= 6; id++)
        {
            contexto.Pacientes.Add(new Paciente
            {
                Id = id,
                Nombre = "Ana",
                Apellido = "Ruiz",
                NutricionistaId = id == 5 ? 20 : 10,
                Activo = id != 6,
            });
        }

        void Cuota(int id, int paciente, int dias, bool anulada = false)
        {
            contexto.CuotasPacientes.Add(new CuotaPaciente
            {
                Id = id,
                PacienteId = paciente,
                Monto = 100m,
                Periodo = hoy.AddMonths(-id),
                FechaVencimiento = hoy.AddDays(dias),
                Anulada = anulada,
            });
        }

        void Pago(int paciente, int? cuota, decimal? monto)
        {
            contexto.PagosPacientes.Add(new PagoPaciente
            {
                PacienteId = paciente,
                CuotaPacienteId = cuota,
                Monto = monto,
                FechaPago = hoy.AddDays(-30),
                ProximoVencimiento = hoy.AddDays(-10),
            });
        }

        Cuota(1, 1, -20, anulada: true);
        Cuota(2, 1, -15);
        Pago(1, 2, 60m);
        Pago(1, 2, 40m);
        Cuota(3, 1, 3);
        Cuota(4, 1, -4);
        Pago(1, 4, 50m);
        Cuota(5, 2, -8, anulada: true);
        Pago(2, null, null);
        Cuota(6, 3, -9);
        Pago(3, 6, 100m);
        Pago(4, null, null);
        Cuota(7, 5, -7);
        Cuota(8, 6, -6);
        await contexto.SaveChangesAsync();

        var servicio = new DashboardNutricionistaService(contexto);
        var cuotas = await servicio.ConsultarVencimientosPorPaciente(10).ToListAsync();
        Assert.Equal(3, cuotas.Count);
        Assert.Null(cuotas.Single(c => c.PacienteId == 2).Vencimiento);
        Assert.Null(cuotas.Single(c => c.PacienteId == 3).Vencimiento);

        var panel = await servicio.ObtenerAsync(10);
        Assert.Equal(2, panel.CobrosVencidos);
        Assert.Equal(0, panel.CobrosProximosAVencer);
        Assert.Equal(new[] { 4, 1 }, panel.CobrosVencidosDetalle.Select(c => c.PacienteId));
        var parcial = panel.CobrosVencidosDetalle.Last();
        Assert.Equal(hoy.AddDays(-4), parcial.ProximoVencimiento);
        Assert.Equal(hoy.AddDays(-30), parcial.UltimoPago);
        Assert.Equal("Ana Ruiz", parcial.NombrePaciente);
    }
}
