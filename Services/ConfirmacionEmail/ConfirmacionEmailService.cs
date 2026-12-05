using System.Net.Mail;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using NutriApi.Configuracion;
using NutriApi.DTOs.ConfirmacionEmail;
using NutriApi.Services.Email;
using NutriApp.Models.Usuarios;

namespace NutriApi.Services.ConfirmacionEmail;

public class ConfirmacionEmailService
    : IConfirmacionEmailService
{
    private readonly UserManager<UsuarioAplicacion>
        _userManager;

    private readonly IEmailService _emailService;

    private readonly AplicacionOpciones _aplicacion;

    private readonly EmailOpciones _emailOpciones;

    private readonly LimitadorConfirmacionEmail _limitador;

    private readonly IHostEnvironment _environment;

    private readonly ILogger<ConfirmacionEmailService>
        _logger;

    public ConfirmacionEmailService(
        UserManager<UsuarioAplicacion> userManager,
        IEmailService emailService,
        IOptions<AplicacionOpciones> aplicacion,
        IOptions<EmailOpciones> emailOpciones,
        LimitadorConfirmacionEmail limitador,
        IHostEnvironment environment,
        ILogger<ConfirmacionEmailService> logger
    )
    {
        _userManager = userManager;

        _emailService = emailService;

        _aplicacion = aplicacion.Value;

        _emailOpciones = emailOpciones.Value;

        _limitador = limitador;

        _environment = environment;

        _logger = logger;
    }

    // ==========================================
    // OBTENER ESTADO DEL CORREO
    // ==========================================

    public async Task<EstadoConfirmacionEmailDto?>
        ObtenerEstadoAsync(
            int usuarioId
        )
    {
        var usuario =
            await ObtenerUsuarioValidoAsync(
                usuarioId
            );

        if (usuario is null)
        {
            return null;
        }

        return new EstadoConfirmacionEmailDto
        {
            Email = usuario.Email ?? string.Empty,

            EmailConfirmado =
                await _userManager
                    .IsEmailConfirmedAsync(usuario)
        };
    }

    // ==========================================
    // SOLICITAR CONFIRMACIÓN
    // ==========================================

    public async Task<ResultadoConfirmacionEmail>
        SolicitarAsync(
            int usuarioId,
            CancellationToken cancellationToken = default
        )
    {
        var usuario =
            await ObtenerUsuarioValidoAsync(
                usuarioId
            );

        if (usuario is null)
        {
            return ResultadoConfirmacionEmail
                .NoEncontrado;
        }

        if (
            await _userManager
                .IsEmailConfirmedAsync(usuario)
        )
        {
            return ResultadoConfirmacionEmail
                .YaConfirmado;
        }

        if (
            string.IsNullOrWhiteSpace(usuario.Email)
            || !MailAddress.TryCreate(
                usuario.Email,
                out var direccion
            )
            || !string.Equals(
                direccion.Address,
                usuario.Email,
                StringComparison.OrdinalIgnoreCase
            )
        )
        {
            return ResultadoConfirmacionEmail
                .Validacion;
        }

        // ==========================================
        // VALIDAR CONFIGURACIÓN
        // ==========================================

        if (
            !_emailOpciones.Habilitado
            || string.IsNullOrWhiteSpace(
                _emailOpciones.ApiKey
            )
            || !MailAddress.TryCreate(
                _emailOpciones.FromEmail,
                out _
            )
            || string.IsNullOrWhiteSpace(
                _emailOpciones.FromName
            )
        )
        {
            return ResultadoConfirmacionEmail
                .NoConfigurado;
        }

        var frontendUrl =
            _aplicacion.FrontendUrl
                .Trim()
                .TrimEnd('/');

        if (
            !Uri.TryCreate(
                frontendUrl,
                UriKind.Absolute,
                out var uri
            )
            || !string.IsNullOrEmpty(uri.UserInfo)
            || !string.IsNullOrEmpty(uri.Query)
            || !string.IsNullOrEmpty(uri.Fragment)
            || (
                uri.Scheme != Uri.UriSchemeHttps
                && !(
                    _environment.IsDevelopment()
                    && uri.Scheme == Uri.UriSchemeHttp
                    && uri.IsLoopback
                )
            )
        )
        {
            _logger.LogWarning(
                "URL inválida para confirmación de email."
            );

            return ResultadoConfirmacionEmail
                .ErrorInterno;
        }

        // ==========================================
        // LIMITAR SOLICITUDES
        // ==========================================

        cancellationToken.ThrowIfCancellationRequested();

        if (!_limitador.IntentarReservar(usuarioId))
        {
            return ResultadoConfirmacionEmail
                .LimiteAlcanzado;
        }

        // ==========================================
        // GENERAR TOKEN DE CONFIRMACIÓN
        // ==========================================

        var tokenIdentity =
            await _userManager
                .GenerateEmailConfirmationTokenAsync(
                    usuario
                );

        var tokenCodificado =
            WebEncoders.Base64UrlEncode(
                Encoding.UTF8.GetBytes(
                    tokenIdentity
                )
            );

        var enlace =
            $"{frontendUrl}/confirmar-email"
            + $"#token={tokenCodificado}";

        // ==========================================
        // GENERAR CORREO
        // ==========================================

        var contenidoHtml =
            PlantillasEmail.ConfirmacionEmail(
                enlace
            );

        // ==========================================
        // ENVIAR MEDIANTE BREVO
        // ==========================================

        var resultado =
            await _emailService.EnviarAsync(
                usuario.Email,
                "Verificá tu correo en THRESH",
                contenidoHtml,
                cancellationToken
            );

        return resultado switch
        {
            ResultadoEnvioEmail.Aceptado =>
                ResultadoConfirmacionEmail.Aceptado,

            ResultadoEnvioEmail.NoConfigurado =>
                ResultadoConfirmacionEmail.NoConfigurado,

            ResultadoEnvioEmail.Rechazado =>
                ResultadoConfirmacionEmail.Rechazado,

            _ =>
                ResultadoConfirmacionEmail.Incierto
        };
    }

    // ==========================================
    // CONFIRMAR CORREO
    // ==========================================

    public async Task<ResultadoConfirmacionEmail>
        ConfirmarAsync(
            int usuarioId,
            string token
        )
    {
        if (
            string.IsNullOrWhiteSpace(token)
            || token.Length > 4096
        )
        {
            return ResultadoConfirmacionEmail
                .TokenInvalido;
        }

        var usuario =
            await ObtenerUsuarioValidoAsync(
                usuarioId
            );

        if (usuario is null)
        {
            return ResultadoConfirmacionEmail
                .NoEncontrado;
        }

        if (
            await _userManager
                .IsEmailConfirmedAsync(usuario)
        )
        {
            return ResultadoConfirmacionEmail
                .YaConfirmado;
        }

        if (string.IsNullOrWhiteSpace(usuario.Email))
        {
            return ResultadoConfirmacionEmail
                .Validacion;
        }

        // ==========================================
        // DECODIFICAR TOKEN
        // ==========================================

        string tokenIdentity;

        try
        {
            var bytes =
                WebEncoders.Base64UrlDecode(
                    token.Trim()
                );

            tokenIdentity =
                Encoding.UTF8.GetString(bytes);
        }
        catch (FormatException)
        {
            return ResultadoConfirmacionEmail
                .TokenInvalido;
        }

        // ==========================================
        // CONFIRMAR MEDIANTE IDENTITY
        // ==========================================

        var resultado =
            await _userManager.ConfirmEmailAsync(
                usuario,
                tokenIdentity
            );

        if (!resultado.Succeeded)
        {
            var tokenInvalido =
                resultado.Errors.Any(e =>
                    e.Code.Contains(
                        "Token",
                        StringComparison.OrdinalIgnoreCase
                    )
                );

            if (tokenInvalido)
            {
                return ResultadoConfirmacionEmail
                    .TokenInvalido;
            }

            _logger.LogWarning(
                "Identity no pudo confirmar el correo."
            );

            return ResultadoConfirmacionEmail
                .ErrorInterno;
        }

        return ResultadoConfirmacionEmail
            .Confirmado;
    }

    // ==========================================
    // VALIDAR USUARIO
    // ==========================================

    private async Task<UsuarioAplicacion?>
        ObtenerUsuarioValidoAsync(
            int usuarioId
        )
    {
        if (usuarioId <= 0)
        {
            return null;
        }

        var usuario =
            await _userManager.FindByIdAsync(
                usuarioId.ToString()
            );

        if (
            usuario is null
            || !usuario.Activo
            || (
                usuario is not Paciente
                && usuario is not Nutricionista
            )
        )
        {
            return null;
        }

        if (
            !await _userManager.HasPasswordAsync(
                usuario
            )
        )
        {
            return null;
        }

        return usuario;
    }
}