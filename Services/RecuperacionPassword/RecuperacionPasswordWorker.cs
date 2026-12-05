using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace NutriApi.Services.RecuperacionPassword;

public sealed class RecuperacionPasswordWorker
    : BackgroundService
{
    private readonly ColaRecuperacionPassword _cola;

    private readonly IServiceScopeFactory _scopeFactory;

    private readonly ILogger<RecuperacionPasswordWorker> _logger;

    public RecuperacionPasswordWorker(
        ColaRecuperacionPassword cola,
        IServiceScopeFactory scopeFactory,
        ILogger<RecuperacionPasswordWorker> logger
    )
    {
        _cola = cola;

        _scopeFactory = scopeFactory;

        _logger = logger;
    }

    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken
    )
    {
        try
        {
            await foreach (
                var email in _cola.LeerAsync(stoppingToken)
            )
            {
                try
                {
                    await using var scope =
                        _scopeFactory.CreateAsyncScope();

                    var servicio = scope.ServiceProvider
                        .GetRequiredService<
                            IRecuperacionPasswordService
                        >();

                    await servicio.ProcesarSolicitudEmailAsync(
                        email,
                        stoppingToken
                    );
                }
                catch (OperationCanceledException)
                    when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(
                        "No se pudo procesar una solicitud "
                            + "de recuperación: {Tipo}.",
                        ex.GetType().Name
                    );
                }
            }
        }
        catch (OperationCanceledException)
            when (stoppingToken.IsCancellationRequested)
        {
            // Apagado normal de la aplicación.
        }
    }
}