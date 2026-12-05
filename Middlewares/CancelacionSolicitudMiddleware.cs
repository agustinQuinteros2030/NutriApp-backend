using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace NutriApi.Middlewares;

public class CancelacionSolicitudMiddleware
{
    private readonly RequestDelegate _next;

    private readonly ILogger<CancelacionSolicitudMiddleware> _logger;

    public CancelacionSolicitudMiddleware(
        RequestDelegate next,
        ILogger<CancelacionSolicitudMiddleware> logger
    )
    {
        _next = next;

        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (OperationCanceledException)
            when (context.RequestAborted.IsCancellationRequested)
        {
            _logger.LogDebug(
                "Solicitud HTTP cancelada. Método: {Metodo}. TraceId: {TraceId}",
                context.Request.Method,
                context.TraceIdentifier
            );

            if (!context.Response.HasStarted)
            {
                context.Response.Clear();

                context.Response.StatusCode =
                    StatusCodes.Status499ClientClosedRequest;
            }
            else
            {
                context.Abort();
            }
        }
    }
}