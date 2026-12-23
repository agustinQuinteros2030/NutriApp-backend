using Microsoft.EntityFrameworkCore;
using NutriApi.Services.ControlSeguimiento;
using NutriApi.Tests.Infraestructura;
using NutriApp.Data;
using NutriApp.Models.ControlSeguimiento;
using NutriApp.Models.Usuarios;
using Xunit;

namespace NutriApi.Tests.Integracion.ControlSeguimiento;

public class ResumenControlSeguimientoTests
{
    [Fact]
    public async Task CuentaSoloControlesActivosPropiosConLimitesInclusivos()
    {
        await using var baseDatos = await BaseDatosPruebas.CrearAsync();
        await using var contexto = baseDatos.CrearContexto();
        var hoy = new DateOnly(2026, 12, 30);

        void Agregar(int id, int dias, int nutricionistaId = 10, bool activo = true)
        {
            contexto.Pacientes.Add(new Paciente
            {
                Id = id,
                Nombre = "Paciente",
                Apellido = "Prueba",
                NutricionistaId = nutricionistaId,
            });
            contexto.ControlesSeguimientoPacientes.Add(new ControlSeguimientoPaciente
            {
                PacienteId = id,
                ProximoSeguimiento = hoy.AddDays(dias),
                Activo = activo,
            });
        }

        Agregar(1, -1);
        Agregar(2, 0);
        Agregar(3, 1);
        Agregar(4, 3);
        Agregar(5, 4);
        Agregar(6, 0, activo: false);
        Agregar(7, -1, nutricionistaId: 20);
        await contexto.SaveChangesAsync();

        var servicio = new ControlSeguimientoService(contexto);
        var resumen = await servicio.ConsultarResumen(10, hoy).SingleAsync();

        Assert.Equal(1, resumen.Vencidos);
        Assert.Equal(1, resumen.ParaHoy);
        Assert.Equal(2, resumen.Proximos);
        Assert.Equal(1, resumen.AlDia);
    }

    [Fact]
    public async Task SinControlesDevuelveResumenEnCero()
    {
        await using var baseDatos = await BaseDatosPruebas.CrearAsync();
        await using var contexto = baseDatos.CrearContexto();
        var resultado = await new ControlSeguimientoService(contexto).ObtenerResumenAsync(10);

        Assert.True(resultado.Exitoso);
        Assert.NotNull(resultado.Datos);
        Assert.Equal(0, resultado.Datos.Vencidos);
        Assert.Equal(0, resultado.Datos.ParaHoy);
        Assert.Equal(0, resultado.Datos.Proximos);
        Assert.Equal(0, resultado.Datos.AlDia);
    }

    [Fact]
    public void NpgsqlTraduceLosCuatroConteosFiltradosEnUnaConsulta()
    {
        var opciones = new DbContextOptionsBuilder<NutriAppDbContext>()
            .UseNpgsql("Host=localhost;Database=prueba")
            .Options;
        using var contexto = new NutriAppDbContext(opciones);
        var sql = new ControlSeguimientoService(contexto)
            .ConsultarResumen(10, new DateOnly(2026, 12, 30))
            .ToQueryString();

        Assert.Equal(4, sql.Split("count(*) FILTER (WHERE ").Length - 1);
    }
}
