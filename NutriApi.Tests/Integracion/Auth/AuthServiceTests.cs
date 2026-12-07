using System.IdentityModel.Tokens.Jwt;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NutriApi.DTOs.Auth;
using NutriApi.Services.Auth;
using NutriApi.Services.CatalogoInicial;
using NutriApi.Services.ConfirmacionEmail;
using NutriApp.Data;
using NutriApp.Models.Usuarios;
using Xunit;

namespace NutriApi.Tests.Integracion.Auth;

[Trait("Categoria", "Integracion")]
public class AuthServiceTests
{
    private const string Email = "usuario@test.local";

    private const string Password = "Prueba123";

    // ==========================================
    // LOGIN EXITOSO
    // ==========================================

    [Theory]
    [InlineData("Nutricionista")]
    [InlineData("Paciente")]
    public async Task LoginAsync_CredencialesValidas_RetornaToken(
        string rol)
    {
        await EjecutarAsync(rol, true, async (e) =>
        {
            var antes = DateTime.UtcNow;

            var resultado = await e.Service.LoginAsync(
                new LoginDto
                {
                    Email = "  USUARIO@TEST.LOCAL  ",
                    Password = Password
                }
            );

            var despues = DateTime.UtcNow;

            Assert.True(resultado.Exitoso);
            Assert.Equal(TipoErrorAuth.Ninguno, resultado.TipoError);
            Assert.Null(resultado.Error);
            Assert.NotNull(resultado.Datos);

            var datos = resultado.Datos!;

            Assert.Equal(e.Usuario.Id, datos.UsuarioId);
            Assert.Equal("Usuario", datos.Nombre);
            Assert.Equal("Prueba", datos.Apellido);
            Assert.Equal(Email, datos.Email);
            Assert.Equal(rol, datos.Rol);

            Assert.False(string.IsNullOrWhiteSpace(datos.Token));

            Assert.InRange(
                datos.ExpiraEn,
                antes.AddMinutes(120),
                despues.AddMinutes(120)
            );

            var jwt = new JwtSecurityTokenHandler()
                .ReadJwtToken(datos.Token);

            Assert.Equal("THRESH.Tests", jwt.Issuer);

            // El correo sin confirmar no impide iniciar sesion.

            Assert.False(e.Usuario.EmailConfirmed);

            // Solo los nutricionistas inicializan el catalogo.

            if (rol == Roles.Nutricionista)
            {
                Assert.Equal(
                    e.Usuario.Id,
                    Assert.Single(e.Catalogo.UsuariosConsultados)
                );
            }
            else
            {
                Assert.Empty(e.Catalogo.UsuariosConsultados);
            }

            Assert.Equal(
                0,
                await e.UserManager.GetAccessFailedCountAsync(
                    e.Usuario
                )
            );
        });
    }

    // ==========================================
    // CREDENCIALES INCORRECTAS
    // ==========================================

    [Theory]
    [InlineData("usuario@test.local", "PasswordIncorrecta", 1)]
    [InlineData("inexistente@test.local", "Prueba123", 0)]
    public async Task LoginAsync_CredencialesInvalidas_RechazaLogin(
        string email,
        string password,
        int intentosEsperados)
    {
        await EjecutarAsync(
            Roles.Nutricionista,
            true,
            async (e) =>
            {
                var resultado = await e.Service.LoginAsync(
                    new LoginDto
                    {
                        Email = email,
                        Password = password
                    }
                );

                VerificarCredencialesInvalidas(resultado);

                Assert.Equal(
                    intentosEsperados,
                    await e.UserManager.GetAccessFailedCountAsync(
                        e.Usuario
                    )
                );

                Assert.Empty(e.Catalogo.UsuariosConsultados);
            }
        );
    }

    // ==========================================
    // CUENTAS DESACTIVADAS
    // ==========================================

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LoginAsync_UsuarioDesactivado_RechazaLogin(
        bool passwordCorrecta)
    {
        await EjecutarAsync(
            Roles.Nutricionista,
            false,
            async (e) =>
            {
                var resultado = await e.Service.LoginAsync(
                    new LoginDto
                    {
                        Email = Email,

                        Password = passwordCorrecta
                            ? Password
                            : "PasswordIncorrecta"
                    }
                );

                if (passwordCorrecta)
                {
                    VerificarError(
                        resultado,
                        TipoErrorAuth.UsuarioDesactivado,
                        "La cuenta se encuentra desactivada."
                    );
                }
                else
                {
                    VerificarCredencialesInvalidas(resultado);
                }

                Assert.Empty(e.Catalogo.UsuariosConsultados);

                Assert.False(e.Usuario.Activo);
            }
        );
    }

    // ==========================================
    // USUARIO SIN ROL
    // ==========================================

    [Fact]
    public async Task LoginAsync_UsuarioSinRol_NoGeneraToken()
    {
        await EjecutarAsync(
            null,
            true,
            async (e) =>
            {
                var roles = await e.UserManager.GetRolesAsync(
                    e.Usuario
                );

                Assert.Empty(roles);

                var resultado = await e.Service.LoginAsync(
                    CrearLoginValido()
                );

                VerificarError(
                    resultado,
                    TipoErrorAuth.ErrorInterno,
                    "El usuario no posee un rol asignado."
                );

                Assert.Empty(e.Catalogo.UsuariosConsultados);
            }
        );
    }

    // ==========================================
    // BLOQUEO POR INTENTOS FALLIDOS
    // ==========================================

    [Fact]
    public async Task LoginAsync_CincoIntentosFallidos_BloqueaCuenta()
    {
        await EjecutarAsync(
            Roles.Nutricionista,
            true,
            async (e) =>
            {
                Assert.True(
                    await e.UserManager.GetLockoutEnabledAsync(
                        e.Usuario
                    )
                );

                // Los primeros cuatro intentos no bloquean.

                for (int intento = 1; intento <= 4; intento++)
                {
                    var resultado = await e.Service.LoginAsync(
                        CrearLoginIncorrecto()
                    );

                    VerificarCredencialesInvalidas(resultado);

                    Assert.Equal(
                        intento,
                        await e.UserManager.GetAccessFailedCountAsync(
                            e.Usuario
                        )
                    );

                    Assert.False(
                        await e.UserManager.IsLockedOutAsync(
                            e.Usuario
                        )
                    );
                }

                // El quinto intento debe bloquear la cuenta.

                var antes = DateTimeOffset.UtcNow;

                var quintoIntento = await e.Service.LoginAsync(
                    CrearLoginIncorrecto()
                );

                var despues = DateTimeOffset.UtcNow;

                VerificarCredencialesInvalidas(quintoIntento);

                Assert.True(
                    await e.UserManager.IsLockedOutAsync(
                        e.Usuario
                    )
                );

                var fechaBloqueo = await e.UserManager
                    .GetLockoutEndDateAsync(e.Usuario);

                Assert.NotNull(fechaBloqueo);

                Assert.InRange(
                    fechaBloqueo!.Value,
                    antes.AddMinutes(15),
                    despues.AddMinutes(15)
                );

                // Ni siquiera la contraseña correcta debe
                // permitir el acceso durante el bloqueo.

                var loginBloqueado = await e.Service.LoginAsync(
                    CrearLoginValido()
                );

                VerificarCredencialesInvalidas(loginBloqueado);

                Assert.True(
                    await e.UserManager.IsLockedOutAsync(
                        e.Usuario
                    )
                );

                Assert.Empty(e.Catalogo.UsuariosConsultados);
            }
        );
    }

    // ==========================================
    // REINICIO DEL CONTADOR DE INTENTOS
    // ==========================================

    [Fact]
    public async Task LoginAsync_LoginExitoso_ReiniciaIntentosFallidos()
    {
        await EjecutarAsync(
            Roles.Paciente,
            true,
            async (e) =>
            {
                for (int i = 0; i < 3; i++)
                {
                    var resultado = await e.Service.LoginAsync(
                        CrearLoginIncorrecto()
                    );

                    VerificarCredencialesInvalidas(resultado);
                }

                Assert.Equal(
                    3,
                    await e.UserManager.GetAccessFailedCountAsync(
                        e.Usuario
                    )
                );

                var loginCorrecto = await e.Service.LoginAsync(
                    CrearLoginValido()
                );

                Assert.True(loginCorrecto.Exitoso);
                Assert.NotNull(loginCorrecto.Datos);

                Assert.Equal(
                    0,
                    await e.UserManager.GetAccessFailedCountAsync(
                        e.Usuario
                    )
                );

                Assert.False(
                    await e.UserManager.IsLockedOutAsync(
                        e.Usuario
                    )
                );

                // Un nuevo fallo comienza nuevamente desde uno.

                var nuevoIntento = await e.Service.LoginAsync(
                    CrearLoginIncorrecto()
                );

                VerificarCredencialesInvalidas(nuevoIntento);

                Assert.Equal(
                    1,
                    await e.UserManager.GetAccessFailedCountAsync(
                        e.Usuario
                    )
                );
            }
        );
    }

    // ==========================================
    // RECUPERACION DESPUES DEL BLOQUEO
    // ==========================================

    [Fact]
    public async Task LoginAsync_BloqueoExpirado_PermiteAcceso()
    {
        await EjecutarAsync(
            Roles.Paciente,
            true,
            async (e) =>
            {
                VerificarIdentity(
                    await e.UserManager.SetLockoutEndDateAsync(
                        e.Usuario,
                        DateTimeOffset.UtcNow.AddMinutes(15)
                    )
                );

                Assert.True(
                    await e.UserManager.IsLockedOutAsync(
                        e.Usuario
                    )
                );

                var bloqueado = await e.Service.LoginAsync(
                    CrearLoginValido()
                );

                VerificarCredencialesInvalidas(bloqueado);

                // Simulamos que el tiempo de bloqueo ya terminó.

                VerificarIdentity(
                    await e.UserManager.SetLockoutEndDateAsync(
                        e.Usuario,
                        DateTimeOffset.UtcNow.AddMinutes(-1)
                    )
                );

                Assert.False(
                    await e.UserManager.IsLockedOutAsync(
                        e.Usuario
                    )
                );

                var resultado = await e.Service.LoginAsync(
                    CrearLoginValido()
                );

                Assert.True(resultado.Exitoso);
                Assert.NotNull(resultado.Datos);

                Assert.False(
                    string.IsNullOrWhiteSpace(
                        resultado.Datos!.Token
                    )
                );

                Assert.Equal(
                    0,
                    await e.UserManager.GetAccessFailedCountAsync(
                        e.Usuario
                    )
                );
            }
        );
    }

    // ==========================================
    // ERROR EN EL CATALOGO INICIAL
    // ==========================================

    [Fact]
    public async Task LoginAsync_ErrorInicializacionCatalogo_NoImpideLogin()
    {
        await EjecutarAsync(
            Roles.Nutricionista,
            true,
            async (e) =>
            {
                e.Catalogo.SimularError = true;

                var resultado = await e.Service.LoginAsync(
                    CrearLoginValido()
                );

                Assert.True(resultado.Exitoso);
                Assert.Equal(TipoErrorAuth.Ninguno, resultado.TipoError);
                Assert.NotNull(resultado.Datos);

                Assert.Equal(
                    e.Usuario.Id,
                    resultado.Datos!.UsuarioId
                );

                Assert.Equal(
                    Roles.Nutricionista,
                    resultado.Datos.Rol
                );

                Assert.False(
                    string.IsNullOrWhiteSpace(
                        resultado.Datos.Token
                    )
                );

                Assert.Equal(
                    e.Usuario.Id,
                    Assert.Single(e.Catalogo.UsuariosConsultados)
                );
            }
        );
    }

    // ==========================================
    // DTO DE PRUEBA
    // ==========================================

    private static LoginDto CrearLoginValido()
    {
        return new LoginDto
        {
            Email = Email,
            Password = Password
        };
    }

    private static LoginDto CrearLoginIncorrecto()
    {
        return new LoginDto
        {
            Email = Email,
            Password = "PasswordIncorrecta"
        };
    }

    // ==========================================
    // ASERCIONES AUXILIARES
    // ==========================================

    private static void VerificarCredencialesInvalidas(
        ResultadoAuth resultado)
    {
        VerificarError(
            resultado,
            TipoErrorAuth.CredencialesInvalidas,
            "Email o contraseña incorrectos."
        );
    }

    private static void VerificarError(
        ResultadoAuth resultado,
        TipoErrorAuth tipo,
        string mensaje)
    {
        Assert.False(resultado.Exitoso);
        Assert.Equal(tipo, resultado.TipoError);
        Assert.Equal(mensaje, resultado.Error);
        Assert.Null(resultado.Datos);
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
    // INFRAESTRUCTURA DE AUTENTICACION
    // ==========================================

    private static async Task EjecutarAsync(
        string? rol,
        bool activo,
        Func<EscenarioPrueba, Task> prueba)
    {
        var servicios = new ServiceCollection();

        servicios.AddLogging();

        servicios.AddHttpContextAccessor();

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

        servicios.AddSingleton<IConfiguration>(configuracion);

        servicios.AddDbContext<NutriAppDbContext>(
            options => options.UseInMemoryDatabase(
                $"thresh_auth_{Guid.NewGuid():N}"
            )
        );

        servicios.AddIdentity<
            UsuarioAplicacion,
            IdentityRole<int>
        >(options =>
        {
            options.User.RequireUniqueEmail = true;

            options.Password.RequiredLength = 8;
            options.Password.RequireDigit = true;
            options.Password.RequireLowercase = true;
            options.Password.RequireUppercase = true;
            options.Password.RequireNonAlphanumeric = false;

            options.Lockout.AllowedForNewUsers = true;
            options.Lockout.MaxFailedAccessAttempts = 5;

            options.Lockout.DefaultLockoutTimeSpan =
                TimeSpan.FromMinutes(15);

            options.SignIn.RequireConfirmedEmail = false;
            options.SignIn.RequireConfirmedAccount = false;
        })
        .AddEntityFrameworkStores<NutriAppDbContext>();

        servicios.AddScoped<ITokenService, TokenService>();

        servicios.AddScoped<AuthService>();

        servicios.AddSingleton<ColaConfirmacionEmail>();

        var catalogo = new CatalogoInicialPrueba();

        servicios.AddSingleton<ICatalogoInicialService>(
            catalogo
        );

        await using var proveedor =
            servicios.BuildServiceProvider();

        await using var scope =
            proveedor.CreateAsyncScope();

        var context = scope.ServiceProvider
            .GetRequiredService<NutriAppDbContext>();

        await context.Database.EnsureCreatedAsync();

        try
        {
            var userManager = scope.ServiceProvider
                .GetRequiredService<UserManager<UsuarioAplicacion>>();

            var roleManager = scope.ServiceProvider
                .GetRequiredService<RoleManager<IdentityRole<int>>>();

            var signInManager = scope.ServiceProvider
                .GetRequiredService<SignInManager<UsuarioAplicacion>>();

            signInManager.Context = new DefaultHttpContext
            {
                RequestServices = scope.ServiceProvider
            };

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

            UsuarioAplicacion usuario;

            if (rol == Roles.Nutricionista)
            {
                usuario = new Nutricionista();
            }
            else
            {
                var propietario = new Nutricionista
                {
                    Nombre = "Nutricionista",
                    Apellido = "Propietario",

                    Email = "propietario@test.local",
                    UserName = "propietario@test.local",

                    Activo = true
                };

                VerificarIdentity(
                    await userManager.CreateAsync(
                        propietario,
                        Password
                    )
                );

                VerificarIdentity(
                    await userManager.AddToRoleAsync(
                        propietario,
                        Roles.Nutricionista
                    )
                );

                usuario = new Paciente
                {
                    NutricionistaId = propietario.Id
                };
            }

            usuario.Nombre = "Usuario";
            usuario.Apellido = "Prueba";
            usuario.Email = Email;
            usuario.UserName = Email;
            usuario.Activo = activo;
            usuario.EmailConfirmed = false;

            VerificarIdentity(
                await userManager.CreateAsync(
                    usuario,
                    Password
                )
            );

            if (rol is not null)
            {
                VerificarIdentity(
                    await userManager.AddToRoleAsync(
                        usuario,
                        rol
                    )
                );
            }

            var service = scope.ServiceProvider
                .GetRequiredService<AuthService>();

            await prueba(
                new EscenarioPrueba(
                    service,
                    userManager,
                    usuario,
                    catalogo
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
        AuthService Service,
        UserManager<UsuarioAplicacion> UserManager,
        UsuarioAplicacion Usuario,
        CatalogoInicialPrueba Catalogo
    );

    // ==========================================
    // SERVICIO DE CATALOGO SIMULADO
    // ==========================================

    [Fact]
    public async Task LoginAsync_UsuarioConMultiplesRoles_NoGeneraToken()
    {
        await EjecutarAsync(
            Roles.Nutricionista,
            true,
            async (e) =>
            {
                VerificarIdentity(
                    await e.UserManager.AddToRoleAsync(
                        e.Usuario,
                        Roles.Paciente
                    )
                );

                var resultado = await e.Service.LoginAsync(
                    CrearLoginValido()
                );

                VerificarError(
                    resultado,
                    TipoErrorAuth.ErrorInterno,
                    "La cuenta posee una configuración de roles inválida."
                );

                Assert.Empty(e.Catalogo.UsuariosConsultados);
            }
        );
    }
    private sealed class CatalogoInicialPrueba
        : ICatalogoInicialService
    {
        public bool SimularError { get; set; }

        public List<int> UsuariosConsultados { get; } = new();

        public Task<ResultadoCargaCatalogo> InicializarAsync(
            int nutricionistaId,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            UsuariosConsultados.Add(nutricionistaId);

            if (SimularError)
            {
                throw new InvalidOperationException(
                    "Error simulado del catalogo."
                );
            }

            return Task.FromResult(
                new ResultadoCargaCatalogo(
                    EstadoCargaCatalogo.YaInicializado,
                    "1.0.0",
                    0,
                    0
                )
            );
        }
    }
}