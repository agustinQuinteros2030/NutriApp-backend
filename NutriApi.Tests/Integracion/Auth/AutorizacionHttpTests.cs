using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Tokens;
using NutriApi.Services.Auth;
using NutriApi.Tests.Infraestructura;
using NutriApp.Data;
using NutriApp.Enums;
using NutriApp.Models.Dietas;
using NutriApp.Models.Pagos;
using NutriApp.Models.Usuarios;
using Xunit;

namespace NutriApi.Tests.Integracion.Auth;

[Trait("Categoria", "Integracion")]
public partial class AutorizacionHttpTests
{
    private const string Password = "Prueba123";

    // ==========================================
    // SOLICITUDES SIN AUTENTICACION
    // ==========================================

    [Theory]
    [InlineData("/api/auth/me")]
    [InlineData("/api/pacientes")]
    [InlineData("/api/paciente/mi-plan")]
    [InlineData("/api/paciente/cobros/estado")]
    [InlineData("/api/pacientes/1/dietas/1/editor")]
    public async Task EndpointProtegido_SinToken_Retorna401(
        string ruta)
    {
        await using var factory = new ApiPruebasFactory();

        using var client = CrearCliente(factory);

        using var respuesta = await client.GetAsync(ruta);

        Assert.Equal(
            HttpStatusCode.Unauthorized,
            respuesta.StatusCode
        );
    }

    // ==========================================
    // AUTORIZACION POR ROLES
    // ==========================================

    [Theory]
    [InlineData("Paciente", "/api/pacientes")]
    [InlineData("Nutricionista", "/api/paciente/mi-plan")]
    [InlineData("Nutricionista", "/api/paciente/cobros/estado")]
    [InlineData("Paciente", "/api/pacientes/1/dietas/1/editor")]
    public async Task EndpointProtegido_RolIncorrecto_Retorna403(
        string rol,
        string ruta)
    {
        await using var factory = new ApiPruebasFactory();

        var e = await CrearEscenarioAsync(factory);

        var token = rol == Roles.Paciente
            ? e.TokenPaciente
            : e.TokenNutricionista;

        using var client = CrearCliente(factory, token);

        using var respuesta = await client.GetAsync(ruta);

        Assert.Equal(
            HttpStatusCode.Forbidden,
            respuesta.StatusCode
        );
    }

    // ==========================================
    // USUARIO ACTUAL
    // ==========================================

    [Theory]
    [InlineData("Nutricionista")]
    [InlineData("Paciente")]
    public async Task Me_TokenValido_RetornaUsuarioAutenticado(
        string rol)
    {
        await using var factory = new ApiPruebasFactory();

        var e = await CrearEscenarioAsync(factory);

        bool esPaciente = rol == Roles.Paciente;

        var token = esPaciente
            ? e.TokenPaciente
            : e.TokenNutricionista;

        var idEsperado = esPaciente
            ? e.PacienteId
            : e.NutricionistaId;

        using var client = CrearCliente(factory, token);

        using var respuesta = await client.GetAsync(
            "/api/auth/me"
        );

        Assert.Equal(
            HttpStatusCode.OK,
            respuesta.StatusCode
        );

        var json = await LeerJsonAsync(respuesta);

        Assert.Equal(
            idEsperado.ToString(),
            json.GetProperty("usuarioId").GetString()
        );

        Assert.Equal(
            rol,
            json.GetProperty("rol").GetString()
        );

        Assert.True(
            respuesta.Headers.CacheControl?.NoStore == true
        );
    }

    // ==========================================
    // VALIDACION REAL DE JWT
    // ==========================================

    [Theory]
    [InlineData("FirmaIncorrecta")]
    [InlineData("IssuerIncorrecto")]
    [InlineData("AudienceIncorrecta")]
    [InlineData("Expirado")]
    [InlineData("SinSecurityStamp")]
    [InlineData("SecurityStampIncorrecto")]
    [InlineData("UsuarioIdInvalido")]
    [InlineData("UsuarioInexistente")]
    [InlineData("TokenMalformado")]
    [InlineData("IdDuplicado")]
    [InlineData("StampDuplicado")]
    [InlineData("RolDuplicado")]
    public async Task Me_TokenInvalido_Retorna401(
        string escenario)
    {
        await using var factory = new ApiPruebasFactory();

        var e = await CrearEscenarioAsync(factory);

        var token = CrearTokenAlterado(
            factory,
            e,
            escenario
        );

        using var client = CrearCliente(factory, token);

        using var respuesta = await client.GetAsync(
            "/api/auth/me"
        );

        Assert.Equal(
            HttpStatusCode.Unauthorized,
            respuesta.StatusCode
        );
    }

    // ==========================================
    // AISLAMIENTO DE DIETAS
    // ==========================================

    [Theory]
    [InlineData("Propia", 200, "")]
    [InlineData("Ajena", 404, "")]
    [InlineData("PacienteIncorrecto", 404, "")]
    [InlineData("DietaInexistente", 404, "")]
    [InlineData("Propia", 200, "/editor")]
    [InlineData("Ajena", 404, "/editor")]
    [InlineData("PacienteIncorrecto", 404, "/editor")]
    [InlineData("DietaInexistente", 404, "/editor")]
    public async Task ObtenerDieta_ValidaPertenencia(
        string escenario,
        int codigoEsperado,
        string sufijo)
    {
        await using var factory = new ApiPruebasFactory();

        var e = await CrearEscenarioAsync(factory);

        using var client = CrearCliente(
            factory,
            e.TokenNutricionista
        );

        int pacienteId = e.PacienteId;
        int dietaId = e.DietaId;

        switch (escenario)
        {
            case "Propia":
                break;

            case "Ajena":
                pacienteId = e.PacienteAjenoId;
                dietaId = e.DietaAjenaId;
                break;

            case "PacienteIncorrecto":
                pacienteId = e.OtroPacientePropioId;
                break;

            case "DietaInexistente":
                dietaId = int.MaxValue;
                break;

            default:
                throw new ArgumentException(nameof(escenario));
        }

        var ruta = $"/api/pacientes/{pacienteId}/dietas/{dietaId}{sufijo}";
        using var respuesta = await client.GetAsync(ruta);

        Assert.Equal(
            (HttpStatusCode)codigoEsperado,
            respuesta.StatusCode
        );

        if (codigoEsperado == 200)
        {
            var json = await LeerJsonAsync(respuesta);

            if (sufijo == "/editor")
            {
                Assert.Equal("Simple", json.GetProperty("modo").GetString());
                Assert.True(json.GetProperty("editable").GetBoolean());
                Assert.Equal(0, json.GetProperty("comidas").GetArrayLength());
                Assert.True(respuesta.Headers.CacheControl?.NoStore == true);
                Assert.NotNull(respuesta.Headers.ETag);
                using var repetida = await client.GetAsync(ruta);
                Assert.Equal(respuesta.Headers.ETag, repetida.Headers.ETag);
                json = json.GetProperty("dieta");
            }

            Assert.Equal(
                e.DietaId,
                json.GetProperty("id").GetInt32()
            );

            Assert.Equal(
                e.PacienteId,
                json.GetProperty("pacienteId").GetInt32()
            );
        }
        else
        {
            Assert.Null(respuesta.Headers.ETag);
            var contenido =
                await respuesta.Content.ReadAsStringAsync();

            Assert.DoesNotContain(
                "Dieta privada de otro paciente",
                contenido
            );
        }
    }

    // ==========================================
    // AISLAMIENTO DEL PLAN DEL PACIENTE
    // ==========================================

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MiPlan_ManipulacionDePacienteId_IgnoraParametro(
        bool mismoNutricionista)
    {
        await using var factory = new ApiPruebasFactory();

        var e = await CrearEscenarioAsync(factory);

        using var client = CrearCliente(
            factory,
            e.TokenPaciente
        );

        int pacienteSolicitado = mismoNutricionista
            ? e.OtroPacientePropioId
            : e.PacienteAjenoId;

        using var respuesta = await client.GetAsync(
            $"/api/paciente/mi-plan?pacienteId={pacienteSolicitado}"
        );

        Assert.Equal(
            HttpStatusCode.OK,
            respuesta.StatusCode
        );

        var json = await LeerJsonAsync(respuesta);

        Assert.Equal(
            e.DietaId,
            json.GetProperty("id").GetInt32()
        );

        Assert.Equal(
            "Mi dieta activa",
            json.GetProperty("nombre").GetString()
        );
    }

    // ==========================================
    // AISLAMIENTO FINANCIERO DEL PACIENTE
    // ==========================================

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Cobros_ManipulacionDePacienteId_NoExponeDeudaAjena(
        bool mismoNutricionista)
    {
        await using var factory = new ApiPruebasFactory();

        var e = await CrearEscenarioAsync(factory);

        using var client = CrearCliente(
            factory,
            e.TokenPaciente
        );

        int pacienteSolicitado = mismoNutricionista
            ? e.OtroPacientePropioId
            : e.PacienteAjenoId;

        using var respuesta = await client.GetAsync(
            "/api/paciente/cobros/estado"
            + $"?pacienteId={pacienteSolicitado}"
        );

        Assert.Equal(
            HttpStatusCode.OK,
            respuesta.StatusCode
        );

        var json = await LeerJsonAsync(respuesta);

        Assert.True(
            json.GetProperty("mostrarAviso").GetBoolean()
        );

        Assert.Equal(
            "Vencida",
            json.GetProperty("tipoAviso").GetString()
        );

        Assert.Equal(
            10000m,
            json.GetProperty("saldoPendiente").GetDecimal()
        );

        Assert.Equal(
            10000m,
            json.GetProperty("saldoVencido").GetDecimal()
        );

        Assert.Equal(
            1,
            json.GetProperty("cantidadCuotasVencidas")
                .GetInt32()
        );
    }

    // ==========================================
    // REVOCACION DE SESIONES
    // ==========================================

    [Theory]
    [InlineData("SinRol")]
    [InlineData("CambioRol")]
    [InlineData("RolAdicional")]
    public async Task SesionExistente_ExigeUnicoRolVigente(string cambio)
    {
        await using var factory = new ApiPruebasFactory();
        var e = await CrearEscenarioAsync(factory);
        using var paciente = CrearCliente(factory, e.TokenPaciente);
        using var profesional = CrearCliente(factory, e.TokenNutricionista);
        const string ruta = "/api/auth/me";
        using var inicial = await paciente.GetAsync(ruta);
        Assert.Equal(HttpStatusCode.OK, inicial.StatusCode);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var manager = scope.ServiceProvider.GetRequiredService<UserManager<UsuarioAplicacion>>();
            var usuario = await manager.FindByIdAsync(e.PacienteId.ToString());
            Assert.NotNull(usuario);
            if (cambio != "RolAdicional")
                VerificarIdentity(await manager.RemoveFromRoleAsync(usuario, Roles.Paciente));
            if (cambio != "SinRol")
                VerificarIdentity(await manager.AddToRoleAsync(usuario, Roles.Nutricionista));
            Assert.Equal(e.SecurityStamp, usuario.SecurityStamp);
        }

        using var anterior = await paciente.GetAsync(ruta);
        Assert.Equal(HttpStatusCode.Unauthorized, anterior.StatusCode);
        using var independiente = await profesional.GetAsync(ruta);
        Assert.Equal(HttpStatusCode.OK, independiente.StatusCode);
    }

    [Fact]
    public async Task SesionExistente_RestablecerPasswordRevocaTodasLasSesionesAnteriores()
    {
        await using var factory = new ApiPruebasFactory();
        var e = await CrearEscenarioAsync(factory);
        await using var scope = factory.Services.CreateAsyncScope();
        var manager = scope.ServiceProvider.GetRequiredService<UserManager<UsuarioAplicacion>>();
        var tokens = scope.ServiceProvider.GetRequiredService<ITokenService>();
        var usuario = await manager.FindByIdAsync(e.PacienteId.ToString());
        Assert.NotNull(usuario);
        using var primera = CrearCliente(factory, e.TokenPaciente);
        using var segunda = CrearCliente(factory, (await tokens.GenerarTokenAsync(usuario)).Token);
        const string ruta = "/api/auth/me";
        using var antes = await segunda.GetAsync(ruta);
        Assert.Equal(HttpStatusCode.OK, antes.StatusCode);

        var codigo = await manager.GeneratePasswordResetTokenAsync(usuario);
        VerificarIdentity(await manager.ResetPasswordAsync(usuario, codigo, "NuevaPrueba456!"));
        using var una = await primera.GetAsync(ruta);
        using var otra = await segunda.GetAsync(ruta);
        Assert.Equal(HttpStatusCode.Unauthorized, una.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, otra.StatusCode);
        using var nueva = CrearCliente(factory, (await tokens.GenerarTokenAsync(usuario)).Token);
        using var vigente = await nueva.GetAsync(ruta);
        Assert.Equal(HttpStatusCode.OK, vigente.StatusCode);
    }

    [Theory]
    [InlineData("SecurityStamp")]
    [InlineData("CuentaDesactivada")]
    public async Task SesionExistente_CuentaModificada_RevocaJwt(
        string escenario)
    {
        await using var factory = new ApiPruebasFactory();

        var e = await CrearEscenarioAsync(factory);

        using var client = CrearCliente(
            factory,
            e.TokenPaciente
        );

        // El token funciona antes de modificar la cuenta.

        using (var inicial = await client.GetAsync(
            "/api/auth/me"))
        {
            Assert.Equal(
                HttpStatusCode.OK,
                inicial.StatusCode
            );
        }

        string? tokenNuevo = null;

        await using (var scope =
            factory.Services.CreateAsyncScope())
        {
            var manager = scope.ServiceProvider
                .GetRequiredService<
                    UserManager<UsuarioAplicacion>
                >();

            var usuario = await manager.FindByIdAsync(
                e.PacienteId.ToString()
            );

            Assert.NotNull(usuario);

            if (escenario == "SecurityStamp")
            {
                VerificarIdentity(
                    await manager.UpdateSecurityStampAsync(
                        usuario!
                    )
                );

                var tokenService = scope.ServiceProvider
                    .GetRequiredService<ITokenService>();

                var resultado =
                    await tokenService.GenerarTokenAsync(
                        usuario!
                    );

                tokenNuevo = resultado.Token;
            }
            else
            {
                usuario!.Activo = false;

                VerificarIdentity(
                    await manager.UpdateAsync(usuario)
                );
            }
        }

        // El JWT anterior debe dejar de funcionar.

        using (var revocada = await client.GetAsync(
            "/api/auth/me"))
        {
            Assert.Equal(
                HttpStatusCode.Unauthorized,
                revocada.StatusCode
            );
        }

        using (var plan = await client.GetAsync(
            "/api/paciente/mi-plan"))
        {
            Assert.Equal(
                HttpStatusCode.Unauthorized,
                plan.StatusCode
            );
        }

        // Si solo cambio el stamp, un JWT nuevo es valido.

        if (tokenNuevo is not null)
        {
            using var nuevoCliente = CrearCliente(
                factory,
                tokenNuevo
            );

            using var respuesta = await nuevoCliente.GetAsync(
                "/api/auth/me"
            );

            Assert.Equal(
                HttpStatusCode.OK,
                respuesta.StatusCode
            );
        }
    }

    // ==========================================
    // LOGIN MEDIANTE HTTP
    // ==========================================

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Login_Credenciales_ValidaFlujoHttp(
        bool passwordCorrecta)
    {
        await using var factory = new ApiPruebasFactory();

        var e = await CrearEscenarioAsync(factory);

        using var client = CrearCliente(factory);

        using var respuesta = await client.PostAsJsonAsync(
            "/api/auth/login",
            new
            {
                email = "paciente@test.local",

                password = passwordCorrecta
                    ? Password
                    : "PasswordIncorrecta"
            }
        );

        if (!passwordCorrecta)
        {
            Assert.Equal(
                HttpStatusCode.Unauthorized,
                respuesta.StatusCode
            );

            var error = await LeerJsonAsync(respuesta);

            Assert.False(
                error.TryGetProperty("token", out _)
            );

            return;
        }

        Assert.Equal(
            HttpStatusCode.OK,
            respuesta.StatusCode
        );

        var json = await LeerJsonAsync(respuesta);

        var token = json.GetProperty("token").GetString();

        Assert.False(string.IsNullOrWhiteSpace(token));

        using var autenticado = CrearCliente(
            factory,
            token
        );

        using var me = await autenticado.GetAsync(
            "/api/auth/me"
        );

        Assert.Equal(HttpStatusCode.OK, me.StatusCode);

        var usuario = await LeerJsonAsync(me);

        Assert.Equal(
            e.PacienteId.ToString(),
            usuario.GetProperty("usuarioId").GetString()
        );

        Assert.Equal(
            Roles.Paciente,
            usuario.GetProperty("rol").GetString()
        );
    }

    // ==========================================
    // CLIENTE HTTP
    // ==========================================

    private static HttpClient CrearCliente(
        ApiPruebasFactory factory,
        string? token = null)
    {
        var client = factory.CreateClient(
            new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://localhost"),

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

    private static async Task<JsonElement> LeerJsonAsync(
        HttpResponseMessage respuesta)
    {
        var contenido =
            await respuesta.Content.ReadAsStringAsync();

        using var documento =
            JsonDocument.Parse(contenido);

        return documento.RootElement.Clone();
    }

    // ==========================================
    // TOKENS INVALIDOS DE PRUEBA
    // ==========================================

    private static string CrearTokenAlterado(
        ApiPruebasFactory factory,
        EscenarioPrueba e,
        string escenario)
    {
        if (escenario == "TokenMalformado")
        {
            return "token.invalido.prueba";
        }

        string usuarioId = e.PacienteId.ToString();

        string? stamp = e.SecurityStamp;

        string issuer = ApiPruebasFactory.Issuer;

        string audience = ApiPruebasFactory.Audience;

        string clave = factory.ClaveJwt;

        var expiracion = DateTime.UtcNow.AddHours(2);

        switch (escenario)
        {
            case "FirmaIncorrecta":
                clave = Convert.ToBase64String(
                    Enumerable.Repeat((byte)99, 64)
                        .ToArray()
                );
                break;

            case "IssuerIncorrecto":
                issuer = "OtroServidor";
                break;

            case "AudienceIncorrecta":
                audience = "OtroCliente";
                break;

            case "Expirado":
                expiracion = DateTime.UtcNow.AddMinutes(-5);
                break;

            case "SinSecurityStamp":
                stamp = null;
                break;

            case "SecurityStampIncorrecto":
                stamp = Guid.NewGuid().ToString();
                break;

            case "UsuarioIdInvalido":
                usuarioId = "usuario-invalido";
                break;

            case "UsuarioInexistente":
                usuarioId = int.MaxValue.ToString();
                break;

            case "IdDuplicado":
            case "StampDuplicado":
            case "RolDuplicado":
                break;

            default:
                throw new ArgumentException(nameof(escenario));
        }

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, usuarioId),

            new(ClaimTypes.Role, Roles.Paciente),

            new(ClaimTypes.Email, "paciente@test.local"),

            new(
                JwtRegisteredClaimNames.Jti,
                Guid.NewGuid().ToString()
            )
        };

        if (stamp is not null)
        {
            claims.Add(
                new Claim("security_stamp", stamp)
            );
        }

        if (escenario == "IdDuplicado") claims.Add(new Claim(ClaimTypes.NameIdentifier, usuarioId));
        if (escenario == "StampDuplicado") claims.Add(new Claim("security_stamp", e.SecurityStamp));
        if (escenario == "RolDuplicado") claims.Add(new Claim(ClaimTypes.Role, Roles.Paciente));

        var credenciales = new SigningCredentials(
            new SymmetricSecurityKey(
                Convert.FromBase64String(clave)
            ),
            SecurityAlgorithms.HmacSha256
        );

        var jwt = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            expires: expiracion,
            signingCredentials: credenciales
        );

        return new JwtSecurityTokenHandler()
            .WriteToken(jwt);
    }

    // ==========================================
    // DATOS DE PRUEBA
    // ==========================================

    private static async Task<EscenarioPrueba>
        CrearEscenarioAsync(ApiPruebasFactory factory)
    {
        await using var scope =
            factory.Services.CreateAsyncScope();

        var context = scope.ServiceProvider
            .GetRequiredService<NutriAppDbContext>();

        var environment = scope.ServiceProvider
            .GetRequiredService<IHostEnvironment>();

        // Verificamos que las pruebas esten aisladas.

        Assert.True(context.Database.IsInMemory());

        Assert.Equal(
            "Testing",
            environment.EnvironmentName
        );

        var manager = scope.ServiceProvider
            .GetRequiredService<
                UserManager<UsuarioAplicacion>
            >();

        var tokenService = scope.ServiceProvider
            .GetRequiredService<ITokenService>();

        var nutricionista = new Nutricionista
        {
            Nombre = "Nutricionista A",
            Apellido = "Prueba",

            Email = "nutri.a@test.local",
            UserName = "nutri.a@test.local",

            Activo = true
        };

        var nutricionistaAjeno = new Nutricionista
        {
            Nombre = "Nutricionista B",
            Apellido = "Prueba",

            Email = "nutri.b@test.local",
            UserName = "nutri.b@test.local",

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
            Nombre = "Paciente principal",
            Apellido = "Prueba",

            Email = "paciente@test.local",
            UserName = "paciente@test.local",

            NutricionistaId = nutricionista.Id,

            Activo = true
        };

        var otroPacientePropio = new Paciente
        {
            Nombre = "Otro paciente propio",
            Apellido = "Prueba",

            Email = "paciente.propio@test.local",
            UserName = "paciente.propio@test.local",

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
            otroPacientePropio,
            Roles.Paciente
        );

        await CrearUsuarioAsync(
            manager,
            pacienteAjeno,
            Roles.Paciente
        );

        // ======================================
        // DIETAS
        // ======================================

        var dieta = new Dieta
        {
            PacienteId = paciente.Id,

            Nombre = "Mi dieta activa",

            Estado = EstadoDieta.Activa,

            Version = 1,

            FechaInicio = new DateOnly(2020, 1, 1)
        };

        var otraDieta = new Dieta
        {
            PacienteId = otroPacientePropio.Id,

            Nombre = "Dieta privada de otro paciente",

            Estado = EstadoDieta.Activa,

            Version = 1,

            FechaInicio = new DateOnly(2020, 1, 1)
        };

        var dietaAjena = new Dieta
        {
            PacienteId = pacienteAjeno.Id,

            Nombre = "Dieta privada de otro paciente",

            Estado = EstadoDieta.Activa,

            Version = 1,

            FechaInicio = new DateOnly(2020, 1, 1)
        };

        context.Dietas.AddRange(
            dieta,
            otraDieta,
            dietaAjena
        );

        // ======================================
        // CUOTAS
        // ======================================

        context.CuotasPacientes.AddRange(
            CrearCuota(paciente.Id, 10000m),

            CrearCuota(
                otroPacientePropio.Id,
                50000m
            ),

            CrearCuota(
                pacienteAjeno.Id,
                90000m
            )
        );

        await context.SaveChangesAsync();

        var tokenNutricionista =
            await tokenService.GenerarTokenAsync(
                nutricionista
            );

        var tokenPaciente =
            await tokenService.GenerarTokenAsync(
                paciente
            );

        return new EscenarioPrueba(
            nutricionista.Id,
            paciente.Id,
            otroPacientePropio.Id,
            pacienteAjeno.Id,

            dieta.Id,
            dietaAjena.Id,

            tokenNutricionista.Token,
            tokenPaciente.Token,

            paciente.SecurityStamp!
        );
    }

    private static CuotaPaciente CrearCuota(
        int pacienteId,
        decimal monto)
    {
        return new CuotaPaciente
        {
            PacienteId = pacienteId,

            Periodo = new DateOnly(2020, 1, 1),

            FechaVencimiento = new DateOnly(2020, 1, 10),

            Concepto = "Cuota de prueba",

            Monto = monto,

            Anulada = false
        };
    }

    private static async Task CrearUsuarioAsync(
        UserManager<UsuarioAplicacion> manager,
        UsuarioAplicacion usuario,
        string rol)
    {
        VerificarIdentity(
            await manager.CreateAsync(
                usuario,
                Password
            )
        );

        VerificarIdentity(
            await manager.AddToRoleAsync(
                usuario,
                rol
            )
        );
    }

    private static void VerificarIdentity(
        IdentityResult resultado)
    {
        Assert.True(
            resultado.Succeeded,
            string.Join(
                " | ",
                resultado.Errors.Select(e => e.Description)
            )
        );
    }

    private sealed record EscenarioPrueba(
        int NutricionistaId,
        int PacienteId,
        int OtroPacientePropioId,
        int PacienteAjenoId,
        int DietaId,
        int DietaAjenaId,
        string TokenNutricionista,
        string TokenPaciente,
        string SecurityStamp
    );
}
