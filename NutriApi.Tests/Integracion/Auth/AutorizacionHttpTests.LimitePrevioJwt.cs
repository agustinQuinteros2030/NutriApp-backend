using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NutriApi.Tests.Infraestructura;
using NutriApp.Data;

namespace NutriApi.Tests.Integracion.Auth;

public partial class AutorizacionHttpTests
{
    [Fact]
    public async Task LimitePrevioJwt_ComparteElContadorPorIpYRechazaSinResolverElContexto()
    {
        var contextos = 0;
        var validaciones = 0;
        await using var factory = new ApiPruebasFactory
        {
            ConfigurarServiciosDePrueba = servicios =>
            {
                servicios.ConfigureDbContext<NutriAppDbContext>(_ => Interlocked.Increment(ref contextos));
                servicios.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, opciones =>
                {
                    var validar = opciones.Events.OnTokenValidated;
                    opciones.Events.OnTokenValidated = contexto =>
                    {
                        Interlocked.Increment(ref validaciones);
                        return validar(contexto);
                    };
                });
            }
        };
        var escenario = await CrearEscenarioAsync(factory);
        using var cliente = CrearCliente(factory, escenario.TokenPaciente);

        // Un cliente puede adjuntar su JWT incluso al login. El cuerpo inválido
        // impide que la acción realice búsquedas de credenciales.
        for (var i = 0; i < 4; i++)
        {
            using var login = await cliente.PostAsJsonAsync("/api/auth/login", new { });
            Assert.Equal(HttpStatusCode.BadRequest, login.StatusCode);
        }
        Assert.Equal(0, validaciones);

        const string protegida = "/api/auth/email/confirmar";
        using var quinta = await cliente.PostAsJsonAsync(protegida, new { });
        Assert.Equal(HttpStatusCode.BadRequest, quinta.StatusCode);
        Assert.Equal(1, validaciones);
        var antesDelRechazo = contextos;

        using var sexta = await cliente.PostAsJsonAsync(protegida, new { });
        Assert.Equal(HttpStatusCode.TooManyRequests, sexta.StatusCode);
        Assert.Equal(1, validaciones);
        Assert.Equal(antesDelRechazo, contextos);

        using var perfil = await cliente.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.OK, perfil.StatusCode);
        Assert.Equal(2, validaciones);
        Assert.True(contextos > antesDelRechazo);
    }

    [Fact]
    public async Task LimitePrevioJwt_LaAccionProtegidaRevalidaLaSesionEnCadaSolicitud()
    {
        await using var factory = new ApiPruebasFactory();
        var escenario = await CrearEscenarioAsync(factory);
        using var cliente = CrearCliente(factory, escenario.TokenPaciente);
        const string ruta = "/api/auth/email/confirmar";
        using var inicial = await cliente.PostAsJsonAsync(ruta, new { });
        Assert.Equal(HttpStatusCode.BadRequest, inicial.StatusCode);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<NutriAppDbContext>();
            var usuario = await db.Users.SingleAsync(u => u.Id == escenario.PacienteId);
            usuario.SecurityStamp = Guid.NewGuid().ToString();
            await db.SaveChangesAsync();
        }

        using var revocada = await cliente.PostAsJsonAsync(ruta, new { });
        Assert.Equal(HttpStatusCode.Unauthorized, revocada.StatusCode);
    }
}
