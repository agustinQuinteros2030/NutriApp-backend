using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace NutriApi.Services.Pagos;

public sealed class RecordatorioCuotaWorker
    : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;

    private readonly ILogger<RecordatorioCuotaWorker> _logger;

    public RecordatorioCuotaWorker(
        IServiceScopeFactory scopeFactory,
        ILogger<RecordatorioCuotaWorker> logger
    )
    {
        _scopeFactory = scopeFactory;

        _logger = logger;
    }

    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken
    )
    {
        using var timer = new PeriodicTimer(
      TimeSpan.FromHours(6)
  );

        try
        {
            do
            {
                try
                {
                    await using var scope =
                        _scopeFactory.CreateAsyncScope();

                    var servicio = scope.ServiceProvider
                        .GetRequiredService<
                            RecordatorioCuotaService
                        >();

                    await servicio.ProcesarAsync(
                        stoppingToken
                    );
                }
                catch (OperationCanceledException)
                    when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (PostgresException ex)
                {
                    _logger.LogError(
                        "Error PostgreSQL en el worker de recordatorios. "
                        + "SQLState: {SqlState}. "
                        + "Tabla: {Tabla}. "
                        + "Columna: {Columna}. "
                        + "Restricción: {Restriccion}.",
                        ex.SqlState,
                        ex.TableName,
                        ex.ColumnName,
                        ex.ConstraintName
                    );
                }
                catch (Exception ex)
                {
                    _logger.LogError(
                        "Error en el worker de recordatorios: {Tipo}.",
                        ex.GetType().Name
                    );
                }
            }
            while (
                await timer.WaitForNextTickAsync(
                    stoppingToken
                )
            );
        }
        catch (OperationCanceledException)
            when (stoppingToken.IsCancellationRequested)
        {
            // Apagado normal.
        }
    }
}