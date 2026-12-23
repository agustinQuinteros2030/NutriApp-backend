using System.Reflection;
using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using NutriApi.Services.Email;
using NutriApp.Data;

[assembly: WebApplicationFactoryContentRoot(
    "NutriApi",
    "../../../../",
    "NutriApi.csproj",
    "0"
)]

namespace NutriApi.Tests.Infraestructura;

public sealed class ApiPruebasFactory
    : WebApplicationFactory<Program>
{
    private readonly string _nombreBaseDatos =
        $"thresh_http_{Guid.NewGuid():N}";

    public const string Issuer = "THRESH.Tests";

    public const string Audience = "THRESH.Tests.Client";

    public TimeProvider? Reloj { get; init; }

    public Action<IServiceCollection>? ConfigurarServiciosDePrueba { get; init; }

    public string ClaveJwt { get; } =
        Convert.ToBase64String(
            RandomNumberGenerator.GetBytes(64)
        );

    protected override IEnumerable<Assembly> GetTestAssemblies()
    {
        return new[]
        {
            typeof(ApiPruebasFactory).Assembly
        };
    }

    protected override IHost CreateHost(IHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        builder.ConfigureHostConfiguration(config =>
        {
            config.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["ConnectionStrings:DefaultConnection"] =
                        "Host=127.0.0.1;Port=1;Database=thresh_test;"
                        + "Username=test;Password=test;Timeout=1",

                    ["Jwt:Key"] = ClaveJwt,

                    ["Jwt:Issuer"] = Issuer,

                    ["Jwt:Audience"] = Audience,

                    ["Jwt:ExpirationMinutes"] = "120",

                    ["Aplicacion:FrontendUrl"] =
                        "https://thresh.test",

                    ["Cors:AllowedOrigins:0"] =
                        "https://thresh.test",

                    ["Email:Habilitado"] = "false",

                    ["Email:ApiKey"] = "",

                    ["InteligenciaArtificial:Habilitada"] = "false",
                    ["InteligenciaArtificial:ApiKey"] = "",
                    ["SeguimientoIA:Habilitada"] = "false",

                    ["RecordatoriosCuotas:Habilitado"] =
                        "false",

                    ["Auth:PermitirRegistroNutricionistas"] =
                        "false"
                }
            );
        });

        return base.CreateHost(builder);
    }

    protected override void ConfigureWebHost(
        IWebHostBuilder builder)
    {
        builder.ConfigureTestServices(servicios =>
        {
            if (Reloj is not null)
            {
                servicios.AddSingleton<TimeProvider>(Reloj);
            }

            // ======================================
            // REEMPLAZAR POSTGRESQL POR INMEMORY
            // ======================================

            servicios.RemoveAll<NutriAppDbContext>();

            servicios.RemoveAll<
                DbContextOptions<NutriAppDbContext>
            >();

            servicios.RemoveAll<
                IDbContextOptionsConfiguration<NutriAppDbContext>
            >();

            servicios.AddDbContext<NutriAppDbContext>(
                options =>
                    options.UseInMemoryDatabase(
                        _nombreBaseDatos
                    )
            );

            // ======================================
            // DESACTIVAR WORKERS DE LA APLICACION
            // ======================================

            var nombresWorkers = new HashSet<string>
            {
                "RecuperacionPasswordWorker",
                "ActivacionProgramadaDietasWorker",
                "RecordatorioCuotaWorker",
                "ConfirmacionEmailWorker"
            };

            var workers = servicios
                .Where(s =>
                    s.ServiceType == typeof(IHostedService)
                    && s.ImplementationType != null
                    && nombresWorkers.Contains(
                        s.ImplementationType.Name
                    )
                )
                .ToList();

            foreach (var worker in workers)
            {
                servicios.Remove(worker);
            }

            // ======================================
            // DESACTIVAR CORREOS REALES
            // ======================================

            servicios.RemoveAll<IEmailService>();

            servicios.AddSingleton<IEmailService>(
                new EmailPrueba()
            );

            // ======================================
            // DATA PROTECTION EN MEMORIA
            // ======================================

            servicios.RemoveAll<IDataProtectionProvider>();

            servicios.AddSingleton<IDataProtectionProvider>(
                new EphemeralDataProtectionProvider()
            );

            ConfigurarServiciosDePrueba?.Invoke(servicios);
        });
    }

    private sealed class EmailPrueba : IEmailService
    {
        public Task<ResultadoEnvioEmail> EnviarAsync(
            string destinatario,
            string asunto,
            string contenidoHtml,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            return Task.FromResult(
                ResultadoEnvioEmail.NoConfigurado
            );
        }
    }
}
