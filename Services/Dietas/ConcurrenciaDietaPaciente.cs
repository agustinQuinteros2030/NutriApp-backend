using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using NutriApp.Data;

namespace NutriApi.Services.Dietas;

internal static class ConcurrenciaDietaPaciente
{
    private const int EspacioBloqueosDietas = 603212;

    public static async Task BloquearPacienteAsync(
        NutriAppDbContext context,
        int pacienteId,
        CancellationToken cancellationToken = default
    )
    {
        if (context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException(
                "La operación requiere una transacción de PostgreSQL."
            );
        }

        await context.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock({EspacioBloqueosDietas}, {pacienteId})",
            cancellationToken
        );
    }

    public static async Task<int> ObtenerSiguienteVersionAsync(
        NutriAppDbContext context,
        int pacienteId,
        CancellationToken cancellationToken = default
    )
    {
        await BloquearPacienteAsync(
            context,
            pacienteId,
            cancellationToken
        );

        return await ObtenerSiguienteVersionConPacienteBloqueadoAsync(context, pacienteId, cancellationToken);
    }

    internal static async Task<int> ObtenerSiguienteVersionConPacienteBloqueadoAsync(
        NutriAppDbContext context,
        int pacienteId,
        CancellationToken cancellationToken
    )
    {
        var ultimaVersion =
            await context
                .Dietas.Where(d => d.PacienteId == pacienteId)
                .Select(d => (int?)d.Version)
                .MaxAsync(cancellationToken)
            ?? 0;

        return checked(ultimaVersion + 1);
    }

    public static bool EsVersionDuplicada(
        DbUpdateException excepcion
    )
    {
        return excepcion.InnerException is PostgresException postgres
            && postgres.SqlState == PostgresErrorCodes.UniqueViolation
            && postgres.ConstraintName == "UX_Dietas_Paciente_Version";
    }

    internal static Task<ResultadoDieta<T>> EjecutarCambioContenidoAsync<T>(
        NutriAppDbContext context, int nutricionistaId, int pacienteId, int dietaId,
        string mensajeNoEncontrado, Func<SnapshotNutricionalDieta?, Task<ResultadoDieta<T>>> operacion) =>
        EjecutarModificacionAsync(context, nutricionistaId, pacienteId, mensajeNoEncontrado, async () =>
        {
            var servicio = new SnapshotNutricionalDietaService(context, TimeProvider.System);
            var previa = await servicio.AntesDeEditarAsync(nutricionistaId, pacienteId, dietaId);
            var resultado = await operacion(previa);
            if (resultado.Exitoso && previa is not null)
                await servicio.SincronizarAsync(nutricionistaId, pacienteId, dietaId, previa);
            return resultado;
        });

    public static async Task<ResultadoDieta<T>> EjecutarModificacionAsync<T>(
    NutriAppDbContext context,
    int nutricionistaId,
    int pacienteId,
    string mensajeNoEncontrado,
    Func<Task<ResultadoDieta<T>>> operacion
)
    {
        var estrategia = context.Database.CreateExecutionStrategy();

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
                return new ResultadoDieta<T>
                {
                    Exitoso = false,
                    Error = mensajeNoEncontrado,
                    TipoError = TipoErrorDieta.NoEncontrado,
                };
            }

            await using var transaccion = await IniciarTransaccionPacienteAsync(context, pacienteId);

            var resultado = await operacion();

            if (!resultado.Exitoso)
            {
                return resultado;
            }

            if (transaccion is not null)
            {
                await transaccion.CommitAsync();
            }

            return resultado;
        });
    }

    internal static async Task<IDbContextTransaction?> IniciarTransaccionPacienteAsync(
        NutriAppDbContext context,
        int pacienteId,
        CancellationToken cancellationToken = default,
        System.Data.IsolationLevel aislamiento = System.Data.IsolationLevel.Unspecified
    )
    {
        if (!context.Database.IsRelational())
        {
            return null;
        }

        var transaccion = await context.Database.BeginTransactionAsync(aislamiento, cancellationToken);
        try
        {
            await BloquearPacienteAsync(context, pacienteId, cancellationToken);
            return transaccion;
        }
        catch
        {
            await transaccion.DisposeAsync();
            throw;
        }
    }

    internal static Task BloquearAlimentosAsync(
        NutriAppDbContext context, int nutricionistaId, int[] ids, CancellationToken cancellationToken = default
    )
    {
        if (!context.Database.IsRelational() || ids.Length == 0)
        {
            return Task.CompletedTask;
        }

        return context.Database.ExecuteSqlInterpolatedAsync($"""
            SELECT "Id" FROM "Alimentos"
            WHERE "NutricionistaId" = {nutricionistaId} AND "Id" = ANY({ids})
            ORDER BY "Id"
            FOR SHARE
            """, cancellationToken);
    }

    public static async Task<T> LeerInstantaneaAsync<T>(
        NutriAppDbContext context,
        Func<Task<T>> lectura,
        CancellationToken cancellationToken = default
    )
    {
        if (!context.Database.IsRelational() || context.Database.CurrentTransaction is not null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return await lectura();
        }

        var estrategia = context.Database.CreateExecutionStrategy();

        return await estrategia.ExecuteAsync(async token =>
        {
            await using var transaccion =
                await context.Database.BeginTransactionAsync(
                    System.Data.IsolationLevel.RepeatableRead,
                    token
                );

            var resultado = await lectura();

            await transaccion.CommitAsync(token);

            return resultado;
        }, cancellationToken);
    }
}
