using System.Net;
using System.Net.Http.Json;
using System.Net.Mail;
using Microsoft.Extensions.Options;
using NutriApi.Configuracion;

namespace NutriApi.Services.Email;

public class BrevoEmailService : IEmailService
{
    private readonly HttpClient _httpClient;

    private readonly EmailOpciones _opciones;

    private readonly ILogger<BrevoEmailService> _logger;
    private readonly PresupuestoEmailService _presupuesto;

    public BrevoEmailService(
        HttpClient httpClient,
        IOptions<EmailOpciones> opciones,
        ILogger<BrevoEmailService> logger,
        PresupuestoEmailService presupuesto
    )
    {
        _httpClient = httpClient;

        _opciones = opciones.Value;

        _logger = logger;

        _presupuesto = presupuesto;
    }
    public async Task<ResultadoEnvioEmail> EnviarAsync(
        string destinatario,
        string asunto,
        string contenidoHtml,
        CancellationToken cancellationToken = default
    )
    {
        // ==========================================
        // CONFIGURACIÓN
        // ==========================================

        if (
            !_opciones.Habilitado
            || string.IsNullOrWhiteSpace(_opciones.ApiKey)
            || !MailAddress.TryCreate(_opciones.FromEmail, out _)
            || string.IsNullOrWhiteSpace(_opciones.FromName)
        )
        {
            _logger.LogWarning(
                "El servicio de correo no está habilitado "
                + "o su configuración es incompleta."
            );

            return ResultadoEnvioEmail.NoConfigurado;
        }

        // ==========================================
        // VALIDAR DATOS
        // ==========================================

        if (
            !MailAddress.TryCreate(destinatario, out _)
            || string.IsNullOrWhiteSpace(asunto)
            || string.IsNullOrWhiteSpace(contenidoHtml)
        )
        {
            return ResultadoEnvioEmail.Rechazado;
        }

        // ==========================================
        // PRESUPUESTO GENERAL DE CORREOS
        // ==========================================

        if (!await _presupuesto.IntentarReservarAsync(
            cancellationToken
        ))
        {
            _logger.LogWarning(
                "Envío de correo bloqueado por el "
                + "control de presupuesto."
            );

            return ResultadoEnvioEmail.Rechazado;
        }

        // ==========================================
        // PAYLOAD BREVO
        // ==========================================

        var payload = new
        {
            sender = new
            {
                name = _opciones.FromName,
                email = _opciones.FromEmail
            },

            to = new[]
            {
                new
                {
                    email = destinatario
                }
            },

            subject = asunto,

            htmlContent = contenidoHtml
        };

        using var solicitud = new HttpRequestMessage(
            HttpMethod.Post,
            "v3/smtp/email"
        );

        solicitud.Headers.Add(
            "api-key",
            _opciones.ApiKey
        );

        solicitud.Headers.Accept.ParseAdd(
            "application/json"
        );

        solicitud.Content = JsonContent.Create(payload);

        // ==========================================
        // ENVÍO
        // ==========================================

        try
        {
            using var respuesta = await _httpClient.SendAsync(
                solicitud,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken
            );

            if (respuesta.IsSuccessStatusCode)
            {
                _logger.LogInformation(
                    "Solicitud de correo aceptada por Brevo."
                );

                return ResultadoEnvioEmail.Aceptado;
            }
            var codigo = (int)respuesta.StatusCode;

            string? codigoBrevo = null;

            try
            {
                var contenido = await respuesta.Content
                    .ReadAsStringAsync(cancellationToken);

                using var documento =
                    System.Text.Json.JsonDocument.Parse(contenido);

                if (
                    documento.RootElement.ValueKind
                        == System.Text.Json.JsonValueKind.Object
                    && documento.RootElement.TryGetProperty(
                        "code",
                        out var propiedad
                    )
                    && propiedad.ValueKind
                        == System.Text.Json.JsonValueKind.String
                )
                {
                    codigoBrevo = propiedad.GetString();
                }
            }
            catch (System.Text.Json.JsonException)
            {
                // La respuesta no contiene un JSON válido.
            }

            _logger.LogWarning(
                "Brevo respondió con HTTP {Codigo}. "
                    + "Código del proveedor: {CodigoBrevo}.",
                codigo,
                codigoBrevo ?? "No disponible"
            );

            if (
                codigo >= 400
                && codigo < 500
                && respuesta.StatusCode != HttpStatusCode.RequestTimeout
            )
            {
                return ResultadoEnvioEmail.Rechazado;
            }

            return ResultadoEnvioEmail.Incierto;
        }
        catch (HttpRequestException)
        {
            _logger.LogWarning(
                "No se pudo confirmar el envío del correo a Brevo."
            );

            return ResultadoEnvioEmail.Incierto;
        }
        catch (OperationCanceledException)
            when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(
                "Se agotó el tiempo de espera del servicio de correo."
            );

            return ResultadoEnvioEmail.Incierto;
        }
    }
}