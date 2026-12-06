using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using NutriApi.Services.Auth;
using NutriApp.Data;
using Xunit;

namespace NutriApi.Tests.Integracion.Auth;

[Trait("Categoria", "Integracion")]
public class TokenServiceTests
{
    private const string Issuer = "THRESH.Tests";

    private const string Audience = "THRESH.Tests.Client";

    private static readonly string ClavePrueba =
        Convert.ToBase64String(
            Enumerable.Range(1, 64)
                .Select(i => (byte)i)
                .ToArray()
        );

    // ==========================================
    // GENERACION DE TOKEN Y CLAIMS
    // ==========================================

    [Theory]
    [InlineData("Nutricionista")]
    [InlineData("Paciente")]
    public async Task GenerarTokenAsync_UsuarioValido_GeneraJwtFirmado(
        string rol)
    {
        await EjecutarConUsuarioAsync(rol, async (manager, usuario) =>
        {
            var configuracion = CrearConfiguracion();

            var service = new TokenService(
                configuracion,
                manager
            );

            var antes = DateTime.UtcNow;

            var resultado = await service.GenerarTokenAsync(usuario);

            var despues = DateTime.UtcNow;

            Assert.False(
                string.IsNullOrWhiteSpace(resultado.Token)
            );

            Assert.InRange(
                resultado.ExpiraEn,
                antes.AddMinutes(120),
                despues.AddMinutes(120)
            );

            Assert.Equal(
                DateTimeKind.Utc,
                resultado.ExpiraEn.Kind
            );

            var handler = new JwtSecurityTokenHandler();

            var jwt = handler.ReadJwtToken(resultado.Token);

            Assert.Equal(Issuer, jwt.Issuer);

            Assert.Equal(
                Audience,
                Assert.Single(jwt.Audiences)
            );

            Assert.Equal(
                SecurityAlgorithms.HmacSha256,
                jwt.Header.Alg
            );

            Assert.Equal(
                new DateTimeOffset(resultado.ExpiraEn)
                    .ToUnixTimeSeconds(),
                new DateTimeOffset(jwt.ValidTo)
                    .ToUnixTimeSeconds()
            );

            var principal = handler.ValidateToken(
                resultado.Token,
                CrearParametrosValidacion(),
                out var tokenValidado
            );

            Assert.IsType<JwtSecurityToken>(tokenValidado);

            Assert.True(principal.Identity!.IsAuthenticated);

            Assert.Equal(
                usuario.Id.ToString(),
                principal.FindFirst(ClaimTypes.NameIdentifier)?.Value
            );

            Assert.Equal(
                usuario.Email,
                principal.FindFirst(ClaimTypes.Email)?.Value
            );

            Assert.Equal(
                "Usuario Prueba",
                principal.FindFirst(ClaimTypes.Name)?.Value
            );

            Assert.Equal(
                usuario.SecurityStamp,
                principal.FindFirst("security_stamp")?.Value
            );

            Assert.True(principal.IsInRole(rol));

            Assert.False(
                principal.IsInRole(
                    rol == "Nutricionista"
                        ? "Paciente"
                        : "Nutricionista"
                )
            );

            var jti = Assert.Single(
                jwt.Claims.Where(c =>
                    c.Type == JwtRegisteredClaimNames.Jti
                )
            );

            Assert.True(Guid.TryParse(jti.Value, out _));

            Assert.DoesNotContain(jwt.Claims, c =>
                c.Type.Contains(
                    "password",
                    StringComparison.OrdinalIgnoreCase
                )
            );
        });
    }

    // ==========================================
    // EXPIRACION PREDETERMINADA
    // ==========================================

    [Fact]
    public async Task GenerarTokenAsync_SinExpiracionConfigurada_Utiliza60Minutos()
    {
        await EjecutarConUsuarioAsync(
            "Nutricionista",
            async (manager, usuario) =>
            {
                var configuracion = CrearConfiguracion(
                    expiracionMinutos: null
                );

                var service = new TokenService(
                    configuracion,
                    manager
                );

                var antes = DateTime.UtcNow;

                var resultado =
                    await service.GenerarTokenAsync(usuario);

                var despues = DateTime.UtcNow;

                Assert.InRange(
                    resultado.ExpiraEn,
                    antes.AddMinutes(60),
                    despues.AddMinutes(60)
                );
            }
        );
    }

    // ==========================================
    // IDENTIFICADOR UNICO DEL TOKEN
    // ==========================================

    [Fact]
    public async Task GenerarTokenAsync_MismoUsuario_GeneraJtiDiferentes()
    {
        await EjecutarConUsuarioAsync(
            "Nutricionista",
            async (manager, usuario) =>
            {
                var service = new TokenService(
                    CrearConfiguracion(),
                    manager
                );

                var primero =
                    await service.GenerarTokenAsync(usuario);

                var segundo =
                    await service.GenerarTokenAsync(usuario);

                var handler = new JwtSecurityTokenHandler();

                var jwt1 = handler.ReadJwtToken(primero.Token);
                var jwt2 = handler.ReadJwtToken(segundo.Token);

                Assert.NotEqual(primero.Token, segundo.Token);

                Assert.True(Guid.TryParse(jwt1.Id, out _));
                Assert.True(Guid.TryParse(jwt2.Id, out _));

                Assert.NotEqual(jwt1.Id, jwt2.Id);
            }
        );
    }

    // ==========================================
    // VALIDACION CRIPTOGRAFICA
    // ==========================================

    [Theory]
    [InlineData("FirmaIncorrecta")]
    [InlineData("IssuerIncorrecto")]
    [InlineData("AudienceIncorrecta")]
    [InlineData("Expirado")]
    [InlineData("FirmaManipulada")]
    [InlineData("AlgoritmoNoPermitido")]
    public async Task ValidarToken_TokenInvalido_RechazaAutenticacion(
        string escenario)
    {
        await EjecutarConUsuarioAsync(
            "Nutricionista",
            async (manager, usuario) =>
            {
                var configuracion = CrearConfiguracion();

                switch (escenario)
                {
                    case "FirmaIncorrecta":
                        configuracion["Jwt:Key"] =
                            Convert.ToBase64String(
                                Enumerable.Repeat((byte)99, 64)
                                    .ToArray()
                            );
                        break;

                    case "IssuerIncorrecto":
                        configuracion["Jwt:Issuer"] =
                            "OtroServidor";
                        break;

                    case "AudienceIncorrecta":
                        configuracion["Jwt:Audience"] =
                            "OtroCliente";
                        break;

                    case "Expirado":
                        configuracion["Jwt:ExpirationMinutes"] =
                            "-5";
                        break;
                }

                var service = new TokenService(
                    configuracion,
                    manager
                );

                var resultado =
                    await service.GenerarTokenAsync(usuario);

                var token = resultado.Token;

                var handler = new JwtSecurityTokenHandler();

                if (escenario == "FirmaManipulada")
                {
                    var partes = token.Split('.');

                    var firma = partes[2];

                    var primerCaracter =
                        firma[0] == 'A' ? 'B' : 'A';

                    partes[2] =
                        primerCaracter + firma.Substring(1);

                    token = string.Join(".", partes);
                }

                if (escenario == "AlgoritmoNoPermitido")
                {
                    var jwt = handler.ReadJwtToken(token);

                    var credenciales = new SigningCredentials(
                        new SymmetricSecurityKey(
                            Convert.FromBase64String(ClavePrueba)
                        ),
                        SecurityAlgorithms.HmacSha384
                    );

                    var tokenAlternativo = new JwtSecurityToken(
                        issuer: Issuer,
                        audience: Audience,
                        claims: jwt.Claims.Where(c =>
                            c.Type != JwtRegisteredClaimNames.Exp
                            && c.Type != JwtRegisteredClaimNames.Iss
                            && c.Type != JwtRegisteredClaimNames.Aud
                        ),
                        expires: resultado.ExpiraEn,
                        signingCredentials: credenciales
                    );

                    token = handler.WriteToken(tokenAlternativo);
                }

                await Assert.ThrowsAnyAsync<SecurityTokenException>(
                    () =>
                    {
                        handler.ValidateToken(
                            token,
                            CrearParametrosValidacion(),
                            out _
                        );

                        return Task.CompletedTask;
                    }
                );
            }
        );
    }

    // ==========================================
    // CONFIGURACION INCOMPLETA
    // ==========================================

    [Theory]
    [InlineData("Jwt:Key", "No se encontró Jwt:Key.")]
    [InlineData("Jwt:Issuer", "No se encontró Jwt:Issuer.")]
    [InlineData("Jwt:Audience", "No se encontró Jwt:Audience.")]
    public async Task GenerarTokenAsync_ConfiguracionIncompleta_LanzaExcepcion(
        string propiedad,
        string mensajeEsperado)
    {
        await EjecutarConUsuarioAsync(
            "Nutricionista",
            async (manager, usuario) =>
            {
                var configuracion = CrearConfiguracion();

                configuracion[propiedad] = null;

                var service = new TokenService(
                    configuracion,
                    manager
                );

                var excepcion = await Assert
                    .ThrowsAsync<InvalidOperationException>(
                        () => service.GenerarTokenAsync(usuario)
                    );

                Assert.Equal(
                    mensajeEsperado,
                    excepcion.Message
                );
            }
        );
    }

    // ==========================================
    // CLAVE BASE64 INVALIDA
    // ==========================================

    [Fact]
    public async Task GenerarTokenAsync_ClaveBase64Invalida_LanzaExcepcion()
    {
        await EjecutarConUsuarioAsync(
            "Nutricionista",
            async (manager, usuario) =>
            {
                var configuracion = CrearConfiguracion();

                configuracion["Jwt:Key"] = "!!!clave-invalida!!!";

                var service = new TokenService(
                    configuracion,
                    manager
                );

                await Assert.ThrowsAsync<FormatException>(
                    () => service.GenerarTokenAsync(usuario)
                );
            }
        );
    }

    // ==========================================
    // SECURITY STAMP INVALIDO
    // ==========================================

    [Fact]
    public async Task GenerarTokenAsync_SecurityStampInvalido_RechazaGeneracion()
    {
        await EjecutarConUsuarioAsync(
            "Nutricionista",
            async (manager, usuario) =>
            {
                usuario.SecurityStamp = "   ";

                var service = new TokenService(
                    CrearConfiguracion(),
                    manager
                );

                var excepcion = await Assert
                    .ThrowsAsync<InvalidOperationException>(
                        () => service.GenerarTokenAsync(usuario)
                    );

                Assert.Equal(
                    "El usuario no posee un SecurityStamp válido.",
                    excepcion.Message
                );
            }
        );
    }

    // ==========================================
    // CONFIGURACION JWT DE PRUEBA
    // ==========================================

    private static IConfiguration CrearConfiguracion(
        int? expiracionMinutos = 120)
    {
        var valores = new Dictionary<string, string?>
        {
            ["Jwt:Key"] = ClavePrueba,
            ["Jwt:Issuer"] = Issuer,
            ["Jwt:Audience"] = Audience,
            ["Jwt:ExpirationMinutes"] =
                expiracionMinutos?.ToString()
        };

        return new ConfigurationBuilder()
            .AddInMemoryCollection(valores)
            .Build();
    }

    // ==========================================
    // PARAMETROS DE VALIDACION
    // ==========================================

    private static TokenValidationParameters
        CrearParametrosValidacion()
    {
        return new TokenValidationParameters
        {
            ValidateIssuer = true,

            ValidateAudience = true,

            ValidateLifetime = true,

            ValidateIssuerSigningKey = true,

            RequireSignedTokens = true,

            RequireExpirationTime = true,

            ValidIssuer = Issuer,

            ValidAudience = Audience,

            IssuerSigningKey = new SymmetricSecurityKey(
                Convert.FromBase64String(ClavePrueba)
            ),

            ValidAlgorithms = new[]
            {
                SecurityAlgorithms.HmacSha256
            },

            ClockSkew = TimeSpan.Zero
        };
    }

    // ==========================================
    // INFRAESTRUCTURA IDENTITY
    // ==========================================

    private static async Task EjecutarConUsuarioAsync(
        string rol,
        Func<
            UserManager<UsuarioAplicacion>,
            UsuarioAplicacion,
            Task
        > prueba)
    {
        var servicios = new ServiceCollection();

        servicios.AddLogging();

        servicios.AddDbContext<NutriAppDbContext>(
            options => options.UseInMemoryDatabase(
                $"thresh_auth_test_{Guid.NewGuid():N}"
            )
        );

        servicios.AddIdentityCore<UsuarioAplicacion>()
            .AddRoles<IdentityRole<int>>()
            .AddEntityFrameworkStores<NutriAppDbContext>();

        await using var proveedor =
            servicios.BuildServiceProvider();

        await using var scope =
            proveedor.CreateAsyncScope();

        var context = scope.ServiceProvider
            .GetRequiredService<NutriAppDbContext>();

        await context.Database.EnsureCreatedAsync();

        var userManager = scope.ServiceProvider
            .GetRequiredService<UserManager<UsuarioAplicacion>>();

        var roleManager = scope.ServiceProvider
            .GetRequiredService<RoleManager<IdentityRole<int>>>();

        var resultadoRol = await roleManager.CreateAsync(
            new IdentityRole<int>(rol)
        );

        VerificarIdentity(resultadoRol);

        var usuario = new UsuarioAplicacion
        {
            Nombre = "Usuario",
            Apellido = "Prueba",

            UserName = "usuario@test.local",
            Email = "usuario@test.local",

            Activo = true
        };

        var resultadoUsuario =
            await userManager.CreateAsync(
                usuario,
                "Prueba123!"
            );

        VerificarIdentity(resultadoUsuario);

        var resultadoAsignacion =
            await userManager.AddToRoleAsync(
                usuario,
                rol
            );

        VerificarIdentity(resultadoAsignacion);

        Assert.False(
            string.IsNullOrWhiteSpace(usuario.SecurityStamp)
        );

        try
        {
            await prueba(userManager, usuario);
        }
        finally
        {
            await context.Database.EnsureDeletedAsync();
        }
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
}