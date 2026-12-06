using NutriApi.Services.Dietas;

public class ActivacionProgramadaDietasWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;

    private readonly ILogger<ActivacionProgramadaDietasWorker> _logger;

    public ActivacionProgramadaDietasWorker(
        IServiceScopeFactory scopeFactory,
        ILogger<ActivacionProgramadaDietasWorker> logger
    )
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken
    )
    {
        _logger.LogInformation(
            "Worker de activación programada de dietas iniciado."
        );

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await using var scope =
                        _scopeFactory.CreateAsyncScope();

                    var dietaService = scope.ServiceProvider
                        .GetRequiredService<IDietaService>();

                    var cantidad = await dietaService
                        .ProcesarActivacionesProgramadasAsync(
                            stoppingToken
                        );

                    if (cantidad > 0)
                    {
                        _logger.LogInformation(
                            "Se activaron {Cantidad} dietas programadas.",
                            cantidad
                        );
                    }
                }
                catch (OperationCanceledException)
                    when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(
                        ex,
                        "Error procesando activaciones programadas."
                    );
                }

                await Task.Delay(
                    TimeSpan.FromMinutes(15),
                    stoppingToken
                );
            }
        }
        catch (OperationCanceledException)
            when (stoppingToken.IsCancellationRequested)
        {
            // Apagado normal del servicio.
        }
        finally
        {
            _logger.LogInformation(
                "Worker de activación programada de dietas detenido."
            );
        }
    }
}