using NutriApi.Services.ControlSeguimiento;
using NutriApi.Tests.Infraestructura;
using NutriApp.Models.ControlSeguimiento;
using NutriApp.Models.Usuarios;
using Xunit;

namespace NutriApi.Tests.Integracion.ControlSeguimiento;

public class ListadoControlSeguimientoTests
{
    [Fact]
    public async Task ListadoConservaOrdenEstadosYFiltroPorNutricionista()
    {
        await using var baseDatos = await BaseDatosPruebas.CrearAsync();
        await using var contexto = baseDatos.CrearContexto();
        var pasado = new DateOnly(2000, 1, 1);
        var futuro = new DateOnly(2100, 1, 1);

        void Agregar(int id, string apellido, DateOnly fecha, bool activo = true, int propietario = 10)
        {
            contexto.Pacientes.Add(new Paciente
            {
                Id = id,
                Nombre = "Ana",
                Apellido = apellido,
                NutricionistaId = propietario,
            });
            contexto.ControlesSeguimientoPacientes.Add(new ControlSeguimientoPaciente
            {
                PacienteId = id,
                Activo = activo,
                ProximoSeguimiento = fecha,
            });
        }

        Agregar(1, "Ruiz", futuro);
        Agregar(2, "Sosa", pasado);
        Agregar(3, "Alonso", futuro);
        Agregar(4, "Gil", pasado, activo: false);
        Agregar(5, "Perez", pasado, propietario: 20);
        await contexto.SaveChangesAsync();

        var servicio = new ControlSeguimientoService(contexto);
        var activos = await servicio.ObtenerTodosAsync(10);
        var todos = await servicio.ObtenerTodosAsync(10, incluirInactivos: true);

        Assert.NotNull(activos.Datos);
        Assert.NotNull(todos.Datos);
        Assert.Equal(new[] { 2, 3, 1 }, activos.Datos.Select(c => c.PacienteId));
        Assert.Equal(new[] { 2, 3, 1, 4 }, todos.Datos.Select(c => c.PacienteId));
        Assert.Equal(
            new[] { "Vencido", "AlDia", "AlDia", "Desactivado" },
            todos.Datos.Select(c => c.Estado)
        );
        Assert.Equal("Ana", todos.Datos[0].NombrePaciente);
        Assert.Equal("Sosa", todos.Datos[0].ApellidoPaciente);
        Assert.Equal(pasado, todos.Datos[0].ProximoSeguimiento);
    }
}
