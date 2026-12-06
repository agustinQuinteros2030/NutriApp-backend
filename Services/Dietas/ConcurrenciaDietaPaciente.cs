using Microsoft.EntityFrameworkCore;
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

            await using var transaccion =
                await context.Database.BeginTransactionAsync();

            await BloquearPacienteAsync(
                context,
                pacienteId
            );

            var resultado = await operacion();

            if (!resultado.Exitoso)
            {
                return resultado;
            }

            await transaccion.CommitAsync();

            return resultado;
        });
    }

    public static async Task<T> LeerInstantaneaAsync<T>(
    NutriAppDbContext context,
    Func<Task<T>> lectura
)
    {
        var estrategia = context.Database.CreateExecutionStrategy();

        return await estrategia.ExecuteAsync(async () =>
        {
            await using var transaccion =
                await context.Database.BeginTransactionAsync(
                    System.Data.IsolationLevel.RepeatableRead
                );

            var resultado = await lectura();

            await transaccion.CommitAsync();

            return resultado;
        });
    }
}