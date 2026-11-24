using Microsoft.EntityFrameworkCore;
using Npgsql;
using NutriApp.Data;

namespace NutriApi.Services.Dietas;

internal static class ConcurrenciaDietaPaciente
{
    private const int EspacioBloqueosDietas = 603212;

    public static async Task BloquearPacienteAsync(NutriAppDbContext context, int pacienteId)
    {
        if (context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException(
                "La operación requiere una transacción de PostgreSQL."
            );
        }

        await context.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock({EspacioBloqueosDietas}, {pacienteId})"
        );
    }

    public static async Task<int> ObtenerSiguienteVersionAsync(
        NutriAppDbContext context,
        int pacienteId
    )
    {
        await BloquearPacienteAsync(context, pacienteId);

        var ultimaVersion =
            await context
                .Dietas.Where(d => d.PacienteId == pacienteId)
                .Select(d => (int?)d.Version)
                .MaxAsync()
            ?? 0;

        return checked(ultimaVersion + 1);
    }

    public static bool EsVersionDuplicada(DbUpdateException excepcion)
    {
        return excepcion.InnerException is PostgresException postgres
            && postgres.SqlState == PostgresErrorCodes.UniqueViolation
            && postgres.ConstraintName == "UX_Dietas_Paciente_Version";
    }
}
