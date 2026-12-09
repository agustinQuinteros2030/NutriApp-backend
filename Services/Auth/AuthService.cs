using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NutriApi.DTOs.Auth;
using NutriApi.Services.CatalogoInicial;
using NutriApi.Services.ConfirmacionEmail;
using NutriApi.Services.PlantillasIniciales;
using NutriApp.Data;
namespace NutriApi.Services.Auth;

public class AuthService : IAuthService
{
    private readonly UserManager<UsuarioAplicacion> _userManager;

    private readonly SignInManager<UsuarioAplicacion> _signInManager;

    private readonly ITokenService _tokenService;

    private readonly IServiceScopeFactory _scopeFactory;

    private readonly ILogger<AuthService> _logger;

    private readonly ColaConfirmacionEmail _colaConfirmacionEmail;

    public AuthService(
        UserManager<UsuarioAplicacion> userManager,
        SignInManager<UsuarioAplicacion> signInManager,
        ITokenService tokenService,
        IServiceScopeFactory scopeFactory,
        ILogger<AuthService> logger,
        ColaConfirmacionEmail colaConfirmacionEmail
    )
    {
        _userManager = userManager;
        _signInManager = signInManager;
        _tokenService = tokenService;
        _scopeFactory = scopeFactory;
        _logger = logger;
        _colaConfirmacionEmail = colaConfirmacionEmail;
    }

    // =========================================
    // REGISTRO NUTRICIONISTA
    // =========================================
    public async Task<ResultadoAuth> RegistrarNutricionistaAsync(
    RegistroNutricionistaDto dto
)
    {
        var email = dto.Email.Trim().ToLowerInvariant();

        await using var strategyScope =
            _scopeFactory.CreateAsyncScope();

        var strategyContext =
            strategyScope.ServiceProvider
                .GetRequiredService<NutriAppDbContext>();

        var strategy =
            strategyContext.Database.CreateExecutionStrategy();

        var resultado = await strategy.ExecuteAsync(async () =>
        {
            await using var scope =
                _scopeFactory.CreateAsyncScope();

            var context =
                scope.ServiceProvider
                    .GetRequiredService<NutriAppDbContext>();

            var userManager =
                scope.ServiceProvider
                    .GetRequiredService<
                        UserManager<UsuarioAplicacion>>();

            var tokenService =
                scope.ServiceProvider
                    .GetRequiredService<ITokenService>();

            await using var transaction =
                await context.Database.BeginTransactionAsync();

            // ======================================
            // VALIDAR EMAIL
            // ======================================

            var usuarioExistente =
                await userManager.FindByEmailAsync(email);

            if (usuarioExistente is not null)
            {
                return new ResultadoAuth
                {
                    Exitoso = false,

                    Error = "Ya existe un usuario con ese email.",

                    TipoError = TipoErrorAuth.Validacion,
                };
            }

            // ======================================
            // CREAR NUTRICIONISTA
            // ======================================

            var nutricionista = new Nutricionista
            {
                Nombre = dto.Nombre.Trim(),

                Apellido = dto.Apellido.Trim(),

                Email = email,

                UserName = email,

                PhoneNumber = dto.Telefono?.Trim(),

                Matricula = dto.Matricula?.Trim(),

                Activo = true,

                EmailConfirmed = false,

                FechaCreacion = DateTime.UtcNow,
            };

            var resultadoCreacion =
                await userManager.CreateAsync(
                    nutricionista,
                    dto.Password
                );

            if (!resultadoCreacion.Succeeded)
            {
                return new ResultadoAuth
                {
                    Exitoso = false,

                    Error = string.Join(
                        " | ",
                        resultadoCreacion.Errors.Select(
                            e => e.Description
                        )
                    ),

                    TipoError = TipoErrorAuth.Validacion,
                };
            }

            // ======================================
            // ASIGNAR ROL
            // ======================================

            var resultadoRol =
                await userManager.AddToRoleAsync(
                    nutricionista,
                    Roles.Nutricionista
                );

            if (!resultadoRol.Succeeded)
            {
                return new ResultadoAuth
                {
                    Exitoso = false,

                    Error = "No se pudo asignar el rol al usuario.",

                    TipoError = TipoErrorAuth.ErrorInterno,
                };
            }

            // ======================================
            // GENERAR JWT
            // ======================================

            var token =
                await tokenService.GenerarTokenAsync(
                    nutricionista
                );

            // ======================================
            // CONFIRMAR TRANSACCIÓN
            // ======================================

            await transaction.CommitAsync();

            return new ResultadoAuth
            {
                Exitoso = true,

                TipoError = TipoErrorAuth.Ninguno,

                Datos = new AuthResponseDto
                {
                    UsuarioId = nutricionista.Id,

                    Nombre = nutricionista.Nombre,

                    Apellido = nutricionista.Apellido,

                    Email = nutricionista.Email!,

                    Rol = Roles.Nutricionista,

                    Token = token.Token,

                    ExpiraEn = token.ExpiraEn,
                },
            };
        });

        if (!resultado.Exitoso || resultado.Datos is null)
        {
            return resultado;
        }

        // ======================================
        // INICIALIZAR CATÁLOGO NUTRICIONAL
        // ======================================

        // ======================================
        // INICIALIZAR CATÁLOGO NUTRICIONAL
        // ======================================

        await InicializarCatalogoSeguroAsync(
            resultado.Datos.UsuarioId
        );

        // ======================================
        // INICIALIZAR PLANTILLAS DE DIETAS
        // ======================================

        await InicializarPlantillasSeguroAsync(
            resultado.Datos.UsuarioId
        );

        // ======================================
        // VERIFICACIÓN AUTOMÁTICA DE EMAIL
        // ======================================

        _colaConfirmacionEmail.Encolar(
            resultado.Datos.UsuarioId
        );

        return resultado;
    }

    // =========================================
    // LOGIN
    // =========================================

    public async Task<ResultadoAuth> LoginAsync(
        LoginDto dto
    )
    {
        var email = dto.Email.Trim().ToLowerInvariant();

        var usuario =
            await _userManager.FindByEmailAsync(email);

        if (usuario is null)
        {
            return CredencialesInvalidas();
        }

        // ======================================
        // VALIDAR CONTRASEÑA Y BLOQUEO
        // ======================================

        var resultadoPassword =
            await _signInManager.CheckPasswordSignInAsync(
                usuario,
                dto.Password,
                lockoutOnFailure: true
            );

        if (!resultadoPassword.Succeeded)
        {
            return CredencialesInvalidas();
        }

        // ======================================
        // VALIDAR ESTADO DE LA CUENTA
        // ======================================

        if (!usuario.Activo)
        {
            return new ResultadoAuth
            {
                Exitoso = false,

                Error = "La cuenta se encuentra desactivada.",

                TipoError = TipoErrorAuth.UsuarioDesactivado,
            };
        }

        // ======================================
        // OBTENER ROLES
        // ======================================

        var roles =
            await _userManager.GetRolesAsync(usuario);

        var rol = roles.FirstOrDefault();

        if (rol is null)
        {
            return new ResultadoAuth
            {
                Exitoso = false,

                Error = "El usuario no posee un rol asignado.",

                TipoError = TipoErrorAuth.ErrorInterno,
            };
        }

        if (roles.Count != 1
    || (rol != Roles.Nutricionista && rol != Roles.Paciente))
        {
            return new ResultadoAuth
            {
                Exitoso = false,
                Error = "La cuenta posee una configuración de roles inválida.",
                TipoError = TipoErrorAuth.ErrorInterno,
            };
        }

        // ======================================
        // RECUPERAR INICIALIZACIÓN PENDIENTE
        // ======================================

        if (rol == Roles.Nutricionista)
        {
            await InicializarCatalogoSeguroAsync(
                usuario.Id
            );
        }

        // ======================================
        // GENERAR JWT
        // ======================================

        var token =
            await _tokenService.GenerarTokenAsync(usuario);

        return new ResultadoAuth
        {
            Exitoso = true,
            TipoError = TipoErrorAuth.Ninguno,

            Datos = new AuthResponseDto
            {
                UsuarioId = usuario.Id,
                Nombre = usuario.Nombre,
                Apellido = usuario.Apellido,
                Email = usuario.Email!,
                Rol = rol,
                Token = token.Token,
                ExpiraEn = token.ExpiraEn,
            },
        };
    }

    // =========================================
    // INICIALIZACIÓN SEGURA DEL CATÁLOGO
    // =========================================

    private async Task InicializarCatalogoSeguroAsync(
        int nutricionistaId
    )
    {
        var cronometro =
            System.Diagnostics.Stopwatch.StartNew();

        try
        {
            _logger.LogInformation(
                "Verificando catálogo del nutricionista "
                + "{NutricionistaId}.",
                nutricionistaId
            );

            await using var scope =
                _scopeFactory.CreateAsyncScope();

            var catalogoService =
                scope.ServiceProvider
                    .GetRequiredService<ICatalogoInicialService>();

            var resultado =
                await catalogoService.InicializarAsync(
                    nutricionistaId
                );

            _logger.LogInformation(
                "Catálogo del nutricionista {NutricionistaId}. "
                + "Estado: {Estado}. Versión: {Version}. "
                + "Categorías creadas: {Categorias}. "
                + "Alimentos creados: {Alimentos}. "
                + "Tiempo: {TiempoMs} ms.",
                nutricionistaId,
                resultado.Estado,
                resultado.Version,
                resultado.Categorias,
                resultado.Alimentos,
                cronometro.ElapsedMilliseconds
            );
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "No se pudo inicializar el catálogo "
                + "del nutricionista {NutricionistaId}.",
                nutricionistaId
            );
        }
    }

    private async Task InicializarPlantillasSeguroAsync(
    int nutricionistaId
)
    {
        var cronometro =
            System.Diagnostics.Stopwatch.StartNew();

        try
        {
            _logger.LogInformation(
                "Verificando plantillas iniciales del nutricionista "
                + "{NutricionistaId}.",
                nutricionistaId
            );

            await using var scope =
                _scopeFactory.CreateAsyncScope();

            var plantillasService =
                scope.ServiceProvider
                    .GetRequiredService<IPlantillasInicialesService>();

            var resultado =
                await plantillasService.InicializarAsync(
                    nutricionistaId
                );

            if (resultado.Estado == EstadoCargaPlantillas.Importadas
                || resultado.Estado == EstadoCargaPlantillas.YaInicializadas)
            {
                _logger.LogInformation(
                    "Plantillas del nutricionista {NutricionistaId}. "
                    + "Estado: {Estado}. Versión: {Version}. "
                    + "Cantidad: {Cantidad}. Tiempo: {TiempoMs} ms.",
                    nutricionistaId,
                    resultado.Estado,
                    resultado.Version,
                    resultado.Cantidad,
                    cronometro.ElapsedMilliseconds
                );
            }
            else
            {
                _logger.LogWarning(
                    "Inicialización de plantillas pendiente "
                    + "para el nutricionista {NutricionistaId}. "
                    + "Estado: {Estado}. Motivo: {Mensaje}.",
                    nutricionistaId,
                    resultado.Estado,
                    resultado.Mensaje
                );
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "No se pudieron inicializar las plantillas "
                + "del nutricionista {NutricionistaId}.",
                nutricionistaId
            );
        }
    }

    // =========================================
    // CREDENCIALES INVÁLIDAS
    // =========================================

    private static ResultadoAuth CredencialesInvalidas()
    {
        return new ResultadoAuth
        {
            Exitoso = false,

            Error = "Email o contraseña incorrectos.",

            TipoError = TipoErrorAuth.CredencialesInvalidas,
        };
    }
}