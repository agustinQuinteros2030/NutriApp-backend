using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NutriApi.Configuracion;
using NutriApi.DTOs.Dietas;
using NutriApi.DTOs.InteligenciaArtificial;
using NutriApi.Services.Auth;
using NutriApi.Services.InteligenciaArtificial;
using NutriApi.Tests.Infraestructura;
using NutriApp.Data;
using NutriApp.Enums;
using NutriApp.Models.Usuarios;
using Xunit;

namespace NutriApi.Tests.Integracion.InteligenciaArtificial;

[Trait("Categoria", "Integracion")]
public sealed class DietasIAHttpTests
{
    private const string Password = "Prueba123";

    // ==========================================
    // AUTENTICACION
    // ==========================================

    [Theory]
    [InlineData("generar")]
    [InlineData("confirmar")]
    public async Task Endpoint_SinJwt_Retorna401(
        string accion
    )
    {
        await using var original =
            new ApiPruebasFactory();

        await using var factory =
            ConfigurarFactory(original);

        using var client =
            CrearCliente(factory);

        using var respuesta = await EnviarAsync(
            client,

            1,

            accion
        );

        Assert.Equal(
            HttpStatusCode.Unauthorized,

            respuesta.StatusCode
        );
    }

    // ==========================================
    // AUTORIZACION POR ROL
    // ==========================================

    [Theory]
    [InlineData("generar")]
    [InlineData("confirmar")]
    public async Task Endpoint_RolPaciente_Retorna403(
        string accion
    )
    {
        await using var original =
            new ApiPruebasFactory();

        await using var factory =
            ConfigurarFactory(original);

        var escenario =
            await CrearEscenarioAsync(factory);

        using var client = CrearCliente(
            factory,

            escenario.TokenPaciente
        );

        using var respuesta = await EnviarAsync(
            client,

            escenario.PacienteId,

            accion
        );

        Assert.Equal(
            HttpStatusCode.Forbidden,

            respuesta.StatusCode
        );

        await VerificarSinEscriturasAsync(factory);
    }

    // ==========================================
    // FUNCIONALIDAD DESHABILITADA
    // ==========================================

    [Theory]
    [InlineData("generar")]
    [InlineData("confirmar")]
    public async Task Endpoint_IADeshabilitada_Retorna503(
        string accion
    )
    {
        await using var original =
            new ApiPruebasFactory();

        await using var factory =
            ConfigurarFactory(original);

        var escenario =
            await CrearEscenarioAsync(factory);

        using var client = CrearCliente(
            factory,

            escenario.TokenNutricionista
        );

        using var respuesta = await EnviarAsync(
            client,

            escenario.PacienteId,

            accion
        );

        Assert.Equal(
            HttpStatusCode.ServiceUnavailable,

            respuesta.StatusCode
        );

        var contenido =
            await respuesta.Content.ReadAsStringAsync();

        Assert.Contains(
            "Deshabilitada",

            contenido
        );

        Assert.True(
            respuesta.Headers.CacheControl?.NoStore
                == true
        );

        await VerificarSinEscriturasAsync(factory);
    }

    // ==========================================
    // CLAVES DE IDEMPOTENCIA INVALIDAS
    // ==========================================

    [Theory]
    [InlineData(null)]
    [InlineData("clave-invalida")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    public async Task Generar_ClaveInvalida_Retorna400(
        string? clave
    )
    {
        await using var original =
            new ApiPruebasFactory();

        await using var factory =
            ConfigurarFactory(original);

        var escenario =
            await CrearEscenarioAsync(factory);

        using var client = CrearCliente(
            factory,

            escenario.TokenNutricionista
        );

        using var request = new HttpRequestMessage(
            HttpMethod.Post,

            $"/api/pacientes/{escenario.PacienteId}"
            + "/dietas/ia/generar"
        );

        request.Content =
            JsonContent.Create(CrearGeneracion());

        if (clave is not null)
        {
            request.Headers.TryAddWithoutValidation(
                "Idempotency-Key",

                clave
            );
        }

        using var respuesta =
            await client.SendAsync(request);

        Assert.Equal(
            HttpStatusCode.BadRequest,

            respuesta.StatusCode
        );

        var contenido =
            await respuesta.Content.ReadAsStringAsync();

        Assert.Contains(
            "ClaveIdempotenciaInvalida",

            contenido
        );

        await VerificarSinEscriturasAsync(factory);
    }

    // ==========================================
    // ENCABEZADOS DUPLICADOS
    // ==========================================

    [Fact]
    public async Task Generar_ClavesMultiples_Retorna400()
    {
        await using var original =
            new ApiPruebasFactory();

        await using var factory =
            ConfigurarFactory(original);

        var escenario =
            await CrearEscenarioAsync(factory);

        using var client = CrearCliente(
            factory,

            escenario.TokenNutricionista
        );

        using var request = new HttpRequestMessage(
            HttpMethod.Post,

            $"/api/pacientes/{escenario.PacienteId}"
            + "/dietas/ia/generar"
        );

        request.Content =
            JsonContent.Create(CrearGeneracion());

        request.Headers.TryAddWithoutValidation(
            "Idempotency-Key",

            new[]
            {
                Guid.NewGuid().ToString("D"),

                Guid.NewGuid().ToString("D")
            }
        );

        using var respuesta =
            await client.SendAsync(request);

        Assert.Equal(
            HttpStatusCode.BadRequest,

            respuesta.StatusCode
        );

        await VerificarSinEscriturasAsync(factory);
    }

    // ==========================================
    // OPERACION INVALIDA
    // ==========================================

    [Fact]
    public async Task Confirmar_OperacionVacia_Retorna400()
    {
        await using var original =
            new ApiPruebasFactory();

        await using var factory =
            ConfigurarFactory(original);

        var escenario =
            await CrearEscenarioAsync(factory);

        using var client = CrearCliente(
            factory,

            escenario.TokenNutricionista
        );

        var dto = CrearConfirmacion();

        dto.OperacionId = Guid.Empty;

        using var respuesta =
            await client.PostAsJsonAsync(
                $"/api/pacientes/{escenario.PacienteId}"
                + "/dietas/ia/confirmar",

                dto
            );

        Assert.Equal(
            HttpStatusCode.BadRequest,

            respuesta.StatusCode
        );

        await VerificarSinEscriturasAsync(factory);
    }

    // ==========================================
    // PROPUESTA AUSENTE
    // ==========================================

    [Fact]
    public async Task Confirmar_SinDieta_Retorna400()
    {
        await using var original =
            new ApiPruebasFactory();

        await using var factory =
            ConfigurarFactory(original);

        var escenario =
            await CrearEscenarioAsync(factory);

        using var client = CrearCliente(
            factory,

            escenario.TokenNutricionista
        );

        using var respuesta =
            await client.PostAsJsonAsync(
                $"/api/pacientes/{escenario.PacienteId}"
                + "/dietas/ia/confirmar",

                new ConfirmarDietaIADto
                {
                    OperacionId = Guid.NewGuid(),

                    Dieta = null
                }
            );

        Assert.Equal(
            HttpStatusCode.BadRequest,

            respuesta.StatusCode
        );

        await VerificarSinEscriturasAsync(factory);
    }

    // ==========================================
    // AISLAMIENTO ENTRE NUTRICIONISTAS
    // ==========================================

    [Fact]
    public async Task Generar_SinCredencial_Retorna503SinReservarConsumo()
    {
        await using var factory = new ApiPruebasFactory
        {
            ConfigurarServiciosDePrueba = servicios =>
                servicios.PostConfigure<InteligenciaArtificialOpciones>(o =>
                {
                    o.Habilitada = true;
                    o.ApiKey = " ";
                })
        };
        var escenario = await CrearEscenarioAsync(factory);
        using var client = CrearCliente(factory, escenario.TokenNutricionista);
        using var respuesta = await EnviarAsync(client, escenario.PacienteId, "generar");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, respuesta.StatusCode);
        await VerificarSinEscriturasAsync(factory);
    }

    [Theory]
    [InlineData("generar")]
    [InlineData("confirmar")]
    public async Task Endpoint_PacienteAjeno_Retorna404(
        string accion
    )
    {
        await using var original =
            new ApiPruebasFactory();

        await using var factory =
            ConfigurarFactory(
                original,

                habilitada: true
            );

        var escenario =
            await CrearEscenarioAsync(factory);

        using var client = CrearCliente(
            factory,

            escenario.TokenNutricionista
        );

        using var respuesta = await EnviarAsync(
            client,

            escenario.PacienteAjenoId,

            accion
        );

        Assert.Equal(
            HttpStatusCode.NotFound,

            respuesta.StatusCode
        );

        await VerificarSinEscriturasAsync(factory);
    }

    // ==========================================
    // INFRAESTRUCTURA DE PRUEBA AISLADA
    // ==========================================

    private static WebApplicationFactory<Program>
        ConfigurarFactory(
            ApiPruebasFactory original,

            bool habilitada = false
        )
    {
        return original.WithWebHostBuilder(
            builder =>
            {
                builder.ConfigureTestServices(
                    servicios =>
                    {
                        servicios.PostConfigure<
                            InteligenciaArtificialOpciones
                        >(
                            opciones =>
                            {
                                opciones.Habilitada =
                                    habilitada;

                                opciones.Proveedor =
                                    "Groq";

                                opciones.Modelo =
                                    "openai/gpt-oss-120b";

                                opciones.ApiKey =
                                    "clave-ficticia-de-prueba";
                            }
                        );

                        // Nunca utilizamos el proveedor
                        // real en estas pruebas.

                        servicios.RemoveAll<IProveedorIA>();

                        servicios.AddSingleton<IProveedorIA>(
                            new ProveedorNoPermitido()
                        );
                    }
                );
            }
        );
    }

    // ==========================================
    // CLIENTE HTTP
    // ==========================================

    private static HttpClient CrearCliente(
        WebApplicationFactory<Program> factory,

        string? token = null
    )
    {
        var client = factory.CreateClient(
            new WebApplicationFactoryClientOptions
            {
                BaseAddress =
                    new Uri("https://localhost"),

                AllowAutoRedirect = false,

                HandleCookies = false
            }
        );

        if (token is not null)
        {
            client.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue(
                    "Bearer",

                    token
                );
        }

        return client;
    }

    // ==========================================
    // ENVIAR SOLICITUD HTTP
    // ==========================================

    private static async Task<HttpResponseMessage>
        EnviarAsync(
            HttpClient client,

            int pacienteId,

            string accion
        )
    {
        using var request =
            new HttpRequestMessage(
                HttpMethod.Post,

                $"/api/pacientes/{pacienteId}"
                + $"/dietas/ia/{accion}"
            );

        if (accion == "generar")
        {
            request.Headers.TryAddWithoutValidation(
                "Idempotency-Key",

                Guid.NewGuid().ToString("D")
            );

            request.Content =
                JsonContent.Create(CrearGeneracion());
        }
        else
        {
            request.Content =
                JsonContent.Create(CrearConfirmacion());
        }

        return await client.SendAsync(request);
    }

    // ==========================================
    // DTO DE GENERACION
    // ==========================================

    private static GenerarDietaIADto CrearGeneracion()
    {
        return new GenerarDietaIADto
        {
            Nombre = "Dieta HTTP de prueba",

            FechaInicio =
                new DateOnly(2026, 12, 14),

            ObjetivoCalorias = 2500m,

            ObjetivoProteinas = 180m,

            ObjetivoCarbohidratos = 310m,

            ObjetivoGrasas = 60m,

            TiposComida = [1, 3, 4, 5],

            OpcionesPorComida = 2
        };
    }

    // ==========================================
    // DTO DE CONFIRMACION
    // ==========================================

    private static ConfirmarDietaIADto CrearConfirmacion()
    {
        return new ConfirmarDietaIADto
        {
            OperacionId = Guid.NewGuid(),

            Dieta = new CrearDietaDesdeContenidoDto
            {
                Nombre = "Dieta HTTP de prueba",

                FechaInicio =
                    new DateOnly(2026, 12, 14),

                Contenido =
                    new NutriApi.DTOs.PlantillasDietas
                        .PlantillaDietaContenidoDto()
            }
        };
    }

    // ==========================================
    // VERIFICAR AUSENCIA DE ESCRITURAS
    // ==========================================

    private static async Task VerificarSinEscriturasAsync(
        WebApplicationFactory<Program> factory
    )
    {
        await using var scope =
            factory.Services.CreateAsyncScope();

        var context = scope.ServiceProvider
            .GetRequiredService<NutriAppDbContext>();

        Assert.True(
            context.Database.IsInMemory()
        );

        Assert.Equal(
            0,

            await context.Dietas.CountAsync()
        );

        Assert.Equal(
            0,

            await context.PlantillasDietas.CountAsync()
        );

        Assert.Equal(
            0,

            await context.OperacionesGeneracionIA.CountAsync()
        );
    }

    // ==========================================
    // CREAR ESCENARIO DE AUTORIZACION
    // ==========================================

    private static async Task<Escenario>
        CrearEscenarioAsync(
            WebApplicationFactory<Program> factory
        )
    {
        await using var scope =
            factory.Services.CreateAsyncScope();

        var context = scope.ServiceProvider
            .GetRequiredService<NutriAppDbContext>();

        Assert.True(
            context.Database.IsInMemory()
        );

        var manager = scope.ServiceProvider
            .GetRequiredService<
                UserManager<UsuarioAplicacion>
            >();

        var tokenService = scope.ServiceProvider
            .GetRequiredService<ITokenService>();

        var nutricionista = new Nutricionista
        {
            Nombre = "Nutricionista",

            Apellido = "Prueba",

            Email = "nutri@test.local",

            UserName = "nutri@test.local",

            Activo = true
        };

        var nutricionistaAjeno = new Nutricionista
        {
            Nombre = "Nutricionista ajeno",

            Apellido = "Prueba",

            Email = "nutri.ajeno@test.local",

            UserName = "nutri.ajeno@test.local",

            Activo = true
        };

        await CrearUsuarioAsync(
            manager,

            nutricionista,

            Roles.Nutricionista
        );

        await CrearUsuarioAsync(
            manager,

            nutricionistaAjeno,

            Roles.Nutricionista
        );

        var paciente = new Paciente
        {
            Nombre = "Paciente propio",

            Apellido = "Prueba",

            Email = "paciente@test.local",

            UserName = "paciente@test.local",

            NutricionistaId = nutricionista.Id,

            Activo = true
        };

        var pacienteAjeno = new Paciente
        {
            Nombre = "Paciente ajeno",

            Apellido = "Prueba",

            Email = "paciente.ajeno@test.local",

            UserName = "paciente.ajeno@test.local",

            NutricionistaId = nutricionistaAjeno.Id,

            Activo = true
        };

        await CrearUsuarioAsync(
            manager,

            paciente,

            Roles.Paciente
        );

        await CrearUsuarioAsync(
            manager,

            pacienteAjeno,

            Roles.Paciente
        );

        var tokenNutricionista =
            await tokenService.GenerarTokenAsync(
                nutricionista
            );

        var tokenPaciente =
            await tokenService.GenerarTokenAsync(
                paciente
            );

        return new Escenario(
            paciente.Id,

            pacienteAjeno.Id,

            tokenNutricionista.Token,

            tokenPaciente.Token
        );
    }

    // ==========================================
    // CREAR USUARIOS DE PRUEBA
    // ==========================================

    private static async Task CrearUsuarioAsync(
        UserManager<UsuarioAplicacion> manager,

        UsuarioAplicacion usuario,

        string rol
    )
    {
        var creado =
            await manager.CreateAsync(
                usuario,

                Password
            );

        Assert.True(
            creado.Succeeded,

            string.Join(
                " | ",

                creado.Errors.Select(
                    e => e.Description
                )
            )
        );

        var asignado =
            await manager.AddToRoleAsync(
                usuario,

                rol
            );

        Assert.True(
            asignado.Succeeded,

            string.Join(
                " | ",

                asignado.Errors.Select(
                    e => e.Description
                )
            )
        );
    }

    // ==========================================
    // PROVEEDOR QUE NO DEBE INVOCARSE
    // ==========================================

    private sealed class ProveedorNoPermitido
        : IProveedorIA
    {
        public Task<ResultadoProveedorIA> GenerarAsync(
            SolicitudProveedorIA solicitud,

            CancellationToken cancellationToken = default
        )
        {
            throw new InvalidOperationException(
                "El proveedor de IA no debía "
                + "invocarse en esta prueba."
            );
        }
    }

    private sealed record Escenario(
        int PacienteId,

        int PacienteAjenoId,

        string TokenNutricionista,

        string TokenPaciente
    );
}