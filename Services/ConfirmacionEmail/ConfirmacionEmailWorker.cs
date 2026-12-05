using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace NutriApi.Services.ConfirmacionEmail;

public sealed class ConfirmacionEmailWorker
    : BackgroundService
{
    private readonly ColaConfirmacionEmail _cola;

    private readonly IServiceScopeFactory _scopeFactory;

    private readonly ILogger<ConfirmacionEmailWorker> _logger;

    public ConfirmacionEmailWorker(
        ColaConfirmacionEmail cola,
        IServiceScopeFactory scopeFactory,
        ILogger<ConfirmacionEmailWorker> logger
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
                var usuarioId in _cola.LeerAsync(stoppingToken)
            )
            {
                try
                {
                    await using var scope =
                        _scopeFactory.CreateAsyncScope();

                    var servicio = scope.ServiceProvider
                        .GetRequiredService<IConfirmacionEmailService>();

                    using var timeout =
                        CancellationTokenSource
                            .CreateLinkedTokenSource(stoppingToken);

                    timeout.CancelAfter(
                        TimeSpan.FromSeconds(25)
                    );

                    var resultado =
                        await servicio.SolicitarAsync(
                            usuarioId,
                            timeout.Token
                        );

                    _logger.LogInformation(
                        "Confirmación automática de correo. "
                        + "Resultado: {Resultado}.",
                        resultado
                    );
                }
                catch (OperationCanceledException)
                    when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (OperationCanceledException)
                {
                    _logger.LogWarning(
                        "El procesamiento de confirmación "
                        + "superó el tiempo permitido."
                    );
                }
                catch (Exception ex)
                {
                    _logger.LogError(
                        "Error en confirmación automática: {Tipo}.",
                        ex.GetType().Name
                    );
                }
            }
        }
        catch (OperationCanceledException)
            when (stoppingToken.IsCancellationRequested)
        {
            // Apagado normal del backend.
        }
    }
}