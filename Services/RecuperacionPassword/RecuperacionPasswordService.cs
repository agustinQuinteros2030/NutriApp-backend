using System.Text;
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using NutriApi.Configuracion;
using NutriApi.DTOs.RecuperacionPassword;
using NutriApi.Services.Email;
using NutriApp.Data;
using NutriApp.Models.Usuarios;

namespace NutriApi.Services.RecuperacionPassword;

public class RecuperacionPasswordService
    : IRecuperacionPasswordService
{
    private const string PropositoRecuperacionAutomatica =
    "THRESH.RecuperacionAutomatica.v1";

    private const string PropositoRecuperacionManual =
        "THRESH.RecuperacionManual.v1";
    private readonly NutriAppDbContext _context;

    private readonly UserManager<UsuarioAplicacion> _userManager;

    private readonly AplicacionOpciones _aplicacionOpciones;

    private readonly ColaRecuperacionPassword _cola;

    private readonly IEmailService _emailService;

    private readonly ILogger<RecuperacionPasswordService> _logger;

    public RecuperacionPasswordService(
        NutriAppDbContext context,
        UserManager<UsuarioAplicacion> userManager,
        IOptions<AplicacionOpciones> aplicacionOpciones,
        ColaRecuperacionPassword cola,
        IEmailService emailService,
        ILogger<RecuperacionPasswordService> logger
    )
    {
        _context = context;

        _userManager = userManager;

        _aplicacionOpciones = aplicacionOpciones.Value;

        _cola = cola;

        _emailService = emailService;

        _logger = logger;
    }

    // ==========================================
    // SOLICITUD PÚBLICA
    // ==========================================

    public Task<
        ResultadoRecuperacionPassword<
            SolicitudRecuperacionGenerada>>
        SolicitarAsync(string email)
    {
        email =
            email?.Trim().ToLowerInvariant()
            ?? string.Empty;

        if (
            string.IsNullOrWhiteSpace(email)
            || email.Length > 254
            || !new EmailAddressAttribute().IsValid(email)
        )
        {
            return Task.FromResult(
                Error<SolicitudRecuperacionGenerada>(
                    "El formato del email no es válido.",
                    TipoErrorRecuperacionPassword.Validacion
                )
            );
        }

        _cola.IntentarEncolar(email);

        return Task.FromResult(
            Exito(
                new SolicitudRecuperacionGenerada()
            )
        );
    }

    // ==========================================
    // PROCESAR SOLICITUD DE CORREO
    // ==========================================

    public async Task ProcesarSolicitudEmailAsync(
     string email,
     CancellationToken cancellationToken
 )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var usuario =
            await _userManager.FindByEmailAsync(email);

        cancellationToken.ThrowIfCancellationRequested();

        if (
            usuario is null
            || !usuario.Activo
            || (
                usuario is not Paciente
                && usuario is not Nutricionista
            )
            || string.IsNullOrWhiteSpace(usuario.Email)
            || !await _userManager.HasPasswordAsync(usuario)
            || !await _userManager.IsEmailConfirmedAsync(usuario)
        )
        {
            return;
        }

        cancellationToken.ThrowIfCancellationRequested();

        var enlace = await CrearEnlaceRecuperacionAsync(
            usuario,
            PropositoRecuperacionAutomatica
        );

        if (enlace is null)
        {
            _logger.LogWarning(
                "La URL de recuperación no está "
                    + "configurada correctamente."
            );

            return;
        }

        cancellationToken.ThrowIfCancellationRequested();

        if (!_cola.IntentarReservarEnvio())
        {
            _logger.LogWarning(
                "Se alcanzó el límite local de "
                    + "envíos de recuperación."
            );

            return;
        }

        var resultado = await _emailService.EnviarAsync(
            usuario.Email,
            "Recuperá tu contraseña en THRESH",
            PlantillasEmail.RecuperacionPassword(enlace),
            cancellationToken
        );

        if (resultado != ResultadoEnvioEmail.Aceptado)
        {
            _logger.LogWarning(
                "Solicitud de correo de recuperación "
                    + "no confirmada: {Resultado}.",
                resultado
            );
        }
    }

    // ==========================================
    // CREAR ENLACE DE RECUPERACIÓN
    // ==========================================

    private async Task<string?>
    CrearEnlaceRecuperacionAsync(
        UsuarioAplicacion usuario,
        string proposito
    )
    {
        var frontendUrl =
            _aplicacionOpciones.FrontendUrl
                .Trim()
                .TrimEnd('/');

        if (
            string.IsNullOrWhiteSpace(usuario.Email)
            || !Uri.TryCreate(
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
                    uri.Scheme == Uri.UriSchemeHttp
                    && uri.IsLoopback
                )
            )
        )
        {
            return null;
        }

        // ==========================================
        // GENERAR TOKEN DE RECUPERACIÓN
        // ==========================================

        var token =
            await _userManager.GenerateUserTokenAsync(
                usuario,
                RecuperacionPasswordTokenProvider.NombreProveedor,
                proposito
            );

        var tokenCodificado =
            WebEncoders.Base64UrlEncode(
                Encoding.UTF8.GetBytes(token)
            );

        var emailUrl =
            Uri.EscapeDataString(usuario.Email);

        var tokenUrl =
            Uri.EscapeDataString(tokenCodificado);

        // ==========================================
        // ENLACE MEDIANTE FRAGMENTO
        // ==========================================

        return $"{frontendUrl}/restablecer-password"
            + $"#email={emailUrl}"
            + $"&token={tokenUrl}";
    }


    // ==========================================
    // GENERAR RECUPERACIÓN PARA PACIENTE
    // NUTRICIONISTA
    // ==========================================

    public async Task<
        ResultadoRecuperacionPassword<
            RecuperacionPasswordPacienteGeneradaDto>>
        GenerarParaPacienteAsync(
            int nutricionistaId,
            int pacienteId
        )
    {
        var paciente =
            await ObtenerPacientePropioAsync(
                nutricionistaId,
                pacienteId
            );

        if (paciente is null)
        {
            return Error<RecuperacionPasswordPacienteGeneradaDto>(
                "Paciente no encontrado.",
                TipoErrorRecuperacionPassword.NoEncontrado
            );
        }

        if (!paciente.Activo)
        {
            return Error<RecuperacionPasswordPacienteGeneradaDto>(
                "La cuenta del paciente se encuentra desactivada.",
                TipoErrorRecuperacionPassword.Validacion
            );
        }

        var tienePassword =
            await _userManager.HasPasswordAsync(paciente);

        if (!tienePassword)
        {
            return Error<RecuperacionPasswordPacienteGeneradaDto>(
                "La cuenta del paciente todavía no fue "
                    + "activada. Debés utilizar el flujo "
                    + "de activación.",
                TipoErrorRecuperacionPassword.Validacion
            );
        }

        if (string.IsNullOrWhiteSpace(paciente.Email))
        {
            return Error<RecuperacionPasswordPacienteGeneradaDto>(
                "El paciente no tiene un email válido asociado.",
                TipoErrorRecuperacionPassword.Validacion
            );
        }

        var enlaceRecuperacion =
      await CrearEnlaceRecuperacionAsync(
          paciente,
          PropositoRecuperacionManual
      );

        if (enlaceRecuperacion is null)
        {
            return Error<RecuperacionPasswordPacienteGeneradaDto>(
                "No se encuentra configurada una URL "
                    + "válida del frontend.",
                TipoErrorRecuperacionPassword.Interno
            );
        }

        return Exito(
            new RecuperacionPasswordPacienteGeneradaDto
            {
                PacienteId = paciente.Id,

                Email = paciente.Email,

                Telefono =
                    string.IsNullOrWhiteSpace(
                        paciente.PhoneNumber
                    )
                    ? null
                    : paciente.PhoneNumber.Trim(),

                EnlaceRecuperacion = enlaceRecuperacion
            }
        );
    }

    // ==========================================
    // RESTABLECER CONTRASEÑA
    // ==========================================

    public async Task<
        ResultadoRecuperacionPassword<bool>>
        RestablecerAsync(
            RestablecerPasswordDto dto
        )
    {
        if (
     string.IsNullOrWhiteSpace(dto.Email)
     || string.IsNullOrWhiteSpace(dto.Token)
     || dto.Token.Length > 4096
 )
        {
            return TokenInvalido();
        }

        if (string.IsNullOrWhiteSpace(dto.Password))
        {
            return Error<bool>(
                "La contraseña es obligatoria.",
                TipoErrorRecuperacionPassword.Validacion
            );
        }

        if (dto.Password != dto.ConfirmarPassword)
        {
            return Error<bool>(
                "Las contraseñas no coinciden.",
                TipoErrorRecuperacionPassword.Validacion
            );
        }

        var usuario =
            await _userManager.FindByEmailAsync(
                dto.Email.Trim().ToLowerInvariant()
            );

        if (
            usuario is null
            || (
                usuario is not Paciente
                && usuario is not Nutricionista
            )
        )
        {
            return TokenInvalido();
        }

        if (!usuario.Activo)
        {
            return TokenInvalido();
        }

        var tienePassword =
            await _userManager.HasPasswordAsync(usuario);

        if (!tienePassword)
        {
            return TokenInvalido();
        }

        // ==========================================
        // DECODIFICAR TOKEN
        // ==========================================

        string tokenIdentity;

        try
        {
            var bytes =
                WebEncoders.Base64UrlDecode(
                    dto.Token.Trim()
                );

            tokenIdentity =
                Encoding.UTF8.GetString(bytes);
        }
        catch (FormatException)
        {
            return TokenInvalido();
        }

        // ==========================================
        // RESET PASSWORD
        // ==========================================

        // ==========================================
        // VALIDAR RECUPERACIÓN AUTOMÁTICA
        // ==========================================

        var recuperacionAutomatica =
            await _userManager.IsEmailConfirmedAsync(usuario)
            && await _userManager.VerifyUserTokenAsync(
                usuario,
                RecuperacionPasswordTokenProvider.NombreProveedor,
                PropositoRecuperacionAutomatica,
                tokenIdentity
            );

        // ==========================================
        // VALIDAR RECUPERACIÓN MANUAL
        // ==========================================

        var recuperacionManual =
            !recuperacionAutomatica
            && usuario is Paciente
            && await _userManager.VerifyUserTokenAsync(
                usuario,
                RecuperacionPasswordTokenProvider.NombreProveedor,
                PropositoRecuperacionManual,
                tokenIdentity
            );

        if (!recuperacionAutomatica && !recuperacionManual)
        {
            return TokenInvalido();
        }

        // ==========================================
        // RESTABLECER MEDIANTE IDENTITY
        // ==========================================

        var tokenRestablecimiento =
            await _userManager
                .GeneratePasswordResetTokenAsync(usuario);

        var resultado =
            await _userManager.ResetPasswordAsync(
                usuario,
                tokenRestablecimiento,
                dto.Password
            );

        if (!resultado.Succeeded)
        {
            var tokenIncorrecto =
                resultado.Errors.Any(e =>
                    e.Code.Contains(
                        "Token",
                        StringComparison.OrdinalIgnoreCase
                    )
                );

            if (tokenIncorrecto)
            {
                return TokenInvalido();
            }

            var errores =
                resultado.Errors
                    .Select(e => e.Description)
                    .Distinct()
                    .ToList();

            var mensaje =
                errores.Count > 0
                    ? string.Join(" ", errores)
                    : "No se pudo restablecer la contraseña.";

            return Error<bool>(
                mensaje,
                TipoErrorRecuperacionPassword.Validacion
            );
        }

        return Exito(true);
    }

    // ==========================================
    // OWNERSHIP
    // ==========================================

    private async Task<Paciente?>
        ObtenerPacientePropioAsync(
            int nutricionistaId,
            int pacienteId
        )
    {
        return await _context.Pacientes
            .FirstOrDefaultAsync(p =>
                p.Id == pacienteId
                && p.NutricionistaId == nutricionistaId
            );
    }

    // ==========================================
    // TOKEN INVÁLIDO
    // ==========================================

    private static ResultadoRecuperacionPassword<bool>
        TokenInvalido()
    {
        return Error<bool>(
            "El enlace de recuperación no es válido "
                + "o ya venció.",
            TipoErrorRecuperacionPassword.TokenInvalido
        );
    }

    // ==========================================
    // RESPUESTAS
    // ==========================================

    private static ResultadoRecuperacionPassword<T>
        Exito<T>(T datos)
    {
        return new ResultadoRecuperacionPassword<T>
        {
            Exitoso = true,

            Datos = datos,

            TipoError =
                TipoErrorRecuperacionPassword.Ninguno
        };
    }

    private static ResultadoRecuperacionPassword<T>
        Error<T>(
            string mensaje,
            TipoErrorRecuperacionPassword tipo
        )
    {
        return new ResultadoRecuperacionPassword<T>
        {
            Exitoso = false,

            Error = mensaje,

            TipoError = tipo
        };
    }
}