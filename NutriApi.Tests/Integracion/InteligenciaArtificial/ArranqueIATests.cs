using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NutriApi.Configuracion;
using NutriApi.Services.InteligenciaArtificial;
using NutriApi.Tests.Infraestructura;
using NutriApp.Data;

namespace NutriApi.Tests.Integracion.InteligenciaArtificial;

public sealed class ArranqueIATests
{
    private const string Clave = "InteligenciaArtificial:ApiKey";
    private const string Ficticia = "marcador-ficticio-no-registrar";

    [Theory]
    [InlineData(false, false, null, false)]
    [InlineData(false, false, Ficticia, true)]
    [InlineData(true, false, null, false)]
    [InlineData(true, false, Ficticia, true)]
    [InlineData(false, true, null, false)]
    [InlineData(false, true, Ficticia, true)]
    [InlineData(true, true, null, false)]
    [InlineData(true, true, Ficticia, true)]
    [InlineData(true, false, "", false)]
    [InlineData(false, true, "   ", false)]
    public Task Matriz(bool dietas, bool semanal, string? credencial, bool disponible)
    {
        var datos = new Dictionary<string, string?>
        {
            ["InteligenciaArtificial:Habilitada"] = dietas.ToString(),
            ["SeguimientoIA:Habilitada"] = semanal.ToString()
        };
        if (semanal) datos["SeguimientoIA:Modelo"] = "modelo-simulado";
        if (credencial != null) datos[Clave] = credencial;
        return VerificarAsync(datos, null, disponible);
    }

    [Fact]
    public Task SinSeccionesIA_AmbasHabilitadasSinCredencial() => VerificarAsync(new(), null);

    [Fact]
    public Task SoloCredencial_AmbasDisponibles() => VerificarAsync(new() { [Clave] = Ficticia }, null, true);

    [Theory]
    [InlineData("SeguimientoIA:Modelo", "", "análisis semanal")]
    [InlineData("InteligenciaArtificial:Modelo", "invalido", "proveedor de IA")]
    [InlineData("InteligenciaArtificial:TimeoutSegundos", "0", "límites de inteligencia")]
    [InlineData("ControlConsumoIA:LimiteDiarioGlobal", "0", "límites de consumo")]
    public Task OpcionesInvalidas_DetienenInicializacion(string campo, string valor, string mensaje) =>
        VerificarAsync(new()
        {
            [Clave] = Ficticia,
            ["InteligenciaArtificial:Habilitada"] = "true",
            [campo] = valor
        }, mensaje);

    private static async Task VerificarAsync(Dictionary<string, string?> datos, string? error, bool disponible = false)
    {
        var accesos = 0;
        await using var fabrica = new ApiPruebasFactory
        {
            ConfigurarServiciosDePrueba = servicios =>
            {
                // El RoleManager del primer inicializador requiere el contexto.
                servicios.ConfigureDbContext<NutriAppDbContext>(_ => Interlocked.Increment(ref accesos));
            }
        };
        await using var app = fabrica.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.Sources.Clear();
                config.AddInMemoryCollection(datos);
            }));

        if (error != null)
        {
            var fallo = Assert.Throws<OptionsValidationException>(() => { _ = app.Services; });
            Assert.Contains(error, fallo.Message);
            Assert.DoesNotContain(Ficticia, fallo.ToString());
            Assert.Equal(0, accesos);
            return;
        }

        using var scope = app.Services.CreateScope();
        Assert.True(accesos > 0);
        var servicios = scope.ServiceProvider;
        var dietas = servicios.GetRequiredService<IOptions<InteligenciaArtificialOpciones>>().Value;
        var semanal = servicios.GetRequiredService<IOptions<SeguimientoIAOpciones>>().Value;
        Assert.Equal(datos.GetValueOrDefault("InteligenciaArtificial:Habilitada") != "False", dietas.Habilitada);
        Assert.Equal(datos.GetValueOrDefault("SeguimientoIA:Habilitada") != "False", semanal.Habilitada);
        EstadoProveedorIA Estado(bool habilitada) => !habilitada ? EstadoProveedorIA.Deshabilitado
            : disponible ? EstadoProveedorIA.Exito : EstadoProveedorIA.ProveedorNoDisponible;
        Assert.Equal(Estado(dietas.Habilitada), servicios.GetRequiredService<IProveedorIA>().DisponibilidadLocal);
        Assert.Equal(Estado(semanal.Habilitada),
            servicios.GetRequiredKeyedService<IProveedorIA>(SeguimientoIAOpciones.Seccion).DisponibilidadLocal);
        var roles = servicios.GetRequiredService<RoleManager<IdentityRole<int>>>();
        Assert.True(await roles.RoleExistsAsync("Nutricionista"));
        Assert.True(await roles.RoleExistsAsync("Paciente"));
    }
}
