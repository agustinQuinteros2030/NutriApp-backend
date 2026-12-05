using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NutriApi.Configuracion;
using NutriApp.Data;

namespace NutriApi.Services.Email;

public sealed class PresupuestoEmailService
{
    private readonly IServiceScopeFactory _scopeFactory;

    private readonly EmailOpciones _opciones;

    private readonly ILogger<PresupuestoEmailService>
        _logger;

    public PresupuestoEmailService(
        IServiceScopeFactory scopeFactory,
        IOptions<EmailOpciones> opciones,
        ILogger<PresupuestoEmailService> logger
    )
    {
        _scopeFactory = scopeFactory;

        _opciones = opciones.Value;

        _logger = logger;
    }

    public async Task<bool> IntentarReservarAsync(
        CancellationToken cancellationToken = default
    )
    {
        var limite = _opciones.LimiteDiarioIntentos;

        if (limite <= 0)
        {
            return false;
        }

        try
        {
            await using var scope =
                _scopeFactory.CreateAsyncScope();

            var context = scope.ServiceProvider
                .GetRequiredService<NutriAppDbContext>();

            var filas = await context.Database
                .ExecuteSqlInterpolatedAsync(
                    $"""
                    INSERT INTO public."ConsumosEmailDiarios"
                    AS consumo
                    (
                        "FechaUtc",
                        "CantidadIntentos",
                        "FechaActualizacionUtc"
                    )
                    VALUES
                    (
                        (CURRENT_TIMESTAMP AT TIME ZONE 'UTC')::date,
                        1,
                        CURRENT_TIMESTAMP
                    )
                    ON CONFLICT ("FechaUtc")
                    DO UPDATE SET
                        "CantidadIntentos" =
                            consumo."CantidadIntentos" + 1,

                        "FechaActualizacionUtc" =
                            CURRENT_TIMESTAMP

                    WHERE consumo."CantidadIntentos" < {limite}
                    """,
                    cancellationToken
                );

            if (filas != 1)
            {
                _logger.LogWarning(
                    "Se alcanzó el presupuesto diario "
                    + "de correos electrónicos."
                );

                return false;
            }

            return true;
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(
                "No se pudo reservar presupuesto de correo. "
                + "Tipo: {Tipo}.",
                ex.GetType().Name
            );

            return false;
        }
    }
}