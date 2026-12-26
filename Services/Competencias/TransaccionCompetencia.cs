using Microsoft.EntityFrameworkCore;
using NutriApp.Data;

namespace NutriApi.Services.Competencias;

internal static class TransaccionCompetencia
{
    // El alta necesita el ID generado antes de crear el aviso. ExecuteUpdate también
    // se ejecuta de inmediato, por lo que ambos pasos deben compartir la transacción.
    internal static Task<T> EjecutarAsync<T>(
        NutriAppDbContext context, Func<Task<T>> operacion, Func<T, bool> confirmar)
    {
        if (!context.Database.IsRelational() || context.Database.CurrentTransaction is not null)
            return operacion();

        return context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            context.ChangeTracker.Clear();
            await using var transaccion = await context.Database.BeginTransactionAsync();
            try
            {
                var resultado = await operacion();
                if (confirmar(resultado))
                    await transaccion.CommitAsync();
                else
                    context.ChangeTracker.Clear();
                return resultado;
            }
            catch
            {
                context.ChangeTracker.Clear();
                throw;
            }
        });
    }
}
