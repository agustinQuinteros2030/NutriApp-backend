using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using NutriApi.Configuracion;
using NutriApi.DTOs.ActivacionCuenta;
using NutriApi.Services.Email;
using NutriApi.Services.ConfirmacionEmail;
using NutriApp.Data;
using NutriApp.Models.Usuarios;

namespace NutriApi.Services.ActivacionCuenta;

public class ActivacionCuentaService
    : IActivacionCuentaService
{
    private const string PropositoActivacion =
        "THRESH.ActivacionCuenta.v1";

    private readonly NutriAppDbContext _context;

    private readonly UserManager<UsuarioAplicacion> _userManager;

    private readonly AplicacionOpciones _aplicacionOpciones;

    private readonly IEmailService _emailService;

    private readonly ColaConfirmacionEmail _colaConfirmacionEmail;

    public ActivacionCuentaService(
        NutriAppDbContext context,
        UserManager<UsuarioAplicacion> userManager,
        IOptions<AplicacionOpciones> aplicacionOpciones,
        IEmailService emailService,
        ColaConfirmacionEmail colaConfirmacionEmail
    )
    {
        _context = context;
        _userManager = userManager;
        _aplicacionOpciones = aplicacionOpciones.Value;
        _emailService = emailService;
        _colaConfirmacionEmail = colaConfirmacionEmail;
    }

    // ==========================================
    // ESTADO DE ACTIVACIÓN
    // ==========================================

    public async Task<
        ResultadoActivacionCuenta<EstadoActivacionCuentaDto>>
        ObtenerEstadoAsync(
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
            return Error<EstadoActivacionCuentaDto>(
                "Paciente no encontrado.",
                TipoErrorActivacionCuenta.NoEncontrado
            );
        }

        var cuentaActivada =
            await _userManager.HasPasswordAsync(paciente);

        return Exito(
            new EstadoActivacionCuentaDto
            {
                PacienteId = paciente.Id,
                Email = paciente.Email ?? string.Empty,
                CuentaActivada = cuentaActivada
            }
        );
    }

    // ==========================================
    // GENERAR ACTIVACIÓN
    // ==========================================

    public async Task<
    ResultadoActivacionCuenta<ActivacionCuentaGeneradaDto>>
    GenerarActivacionAsync(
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
            return Error<ActivacionCuentaGeneradaDto>(
                "Paciente no encontrado.",
                TipoErrorActivacionCuenta.NoEncontrado
            );
        }

        if (!paciente.Activo)
        {
            return Error<ActivacionCuentaGeneradaDto>(
                "La cuenta del paciente se encuentra desactivada.",
                TipoErrorActivacionCuenta.Validacion
            );
        }

        var cuentaActivada =
            await _userManager.HasPasswordAsync(paciente);

        if (cuentaActivada)
        {
            return Error<ActivacionCuentaGeneradaDto>(
                "La cuenta del paciente ya se encuentra activada.",
                TipoErrorActivacionCuenta.Validacion
            );
        }

        if (string.IsNullOrWhiteSpace(paciente.Email))
        {
            return Error<ActivacionCuentaGeneradaDto>(
                "El paciente no tiene un email válido asociado.",
                TipoErrorActivacionCuenta.Validacion
            );
        }

        // ==========================================
        // VALIDAR URL DEL FRONTEND
        // ==========================================

        var frontendUrl =
            _aplicacionOpciones.FrontendUrl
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
                    uri.Scheme == Uri.UriSchemeHttp
                    && uri.IsLoopback
                )
            )
        )
        {
            return Error<ActivacionCuentaGeneradaDto>(
                "No se encuentra configurada una URL "
                    + "válida del frontend.",
                TipoErrorActivacionCuenta.ErrorInterno
            );
        }

        // ==========================================
        // TOKEN ESPECÍFICO DE ACTIVACIÓN
        // ==========================================

        var tokenIdentity =
            await _userManager.GenerateUserTokenAsync(
                paciente,
                TokenOptions.DefaultProvider,
                PropositoActivacion
            );

        var tokenCodificado =
            WebEncoders.Base64UrlEncode(
                Encoding.UTF8.GetBytes(tokenIdentity)
            );

        var emailCodificado =
            Uri.EscapeDataString(paciente.Email);

        var tokenUrl =
            Uri.EscapeDataString(tokenCodificado);

        // ==========================================
        // ENLACE MEDIANTE FRAGMENTO
        // ==========================================

        var enlaceActivacion =
            $"{frontendUrl}/activar-cuenta"
            + $"#email={emailCodificado}"
            + $"&token={tokenUrl}";

        return Exito(
            new ActivacionCuentaGeneradaDto
            {
                PacienteId = paciente.Id,

                Email = paciente.Email,

                Telefono =
                    string.IsNullOrWhiteSpace(
                        paciente.PhoneNumber
                    )
                    ? null
                    : paciente.PhoneNumber.Trim(),

                CuentaActivada = false,

                EnlaceActivacion = enlaceActivacion
            }
        );
    }

    // ==========================================
    // ENVIAR ACTIVACIÓN POR EMAIL
    // ==========================================

    public async Task<ResultadoActivacionCuenta<bool>>
        EnviarActivacionEmailAsync(
            int nutricionistaId,
            int pacienteId,
            CancellationToken cancellationToken = default
        )
    {
        var activacion =
            await GenerarActivacionAsync(
                nutricionistaId,
                pacienteId
            );

        if (
            !activacion.Exitoso
            || activacion.Datos is null
        )
        {
            return Error<bool>(
                activacion.Error
                    ?? "No se pudo generar el enlace de activación.",
                activacion.TipoError
            );
        }

        var datos = activacion.Datos;

        var contenidoHtml =
            PlantillasEmail.ActivacionCuenta(
                datos.EnlaceActivacion
            );

        var resultadoEmail =
            await _emailService.EnviarAsync(
                datos.Email,
                "Activá tu cuenta en THRESH",
                contenidoHtml,
                cancellationToken
            );

        return resultadoEmail switch
        {
            ResultadoEnvioEmail.Aceptado =>
                Exito(true),

            ResultadoEnvioEmail.NoConfigurado =>
                Error<bool>(
                    "El servicio de correo no está disponible.",
                    TipoErrorActivacionCuenta.ServicioEmail
                ),

            ResultadoEnvioEmail.Rechazado =>
                Error<bool>(
                    "No se pudo enviar el correo de activación. "
                        + "Podés compartir el enlace manualmente.",
                    TipoErrorActivacionCuenta.ServicioEmail
                ),

            _ => Error<bool>(
                "No se pudo confirmar el envío del correo. "
                    + "Es posible que el paciente lo haya recibido.",
                TipoErrorActivacionCuenta.ServicioEmail
            )
        };
    }

    // ==========================================
    // ACTIVAR CUENTA
    // ==========================================

    public async Task<ResultadoActivacionCuenta<bool>>
        ActivarCuentaAsync(
            ActivarCuentaDto dto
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
                TipoErrorActivacionCuenta.Validacion
            );
        }

        if (dto.Password != dto.ConfirmarPassword)
        {
            return Error<bool>(
                "Las contraseñas no coinciden.",
                TipoErrorActivacionCuenta.Validacion
            );
        }

        var usuario =
            await _userManager.FindByEmailAsync(
                dto.Email.Trim().ToLowerInvariant()
            );

        if (usuario is not Paciente paciente)
        {
            return TokenInvalido();
        }

        if (!paciente.Activo)
        {
            return TokenInvalido();
        }

        var cuentaActivada =
            await _userManager.HasPasswordAsync(paciente);

        if (cuentaActivada)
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
        // VALIDAR PROPÓSITO DE ACTIVACIÓN
        // ==========================================

        var tokenValido =
            await _userManager.VerifyUserTokenAsync(
                paciente,
                TokenOptions.DefaultProvider,
                PropositoActivacion,
                tokenIdentity
            );

        if (!tokenValido)
        {
            return TokenInvalido();
        }

        // ==========================================
        // ESTABLECER PRIMERA CONTRASEÑA
        // ==========================================

        var resultado =
            await _userManager.AddPasswordAsync(
                paciente,
                dto.Password
            );

        if (!resultado.Succeeded)
        {
            var errores =
                resultado.Errors
                    .Select(e => e.Description)
                    .Distinct()
                    .ToList();

            var mensaje =
                errores.Count > 0
                    ? string.Join(" ", errores)
                    : "No se pudo establecer la contraseña.";

            return Error<bool>(
                mensaje,
                TipoErrorActivacionCuenta.Validacion
            );
        }

        // ==========================================
        // VERIFICACIÓN AUTOMÁTICA DE EMAIL
        // ==========================================

        _colaConfirmacionEmail.Encolar(
            paciente.Id
        );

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

    private static ResultadoActivacionCuenta<bool>
        TokenInvalido()
    {
        return Error<bool>(
            "El enlace de activación no es válido "
                + "o ha expirado.",
            TipoErrorActivacionCuenta.TokenInvalido
        );
    }

    // ==========================================
    // RESPUESTAS
    // ==========================================

    private static ResultadoActivacionCuenta<T>
        Exito<T>(T datos)
    {
        return new ResultadoActivacionCuenta<T>
        {
            Exitoso = true,
            Datos = datos,
            TipoError = TipoErrorActivacionCuenta.Ninguno
        };
    }

    private static ResultadoActivacionCuenta<T>
        Error<T>(
            string mensaje,
            TipoErrorActivacionCuenta tipo
        )
    {
        return new ResultadoActivacionCuenta<T>
        {
            Exitoso = false,
            Error = mensaje,
            TipoError = tipo
        };
    }
}