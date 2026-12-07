
using System.IdentityModel.Tokens.Jwt;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NutriApi.Configuracion;
using NutriApi.DTOs.ActivacionCuenta;
using NutriApi.DTOs.RecuperacionPassword;
using NutriApi.Services.ActivacionCuenta;
using NutriApi.Services.Auth;
using NutriApi.Services.ConfirmacionEmail;
using NutriApi.Services.Email;
using NutriApi.Services.RecuperacionPassword;
using NutriApp.Data;
using NutriApp.Models.Usuarios;
using Xunit;

namespace NutriApi.Tests.Integracion.Auth;

[Trait("Categoria", "Integracion")]
public class SeguridadCuentaTests
{
    private const string PasswordOriginal = "Prueba123";
    private const string PasswordNueva = "Nueva4567";

    private const string PropositoActivacion =
        "THRESH.ActivacionCuenta.v1";

    private const string PropositoAutomatico =
        "THRESH.RecuperacionAutomatica.v1";

    private const string PropositoManual =
        "THRESH.RecuperacionManual.v1";

    // ==========================================
    // ACTIVACION EXITOSA
    // ==========================================

    [Fact]
    public async Task ActivarCuentaAsync_TokenDemasiadoLargo_RechazaActivacion()
    {
        await EjecutarAsync(async e =>
        {
            var token = new string('A', 4097);

            var dto = CrearActivacion(
                e.Paciente,
                token
            );

            var stampAnterior = e.Paciente.SecurityStamp;

            var resultado =
                await e.Activacion.ActivarCuentaAsync(dto);

            Assert.False(resultado.Exitoso);

            Assert.Equal(
                TipoErrorActivacionCuenta.TokenInvalido,
                resultado.TipoError
            );

            Assert.False(
                await e.Manager.HasPasswordAsync(
                    e.Paciente
                )
            );

            Assert.Equal(
                stampAnterior,
                e.Paciente.SecurityStamp
            );

        }, tienePassword: false);
    }


    [Fact]
    public async Task RestablecerAsync_TokenDemasiadoLargo_NoCambiaPassword()
    {
        await EjecutarAsync(async e =>
        {
            var token = new string('A', 4097);

            var dto = CrearRestablecimiento(
                e.Paciente,
                token
            );

            var stampAnterior = e.Paciente.SecurityStamp;

            var resultado =
                await e.Recuperacion.RestablecerAsync(dto);

            Assert.False(resultado.Exitoso);

            Assert.Equal(
                TipoErrorRecuperacionPassword.TokenInvalido,
                resultado.TipoError
            );

            Assert.True(
                await e.Manager.CheckPasswordAsync(
                    e.Paciente,
                    PasswordOriginal
                )
            );

            Assert.False(
                await e.Manager.CheckPasswordAsync(
                    e.Paciente,
                    PasswordNueva
                )
            );

            Assert.Equal(
                stampAnterior,
                e.Paciente.SecurityStamp
            );

        }, emailConfirmado: false);
    }


    [Fact]
    public async Task ActivarCuentaAsync_TokenValido_EstablecePassword()
    {
        await EjecutarAsync(async e =>
        {
            Assert.False(
                await e.Manager.HasPasswordAsync(e.Paciente)
            );

            var stampAnterior = e.Paciente.SecurityStamp;

            var generacion =
                await e.Activacion.GenerarActivacionAsync(
                    e.Nutricionista.Id,
                    e.Paciente.Id
                );

            Assert.True(generacion.Exitoso);
            Assert.NotNull(generacion.Datos);

            var token = ExtraerToken(
                generacion.Datos!.EnlaceActivacion
            );

            var dto = CrearActivacion(e.Paciente, token);

            var resultado =
                await e.Activacion.ActivarCuentaAsync(dto);

            Assert.True(resultado.Exitoso);
            Assert.True(resultado.Datos);

            Assert.True(
                await e.Manager.HasPasswordAsync(e.Paciente)
            );

            Assert.True(
                await e.Manager.CheckPasswordAsync(
                    e.Paciente,
                    PasswordNueva
                )
            );

            Assert.NotEqual(
                stampAnterior,
                e.Paciente.SecurityStamp
            );

            var estado =
                await e.Activacion.ObtenerEstadoAsync(
                    e.Nutricionista.Id,
                    e.Paciente.Id
                );

            Assert.True(estado.Exitoso);
            Assert.True(estado.Datos!.CuentaActivada);

            var reutilizacion =
                await e.Activacion.ActivarCuentaAsync(dto);

            Assert.False(reutilizacion.Exitoso);

            Assert.Equal(
                TipoErrorActivacionCuenta.TokenInvalido,
                reutilizacion.TipoError
            );

            Assert.Equal(0, e.Email.CantidadEnvios);

        }, tienePassword: false);
    }

    // ==========================================
    // ACTIVACION CON TOKEN INVALIDO
    // ==========================================

    [Theory]
    [InlineData("OtroUsuario")]
    [InlineData("OtroProposito")]
    [InlineData("TokenMalformado")]
    [InlineData("CuentaInactiva")]
    public async Task ActivarCuentaAsync_TokenNoAutorizado_RechazaActivacion(
        string escenario)
    {
        await EjecutarAsync(async e =>
        {
            var token = await GenerarTokenAsync(
                e,
                e.Paciente,
                TokenOptions.DefaultProvider,
                PropositoActivacion
            );

            switch (escenario)
            {
                case "OtroUsuario":
                    token = await GenerarTokenAsync(
                        e,
                        e.OtroPaciente,
                        TokenOptions.DefaultProvider,
                        PropositoActivacion
                    );
                    break;

                case "OtroProposito":
                    token = await GenerarTokenAsync(
                        e,
                        e.Paciente,
                        TokenOptions.DefaultProvider,
                        "PropositoDiferente"
                    );
                    break;

                case "TokenMalformado":
                    token = "!!!token-invalido!!!";
                    break;

                case "CuentaInactiva":
                    e.Paciente.Activo = false;

                    VerificarIdentity(
                        await e.Manager.UpdateAsync(e.Paciente)
                    );
                    break;

                default:
                    throw new ArgumentException(nameof(escenario));
            }

            var resultado =
                await e.Activacion.ActivarCuentaAsync(
                    CrearActivacion(e.Paciente, token)
                );

            Assert.False(resultado.Exitoso);
            Assert.False(resultado.Datos);

            Assert.Equal(
                TipoErrorActivacionCuenta.TokenInvalido,
                resultado.TipoError
            );

            Assert.False(
                await e.Manager.HasPasswordAsync(e.Paciente)
            );

        }, tienePassword: false);
    }

    // ==========================================
    // AISLAMIENTO DE ACTIVACION
    // ==========================================

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task GenerarActivacionAsync_PacienteNoAutorizado_RechazaSolicitud(
        bool pacienteExiste)
    {
        await EjecutarAsync(async e =>
        {
            int pacienteId = pacienteExiste
                ? e.OtroPaciente.Id
                : int.MaxValue;

            var resultado =
                await e.Activacion.GenerarActivacionAsync(
                    e.Nutricionista.Id,
                    pacienteId
                );

            Assert.False(resultado.Exitoso);
            Assert.Null(resultado.Datos);

            Assert.Equal(
                TipoErrorActivacionCuenta.NoEncontrado,
                resultado.TipoError
            );

            Assert.Equal(
                "Paciente no encontrado.",
                resultado.Error
            );

        }, tienePassword: false);
    }

    // ==========================================
    // RECUPERACION EXITOSA
    // ==========================================

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RestablecerAsync_TokenValido_CambiaPasswordYStamp(
        bool automatica)
    {
        await EjecutarAsync(async e =>
        {
            var stampAnterior = e.Paciente.SecurityStamp;

            var jwtAnterior =
                await e.TokenService.GenerarTokenAsync(e.Paciente);

            string token;

            if (automatica)
            {
                token = await GenerarTokenAsync(
                    e,
                    e.Paciente,
                    RecuperacionPasswordTokenProvider.NombreProveedor,
                    PropositoAutomatico
                );
            }
            else
            {
                var generacion =
                    await e.Recuperacion.GenerarParaPacienteAsync(
                        e.Nutricionista.Id,
                        e.Paciente.Id
                    );

                Assert.True(generacion.Exitoso);
                Assert.NotNull(generacion.Datos);

                token = ExtraerToken(
                    generacion.Datos!.EnlaceRecuperacion
                );
            }

            var dto = CrearRestablecimiento(
                e.Paciente,
                token
            );

            var resultado =
                await e.Recuperacion.RestablecerAsync(dto);

            Assert.True(resultado.Exitoso);
            Assert.True(resultado.Datos);

            Assert.False(
                await e.Manager.CheckPasswordAsync(
                    e.Paciente,
                    PasswordOriginal
                )
            );

            Assert.True(
                await e.Manager.CheckPasswordAsync(
                    e.Paciente,
                    PasswordNueva
                )
            );

            Assert.NotEqual(
                stampAnterior,
                e.Paciente.SecurityStamp
            );

            var stampPersistido = await e.Context.Users
                .AsNoTracking()
                .Where(u => u.Id == e.Paciente.Id)
                .Select(u => u.SecurityStamp)
                .SingleAsync();

            Assert.Equal(
                e.Paciente.SecurityStamp,
                stampPersistido
            );

            // El JWT anterior conserva el stamp antiguo.

            var handler = new JwtSecurityTokenHandler();

            var tokenAnterior =
                handler.ReadJwtToken(jwtAnterior.Token);

            var claimAnterior = tokenAnterior.Claims
                .Single(c => c.Type == "security_stamp")
                .Value;

            Assert.Equal(stampAnterior, claimAnterior);

            Assert.NotEqual(
                stampPersistido,
                claimAnterior
            );

            // Un JWT nuevo contiene el stamp actualizado.

            var jwtNuevo =
                await e.TokenService.GenerarTokenAsync(e.Paciente);

            var claimNuevo = handler
                .ReadJwtToken(jwtNuevo.Token)
                .Claims
                .Single(c => c.Type == "security_stamp")
                .Value;

            Assert.Equal(stampPersistido, claimNuevo);

            // No se puede reutilizar el enlace.

            var reutilizacion =
                await e.Recuperacion.RestablecerAsync(dto);

            Assert.False(reutilizacion.Exitoso);

            Assert.Equal(
                TipoErrorRecuperacionPassword.TokenInvalido,
                reutilizacion.TipoError
            );

        }, emailConfirmado: automatica);
    }

    // ==========================================
    // RECUPERACION NO AUTORIZADA
    // ==========================================

    [Theory]
    [InlineData("AutomaticoSinEmailConfirmado")]
    [InlineData("ManualParaNutricionista")]
    [InlineData("TokenDeOtroUsuario")]
    [InlineData("TokenDeActivacion")]
    [InlineData("TokenMalformado")]
    public async Task RestablecerAsync_TokenInvalido_NoCambiaPassword(
        string escenario)
    {
        await EjecutarAsync(async e =>
        {
            UsuarioAplicacion usuario = e.Paciente;

            string token;

            switch (escenario)
            {
                case "AutomaticoSinEmailConfirmado":
                    token = await GenerarTokenAsync(
                        e,
                        usuario,
                        RecuperacionPasswordTokenProvider.NombreProveedor,
                        PropositoAutomatico
                    );
                    break;

                case "ManualParaNutricionista":
                    usuario = e.Nutricionista;

                    token = await GenerarTokenAsync(
                        e,
                        usuario,
                        RecuperacionPasswordTokenProvider.NombreProveedor,
                        PropositoManual
                    );
                    break;

                case "TokenDeOtroUsuario":
                    token = await GenerarTokenAsync(
                        e,
                        e.OtroPaciente,
                        RecuperacionPasswordTokenProvider.NombreProveedor,
                        PropositoManual
                    );
                    break;

                case "TokenDeActivacion":
                    token = await GenerarTokenAsync(
                        e,
                        usuario,
                        TokenOptions.DefaultProvider,
                        PropositoActivacion
                    );
                    break;

                case "TokenMalformado":
                    token = "!!!token-invalido!!!";
                    break;

                default:
                    throw new ArgumentException(nameof(escenario));
            }

            var stampAnterior = usuario.SecurityStamp;

            var resultado =
                await e.Recuperacion.RestablecerAsync(
                    CrearRestablecimiento(usuario, token)
                );

            Assert.False(resultado.Exitoso);
            Assert.False(resultado.Datos);

            Assert.Equal(
                TipoErrorRecuperacionPassword.TokenInvalido,
                resultado.TipoError
            );

            Assert.True(
                await e.Manager.CheckPasswordAsync(
                    usuario,
                    PasswordOriginal
                )
            );

            Assert.False(
                await e.Manager.CheckPasswordAsync(
                    usuario,
                    PasswordNueva
                )
            );

            Assert.Equal(
                stampAnterior,
                usuario.SecurityStamp
            );

        }, emailConfirmado: false);
    }

    // ==========================================
    // POLITICA DE PASSWORD
    // ==========================================

    [Fact]
    public async Task RestablecerAsync_PasswordDebil_RechazaCambio()
    {
        await EjecutarAsync(async e =>
        {
            var stampAnterior = e.Paciente.SecurityStamp;

            var token = await GenerarTokenAsync(
                e,
                e.Paciente,
                RecuperacionPasswordTokenProvider.NombreProveedor,
                PropositoManual
            );

            var dto = CrearRestablecimiento(
                e.Paciente,
                token
            );

            dto.Password = "abc";
            dto.ConfirmarPassword = "abc";

            var resultado =
                await e.Recuperacion.RestablecerAsync(dto);

            Assert.False(resultado.Exitoso);

            Assert.Equal(
                TipoErrorRecuperacionPassword.Validacion,
                resultado.TipoError
            );

            Assert.False(
                string.IsNullOrWhiteSpace(resultado.Error)
            );

            Assert.True(
                await e.Manager.CheckPasswordAsync(
                    e.Paciente,
                    PasswordOriginal
                )
            );

            Assert.Equal(
                stampAnterior,
                e.Paciente.SecurityStamp
            );
        });
    }

    // ==========================================
    // AISLAMIENTO DE RECUPERACION
    // ==========================================

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task GenerarParaPacienteAsync_PacienteNoAutorizado_RechazaSolicitud(
        bool pacienteExiste)
    {
        await EjecutarAsync(async e =>
        {
            int pacienteId = pacienteExiste
                ? e.OtroPaciente.Id
                : int.MaxValue;

            var resultado =
                await e.Recuperacion.GenerarParaPacienteAsync(
                    e.Nutricionista.Id,
                    pacienteId
                );

            Assert.False(resultado.Exitoso);
            Assert.Null(resultado.Datos);

            Assert.Equal(
                TipoErrorRecuperacionPassword.NoEncontrado,
                resultado.TipoError
            );

            Assert.Equal(
                "Paciente no encontrado.",
                resultado.Error
            );
        });
    }

    // ==========================================
    // ENVIO AUTOMATICO DE RECUPERACION
    // ==========================================

    [Theory]
    [InlineData(true, true, true, 1)]
    [InlineData(false, true, true, 0)]
    [InlineData(true, false, true, 0)]
    [InlineData(true, true, false, 0)]
    public async Task ProcesarSolicitudEmailAsync_ValidaEstadoCuenta(
        bool emailConfirmado,
        bool activo,
        bool tienePassword,
        int enviosEsperados)
    {
        await EjecutarAsync(async e =>
        {
            e.Paciente.Activo = activo;

            VerificarIdentity(
                await e.Manager.UpdateAsync(e.Paciente)
            );

            await e.Recuperacion.ProcesarSolicitudEmailAsync(
                e.Paciente.Email!,
                CancellationToken.None
            );

            Assert.Equal(
                enviosEsperados,
                e.Email.CantidadEnvios
            );

            if (enviosEsperados == 1)
            {
                Assert.Equal(
                    e.Paciente.Email,
                    e.Email.UltimoDestinatario
                );

                Assert.Equal(
                    "Recuperá tu contraseña en THRESH",
                    e.Email.UltimoAsunto
                );
            }

        }, tienePassword, emailConfirmado);
    }

    // ==========================================
    // CONFIRMACION DE EMAIL
    // ==========================================

    [Fact]
    public async Task ConfirmarAsync_TokenValido_ConfirmaEmail()
    {
        await EjecutarAsync(async e =>
        {
            Assert.False(
                await e.Manager.IsEmailConfirmedAsync(e.Paciente)
            );

            var tokenIdentity =
                await e.Manager.GenerateEmailConfirmationTokenAsync(
                    e.Paciente
                );

            var token = CodificarToken(tokenIdentity);

            var resultado =
                await e.Confirmacion.ConfirmarAsync(
                    e.Paciente.Id,
                    token
                );

            Assert.Equal(
                ResultadoConfirmacionEmail.Confirmado,
                resultado
            );

            Assert.True(
                await e.Manager.IsEmailConfirmedAsync(e.Paciente)
            );

            var estado =
                await e.Confirmacion.ObtenerEstadoAsync(
                    e.Paciente.Id
                );

            Assert.NotNull(estado);
            Assert.True(estado!.EmailConfirmado);

            var reutilizacion =
                await e.Confirmacion.ConfirmarAsync(
                    e.Paciente.Id,
                    token
                );

            Assert.Equal(
                ResultadoConfirmacionEmail.YaConfirmado,
                reutilizacion
            );

        }, emailConfirmado: false);
    }

    [Fact]
    public async Task ConfirmarAsync_TokenDeOtroUsuario_NoConfirmaEmail()
    {
        await EjecutarAsync(async e =>
        {
            var tokenIdentity =
                await e.Manager.GenerateEmailConfirmationTokenAsync(
                    e.OtroPaciente
                );

            var resultado =
                await e.Confirmacion.ConfirmarAsync(
                    e.Paciente.Id,
                    CodificarToken(tokenIdentity)
                );

            Assert.Equal(
                ResultadoConfirmacionEmail.TokenInvalido,
                resultado
            );

            Assert.False(
                await e.Manager.IsEmailConfirmedAsync(e.Paciente)
            );

        }, emailConfirmado: false);
    }

    // ==========================================
    // METODOS AUXILIARES
    // ==========================================

    private static async Task<string> GenerarTokenAsync(
        EscenarioPrueba e,
        UsuarioAplicacion usuario,
        string proveedor,
        string proposito)
    {
        var token = await e.Manager.GenerateUserTokenAsync(
            usuario,
            proveedor,
            proposito
        );

        return CodificarToken(token);
    }

    private static string CodificarToken(string token)
    {
        return WebEncoders.Base64UrlEncode(
            Encoding.UTF8.GetBytes(token)
        );
    }

    private static string ExtraerToken(string enlace)
    {
        var uri = new Uri(enlace);

        Assert.Empty(uri.Query);

        Assert.False(
            string.IsNullOrWhiteSpace(uri.Fragment)
        );

        Assert.StartsWith("#", uri.Fragment);

        var parametros = QueryHelpers.ParseQuery(
            uri.Fragment[1..]
        );

        Assert.True(
            parametros.TryGetValue(
                "email",
                out var emails
            )
        );

        Assert.True(
            parametros.TryGetValue(
                "token",
                out var tokens
            )
        );

        Assert.Single(emails);
        Assert.Single(tokens);

        Assert.False(
            string.IsNullOrWhiteSpace(
                emails.ToString()
            )
        );

        var token = tokens.ToString();

        Assert.False(
            string.IsNullOrWhiteSpace(token)
        );

        Assert.InRange(
            token.Length,
            1,
            4096
        );

        return token;
    }

    private static ActivarCuentaDto CrearActivacion(
        UsuarioAplicacion usuario,
        string token)
    {
        return new ActivarCuentaDto
        {
            Email = usuario.Email!,
            Token = token,
            Password = PasswordNueva,
            ConfirmarPassword = PasswordNueva
        };
    }

    private static RestablecerPasswordDto CrearRestablecimiento(
        UsuarioAplicacion usuario,
        string token)
    {
        return new RestablecerPasswordDto
        {
            Email = usuario.Email!,
            Token = token,
            Password = PasswordNueva,
            ConfirmarPassword = PasswordNueva
        };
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

    // ==========================================
    // INFRAESTRUCTURA IDENTITY
    // ==========================================

    private static async Task EjecutarAsync(
        Func<EscenarioPrueba, Task> prueba,
        bool tienePassword = true,
        bool emailConfirmado = true)
    {
        var servicios = new ServiceCollection();

        servicios.AddLogging();

        servicios.AddDataProtection();

        servicios.AddSingleton<IDataProtectionProvider>(
            new EphemeralDataProtectionProvider()
        );

        servicios.AddDbContext<NutriAppDbContext>(
            options => options.UseInMemoryDatabase(
                $"thresh_seguridad_{Guid.NewGuid():N}"
            )
        );

        servicios.AddIdentityCore<UsuarioAplicacion>(options =>
        {
            options.User.RequireUniqueEmail = true;

            options.Password.RequiredLength = 8;
            options.Password.RequireDigit = true;
            options.Password.RequireLowercase = true;
            options.Password.RequireUppercase = true;
            options.Password.RequireNonAlphanumeric = false;

            options.Tokens.PasswordResetTokenProvider =
                RecuperacionPasswordTokenProvider.NombreProveedor;
        })
        .AddRoles<IdentityRole<int>>()
        .AddEntityFrameworkStores<NutriAppDbContext>()
        .AddDefaultTokenProviders()
        .AddTokenProvider<RecuperacionPasswordTokenProvider>(
            RecuperacionPasswordTokenProvider.NombreProveedor
        );

        servicios.Configure<DataProtectionTokenProviderOptions>(
            options =>
            {
                options.TokenLifespan = TimeSpan.FromHours(24);
            }
        );

        servicios.AddOptions<RecuperacionPasswordTokenOptions>();

        await using var proveedor =
            servicios.BuildServiceProvider();

        await using var scope =
            proveedor.CreateAsyncScope();

        var context = scope.ServiceProvider
            .GetRequiredService<NutriAppDbContext>();

        var manager = scope.ServiceProvider
            .GetRequiredService<UserManager<UsuarioAplicacion>>();

        var roleManager = scope.ServiceProvider
            .GetRequiredService<RoleManager<IdentityRole<int>>>();

        await context.Database.EnsureCreatedAsync();

        try
        {
            VerificarIdentity(
                await roleManager.CreateAsync(
                    new IdentityRole<int>(Roles.Nutricionista)
                )
            );

            VerificarIdentity(
                await roleManager.CreateAsync(
                    new IdentityRole<int>(Roles.Paciente)
                )
            );

            var nutricionista = new Nutricionista
            {
                Nombre = "Nutricionista",
                Apellido = "Prueba",
                Email = "nutri@test.local",
                UserName = "nutri@test.local",
                Activo = true,
                EmailConfirmed = true
            };

            var otroNutricionista = new Nutricionista
            {
                Nombre = "Otro",
                Apellido = "Nutricionista",
                Email = "otro.nutri@test.local",
                UserName = "otro.nutri@test.local",
                Activo = true,
                EmailConfirmed = true
            };

            VerificarIdentity(
                await manager.CreateAsync(
                    nutricionista,
                    PasswordOriginal
                )
            );

            VerificarIdentity(
                await manager.CreateAsync(
                    otroNutricionista,
                    PasswordOriginal
                )
            );

            VerificarIdentity(
                await manager.AddToRoleAsync(
                    nutricionista,
                    Roles.Nutricionista
                )
            );

            VerificarIdentity(
                await manager.AddToRoleAsync(
                    otroNutricionista,
                    Roles.Nutricionista
                )
            );

            var paciente = new Paciente
            {
                Nombre = "Paciente",
                Apellido = "Prueba",
                Email = "paciente@test.local",
                UserName = "paciente@test.local",
                NutricionistaId = nutricionista.Id,
                Activo = true,
                EmailConfirmed = emailConfirmado
            };

            var otroPaciente = new Paciente
            {
                Nombre = "Otro",
                Apellido = "Paciente",
                Email = "otro.paciente@test.local",
                UserName = "otro.paciente@test.local",
                NutricionistaId = otroNutricionista.Id,
                Activo = true,
                EmailConfirmed = false
            };

            var creacion = tienePassword
                ? await manager.CreateAsync(
                    paciente,
                    PasswordOriginal
                )
                : await manager.CreateAsync(paciente);

            VerificarIdentity(creacion);

            VerificarIdentity(
                await manager.CreateAsync(
                    otroPaciente,
                    PasswordOriginal
                )
            );

            VerificarIdentity(
                await manager.AddToRoleAsync(
                    paciente,
                    Roles.Paciente
                )
            );

            VerificarIdentity(
                await manager.AddToRoleAsync(
                    otroPaciente,
                    Roles.Paciente
                )
            );

            var opciones = Options.Create(
                new AplicacionOpciones
                {
                    FrontendUrl = "https://thresh.test"
                }
            );

            var email = new EmailPrueba();

            var activacion = new ActivacionCuentaService(
                context,
                manager,
                opciones,
                email,
                new ColaConfirmacionEmail(
                    NullLogger<ColaConfirmacionEmail>.Instance
                )
            );

            var recuperacion = new RecuperacionPasswordService(
                context,
                manager,
                opciones,
                new ColaRecuperacionPassword(),
                email,
                NullLogger<RecuperacionPasswordService>.Instance
            );

            var confirmacion = new ConfirmacionEmailService(
                manager,
                email,
                opciones,
                Options.Create(new EmailOpciones()),
                new LimitadorConfirmacionEmail(),
                new EntornoPrueba(),
                NullLogger<ConfirmacionEmailService>.Instance
            );

            var configuracion = new ConfigurationBuilder()
                .AddInMemoryCollection(
                    new Dictionary<string, string?>
                    {
                        ["Jwt:Key"] = Convert.ToBase64String(
                            Enumerable.Range(1, 64)
                                .Select(i => (byte)i)
                                .ToArray()
                        ),

                        ["Jwt:Issuer"] = "THRESH.Tests",

                        ["Jwt:Audience"] = "THRESH.Tests.Client",

                        ["Jwt:ExpirationMinutes"] = "120"
                    }
                )
                .Build();

            var tokenService = new TokenService(
                configuracion,
                manager
            );

            await prueba(
                new EscenarioPrueba(
                    context,
                    manager,
                    nutricionista,
                    paciente,
                    otroPaciente,
                    activacion,
                    recuperacion,
                    confirmacion,
                    tokenService,
                    email
                )
            );
        }
        finally
        {
            await context.Database.EnsureDeletedAsync();
        }
    }

    // ==========================================
    // ESCENARIO DE PRUEBA
    // ==========================================

    private sealed record EscenarioPrueba(
        NutriAppDbContext Context,
        UserManager<UsuarioAplicacion> Manager,
        Nutricionista Nutricionista,
        Paciente Paciente,
        Paciente OtroPaciente,
        ActivacionCuentaService Activacion,
        RecuperacionPasswordService Recuperacion,
        ConfirmacionEmailService Confirmacion,
        TokenService TokenService,
        EmailPrueba Email
    );

    // ==========================================
    // SERVICIO EMAIL SIMULADO
    // ==========================================

    private sealed class EmailPrueba : IEmailService
    {
        public int CantidadEnvios { get; private set; }

        public string? UltimoDestinatario { get; private set; }

        public string? UltimoAsunto { get; private set; }

        public Task<ResultadoEnvioEmail> EnviarAsync(
            string destinatario,
            string asunto,
            string contenidoHtml,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            CantidadEnvios++;

            UltimoDestinatario = destinatario;
            UltimoAsunto = asunto;

            return Task.FromResult(
                ResultadoEnvioEmail.Aceptado
            );
        }
    }

    // ==========================================
    // ENTORNO SIMULADO
    // ==========================================

    private sealed class EntornoPrueba : IHostEnvironment
    {
        public string EnvironmentName { get; set; } =
            Environments.Development;

        public string ApplicationName { get; set; } =
            "THRESH.Tests";

        public string ContentRootPath { get; set; } =
            AppContext.BaseDirectory;

        public IFileProvider ContentRootFileProvider { get; set; } =
            new NullFileProvider();
    }
}