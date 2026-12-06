using Microsoft.EntityFrameworkCore;
using NutriApp.Data;

namespace NutriApi.Services.Pagos;

internal static class ConcurrenciaCobrosPaciente
{
    private const int EspacioBloqueosCobros = 603213;

    public static async Task<T> EjecutarAsync<T>(
        NutriAppDbContext context,
        int nutricionistaId,
        int pacienteId,
        Func<T> pacienteNoEncontrado,
        Func<Task<T>> operacion
    )
    {
        var estrategia =
            context.Database.CreateExecutionStrategy();

        return await estrategia.ExecuteAsync(async () =>
        {
            context.ChangeTracker.Clear();

            var pacientePertenece = await context
                .Pacientes.AsNoTracking()
                .AnyAsync(p =>
                    p.Id == pacienteId
                    && p.NutricionistaId == nutricionistaId
                );

            if (!pacientePertenece)
            {
                return pacienteNoEncontrado();
            }

            await using var transaccion =
                await context.Database.BeginTransactionAsync();

            await context.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT pg_advisory_xact_lock({EspacioBloqueosCobros}, {pacienteId})"
            );

            var resultado = await operacion();

            await transaccion.CommitAsync();

            return resultado;
        });
    }
}