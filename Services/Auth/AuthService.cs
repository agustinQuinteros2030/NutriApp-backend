using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NutriApi.DTOs.Auth;
using NutriApi.Services.CatalogoInicial;
using NutriApi.Services.ConfirmacionEmail;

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

        var usuarioExistente =
            await _userManager.FindByEmailAsync(email);

        if (usuarioExistente is not null)
        {
            return new ResultadoAuth
            {
                Exitoso = false,
                Error = "Ya existe un usuario con ese email.",
                TipoError = TipoErrorAuth.Validacion,
            };
        }

        var nutricionista = new Nutricionista
        {
            Nombre = dto.Nombre.Trim(),
            Apellido = dto.Apellido.Trim(),
            Email = email,
            UserName = email,
            PhoneNumber = dto.Telefono?.Trim(),
            Matricula = dto.Matricula?.Trim(),
            Activo = true,
            FechaCreacion = DateTime.UtcNow,
        };

        var resultadoCreacion =
            await _userManager.CreateAsync(
                nutricionista,
                dto.Password
            );

        if (!resultadoCreacion.Succeeded)
        {
            var errores = string.Join(
                " | ",
                resultadoCreacion.Errors.Select(
                    e => e.Description
                )
            );

            return new ResultadoAuth
            {
                Exitoso = false,
                Error = errores,
                TipoError = TipoErrorAuth.Validacion,
            };
        }

        var resultadoRol =
            await _userManager.AddToRoleAsync(
                nutricionista,
                Roles.Nutricionista
            );

        if (!resultadoRol.Succeeded)
        {
            var resultadoEliminacion =
                await _userManager.DeleteAsync(nutricionista);

            if (!resultadoEliminacion.Succeeded)
            {
                _logger.LogError(
                    "No se pudo revertir la creación "
                    + "del usuario {UsuarioId}.",
                    nutricionista.Id
                );
            }

            return new ResultadoAuth
            {
                Exitoso = false,
                Error = "No se pudo asignar el rol al usuario.",
                TipoError = TipoErrorAuth.ErrorInterno,
            };
        }

        // ======================================
        // INICIALIZAR CATÁLOGO NUTRICIONAL
        // ======================================

        await InicializarCatalogoSeguroAsync(
            nutricionista.Id
        );

        // ======================================
        // GENERAR JWT
        // ======================================

        var token =
            await _tokenService.GenerarTokenAsync(
                nutricionista
            );

        // ======================================
        // VERIFICACIÓN AUTOMÁTICA DE EMAIL
        // ======================================

        _colaConfirmacionEmail.Encolar(
            nutricionista.Id
        );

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