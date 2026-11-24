using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using NutriApi.DTOs.Auth;
using NutriApi.Services.Auth;

namespace NutriApi.Controllers;

[ApiController]
[Route("api/auth")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class AuthController : ControllerBase
{
    private readonly IAuthService _authService;

    private readonly UserManager<UsuarioAplicacion> _userManager;

    private readonly IWebHostEnvironment _environment;

    private readonly IConfiguration _configuration;

    public AuthController(
        IAuthService authService,
        UserManager<UsuarioAplicacion> userManager,
        IWebHostEnvironment environment,
        IConfiguration configuration
    )
    {
        _authService = authService;

        _userManager = userManager;

        _environment = environment;

        _configuration = configuration;
    }

    // =====================================
    // REGISTRO NUTRICIONISTA
    // =====================================

    [AllowAnonymous]
    [HttpPost("registro-nutricionista")]
    [EnableRateLimiting("AuthSensitive")]
    public async Task<IActionResult> RegistrarNutricionista(RegistroNutricionistaDto dto)
    {
        var registroHabilitado = _configuration.GetValue<bool>(
            "Auth:PermitirRegistroNutricionistas"
        );

        if (!_environment.IsDevelopment() || !registroHabilitado)
        {
            return NotFound(new { mensaje = "El registro de nutricionistas no está disponible." });
        }

        var resultado = await _authService.RegistrarNutricionistaAsync(dto);

        return ConvertirResultado(resultado);
    }

    // =====================================
    // LOGIN
    // =====================================

    [AllowAnonymous]
    [HttpPost("login")]
    [EnableRateLimiting("AuthSensitive")]
    public async Task<IActionResult> Login(LoginDto dto)
    {
        var resultado = await _authService.LoginAsync(dto);

        return ConvertirResultado(resultado);
    }

    // =====================================
    // USUARIO ACTUAL
    // =====================================

    [Authorize]
    [HttpGet("me")]
    public async Task<IActionResult> Me()
    {
        var usuario = await _userManager.GetUserAsync(User);

        if (usuario is null || !usuario.Activo)
        {
            return Unauthorized(new { mensaje = "Usuario no disponible." });
        }

        return Ok(
            new
            {
                UsuarioId = usuario.Id.ToString(),

                Nombre = $"{usuario.Nombre} {usuario.Apellido}",

                Email = usuario.Email ?? string.Empty,

                Rol = User.FindFirstValue(ClaimTypes.Role),

                AvatarId = usuario.AvatarId,
            }
        );
    }

    // =====================================
    // CONVERSIÓN DE RESULTADOS
    // =====================================

    private IActionResult ConvertirResultado(ResultadoAuth resultado)
    {
        if (resultado.Exitoso)
        {
            return Ok(resultado.Datos);
        }

        return resultado.TipoError switch
        {
            TipoErrorAuth.Validacion => BadRequest(new { mensaje = resultado.Error }),

            TipoErrorAuth.CredencialesInvalidas => Unauthorized(new { mensaje = resultado.Error }),

            TipoErrorAuth.UsuarioBloqueado => Unauthorized(new { mensaje = resultado.Error }),

            TipoErrorAuth.UsuarioDesactivado => Unauthorized(new { mensaje = resultado.Error }),

            _ => StatusCode(
                StatusCodes.Status500InternalServerError,
                new { mensaje = "Ocurrió un error interno." }
            ),
        };
    }
}
