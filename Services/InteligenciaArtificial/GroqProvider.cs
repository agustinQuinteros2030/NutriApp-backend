using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.Options;
using NutriApi.Configuracion;

namespace NutriApi.Services.InteligenciaArtificial;

public sealed class GroqProvider : IProveedorIA
{
    private const int MaxBytesSolicitud = 65536;

    private readonly HttpClient _httpClient;
    private readonly InteligenciaArtificialOpciones _opciones;

    public GroqProvider(
        HttpClient httpClient,
        IOptions<InteligenciaArtificialOpciones> opciones
    )
    {
        _httpClient = httpClient;
        _opciones = opciones.Value;
    }

    public EstadoProveedorIA DisponibilidadLocal => !_opciones.Habilitada
        ? EstadoProveedorIA.Deshabilitado
        : string.IsNullOrWhiteSpace(_opciones.ApiKey) ? EstadoProveedorIA.ProveedorNoDisponible : EstadoProveedorIA.Exito;

    public async Task<ResultadoProveedorIA> GenerarAsync(
        SolicitudProveedorIA solicitud,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var disponibilidad = DisponibilidadLocal;
        if (disponibilidad != EstadoProveedorIA.Exito)
        {
            return new(disponibilidad) { SolicitudEnviada = false };
        }

        if (string.IsNullOrWhiteSpace(solicitud.Instrucciones)
            || string.IsNullOrWhiteSpace(solicitud.Contexto)
            || solicitud.EsquemaJson.ValueKind != JsonValueKind.Object)
        {
            return new(EstadoProveedorIA.SolicitudInvalida) { SolicitudEnviada = false };
        }

        var payload = new
        {
            model = _opciones.Modelo,

            messages = new[]
            {
                new
                {
                    role = "system",
                    content = solicitud.Instrucciones
                },
                new
                {
                    role = "user",
                    content = solicitud.Contexto
                }
            },

            max_completion_tokens = _opciones.MaxTokensSalida,

            stream = false,

            response_format = new
            {
                type = "json_schema",

                json_schema = new
                {
                    name = "respuesta_thresh",
                    strict = true,
                    schema = solicitud.EsquemaJson
                }
            }
        };

        var bytes = JsonSerializer.SerializeToUtf8Bytes(payload);

        if (bytes.Length > MaxBytesSolicitud)
        {
            return new(EstadoProveedorIA.SolicitudInvalida) { SolicitudEnviada = false };
        }

        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            "chat/completions"
        );

        request.Headers.Authorization =
            new AuthenticationHeaderValue(
                "Bearer",
                _opciones.ApiKey
            );

        request.Content = new ByteArrayContent(bytes);

        request.Content.Headers.ContentType =
            new MediaTypeHeaderValue("application/json");

        try
        {
            using var response = await _httpClient.SendAsync(
                request,
                HttpCompletionOption.ResponseContentRead,
                cancellationToken
            );

            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                return new(EstadoProveedorIA.LimiteAlcanzado);
            }

            if (!response.IsSuccessStatusCode)
            {
                return new(EstadoProveedorIA.ProveedorNoDisponible);
            }

            var json = await response.Content.ReadAsStringAsync(
                cancellationToken
            );

            return InterpretarRespuesta(json);
        }
        catch (OperationCanceledException)
            when (!cancellationToken.IsCancellationRequested)
        {
            return new(EstadoProveedorIA.Timeout);
        }
        catch (HttpRequestException)
        {
            return new(EstadoProveedorIA.ProveedorNoDisponible);
        }
        catch (JsonException)
        {
            return new(EstadoProveedorIA.RespuestaInvalida);
        }
    }

    private static ResultadoProveedorIA InterpretarRespuesta(
        string json
    )
    {
        using var documento = JsonDocument.Parse(
            json,
            new JsonDocumentOptions
            {
                MaxDepth = 32
            }
        );

        var root = documento.RootElement;

        if (root.ValueKind != JsonValueKind.Object)
        {
            return new(EstadoProveedorIA.RespuestaInvalida);
        }

        int? tokensEntrada = null;
        int? tokensSalida = null;

        if (root.TryGetProperty("usage", out var usage))
        {
            tokensEntrada = ObtenerEntero(usage, "prompt_tokens");

            tokensSalida = ObtenerEntero(
                usage,
                "completion_tokens"
            );
        }

        var respuestaInvalida = new ResultadoProveedorIA(
            EstadoProveedorIA.RespuestaInvalida,
            TokensEntrada: tokensEntrada,
            TokensSalida: tokensSalida
        );

        if (!root.TryGetProperty("choices", out var choices)
            || choices.ValueKind != JsonValueKind.Array
            || choices.GetArrayLength() != 1)
        {
            return respuestaInvalida;
        }

        var choice = choices[0];

        if (choice.ValueKind != JsonValueKind.Object
            || !choice.TryGetProperty("finish_reason", out var motivo)
            || motivo.ValueKind != JsonValueKind.String
            || motivo.GetString() != "stop"
            || !choice.TryGetProperty("message", out var message)
            || message.ValueKind != JsonValueKind.Object)
        {
            return respuestaInvalida;
        }

        if (message.TryGetProperty("refusal", out var refusal)
            && refusal.ValueKind != JsonValueKind.Null)
        {
            return respuestaInvalida;
        }

        if (!message.TryGetProperty("content", out var content)
            || content.ValueKind != JsonValueKind.String)
        {
            return respuestaInvalida;
        }

        var contenido = content.GetString();

        if (string.IsNullOrWhiteSpace(contenido))
        {
            return respuestaInvalida;
        }

        try
        {
            using var propuesta = JsonDocument.Parse(
                contenido,
                new JsonDocumentOptions
                {
                    MaxDepth = 24
                }
            );

            if (propuesta.RootElement.ValueKind != JsonValueKind.Object)
            {
                return respuestaInvalida;
            }
        }
        catch (JsonException)
        {
            return respuestaInvalida;
        }

        return new ResultadoProveedorIA(
            EstadoProveedorIA.Exito,
            contenido,
            tokensEntrada,
            tokensSalida
        );
    }

    private static int? ObtenerEntero(
        JsonElement elemento,
        string propiedad
    )
    {
        if (elemento.ValueKind == JsonValueKind.Object
            && elemento.TryGetProperty(propiedad, out var valor)
            && valor.ValueKind == JsonValueKind.Number
            && valor.TryGetInt32(out var numero)
            && numero >= 0)
        {
            return numero;
        }

        return null;
    }
}
