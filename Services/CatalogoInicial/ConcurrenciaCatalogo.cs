using System.Data;
using Microsoft.EntityFrameworkCore;
using NutriApp.Data;

namespace NutriApi.Services.CatalogoInicial;

internal static class ConcurrenciaCatalogo
{
    private const int EspacioBloqueosCatalogo = 603214;

    internal static Task<T> EjecutarAsync<T>(
        NutriAppDbContext context,
        int nutricionistaId,
        Func<CancellationToken, Task<T>> operacion,
        CancellationToken cancellationToken
    )
    {
        return context.Database.CreateExecutionStrategy().ExecuteAsync(async token =>
        {
            context.ChangeTracker.Clear();

            await using var transaccion = context.Database.IsRelational()
                ? await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token)
                : null;

            if (transaccion is not null)
            {
                await context.Database.ExecuteSqlInterpolatedAsync(
                    $"SELECT pg_advisory_xact_lock({EspacioBloqueosCatalogo}, {nutricionistaId})",
                    token
                );
            }

            var resultado = await operacion(token);

            if (transaccion is not null)
            {
                await transaccion.CommitAsync(token);
            }

            return resultado;
        }, cancellationToken);
    }
}
