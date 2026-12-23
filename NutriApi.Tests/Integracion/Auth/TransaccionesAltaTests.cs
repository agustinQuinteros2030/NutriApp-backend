using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using NutriApi.DTOs.Auth;
using NutriApi.DTOs.Pacientes;
using NutriApi.Services.Auth;
using NutriApi.Services.Pacientes;
using NutriApi.Tests.Infraestructura;
using NutriApp.Data;

namespace NutriApi.Tests.Integracion.Auth;

public class TransaccionesAltaTests
{
    [Fact]
    public async Task CorreoExistente_RechazaAmbasAltasSinAbrirTransaccion()
    {
        // InMemory falla si alguno de los dos flujos intenta iniciar una transacción.
        await using var factory = new ApiPruebasFactory();
        await using var scope = factory.Services.CreateAsyncScope();
        var servicios = scope.ServiceProvider;
        var usuarios = servicios.GetRequiredService<UserManager<UsuarioAplicacion>>();
        var existente = new Nutricionista { Email = "alta@example.com", UserName = "alta@example.com" };
        Assert.True((await usuarios.CreateAsync(existente)).Succeeded);

        const string correo = " ALTA@example.com ";
        var paciente = await servicios.GetRequiredService<IPacienteService>()
            .CrearAsync(existente.Id, new CrearPacienteDto { Email = correo });
        var profesional = await servicios.GetRequiredService<IAuthService>()
            .RegistrarNutricionistaAsync(new RegistroNutricionistaDto { Email = correo });

        Assert.False(paciente.Exitoso);
        Assert.False(profesional.Exitoso);
        Assert.Equal("Ya existe un usuario con ese email.", paciente.Error);
        Assert.Equal(paciente.Error, profesional.Error);
        Assert.Equal(1, await usuarios.Users.CountAsync());
    }

    [Fact]
    public async Task AltaPaciente_ConservaRolYPerfil()
    {
        await using var factory = new ApiPruebasFactory
        {
            ConfigurarServiciosDePrueba = servicios =>
                servicios.ConfigureDbContext<NutriAppDbContext>(opciones =>
                    opciones.ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)))
        };
        await using var scope = factory.Services.CreateAsyncScope();
        var servicios = scope.ServiceProvider;
        var usuarios = servicios.GetRequiredService<UserManager<UsuarioAplicacion>>();
        var profesional = new Nutricionista { Email = "nutri@example.com", UserName = "nutri@example.com" };
        Assert.True((await usuarios.CreateAsync(profesional)).Succeeded);
        var resultado = await servicios.GetRequiredService<IPacienteService>()
            .CrearAsync(profesional.Id, new CrearPacienteDto
            {
                Nombre = "Ana", Apellido = "Prueba", Email = "paciente@example.com"
            });

        Assert.True(resultado.Exitoso, resultado.Error);
        var paciente = await usuarios.FindByEmailAsync("paciente@example.com");
        Assert.NotNull(paciente);
        Assert.True(await usuarios.IsInRoleAsync(paciente, Roles.Paciente));
        var db = servicios.GetRequiredService<NutriAppDbContext>();
        Assert.Equal(paciente.Id, (await db.PerfilesPacientes.SingleAsync()).PacienteId);
    }
}
