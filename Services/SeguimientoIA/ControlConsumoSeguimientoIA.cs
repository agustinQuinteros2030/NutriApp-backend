using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using NutriApi.Configuracion;
using NutriApi.DTOs.SeguimientoSemanal;
using NutriApi.Services.InteligenciaArtificial;
using NutriApp.Data;
using NutriApp.Models.InteligenciaArtificial;

namespace NutriApi.Services.SeguimientoIA;

internal readonly record struct ClaveSolicitudSeguimientoIA(int NutricionistaId, int PacienteId, DateOnly InicioSemana, string HuellaContexto);

internal sealed record ReservaSeguimientoIA(
    EstadoAnalisisSeguimientoIA Estado, Guid? OperacionId = null, InformeSeguimientoSemanalIADto? Informe = null);

internal sealed record ContenidoInformeSeguimientoIA(
    PeriodoResumenSeguimientoDto PeriodoAnalizado, PeriodoResumenSeguimientoDto PeriodoComparacion,
    NarrativaSeguimientoIA Narrativa, IReadOnlyList<IndicadorInformeSeguimientoIADto> Indicadores);

internal sealed partial class ControlConsumoSeguimientoIA(
    NutriAppDbContext context, IOptions<SeguimientoIAOpciones> opciones, TimeProvider reloj) : IHistorialSeguimientoIAService
{
    private const long BloqueoGlobalSeguimiento = 603215000002L;
    private static readonly SemaphoreSlim BloqueoInMemory = new(1, 1);
    private static readonly JsonSerializerOptions JsonInforme = new(JsonSerializerDefaults.Web);

    internal async Task<ResultadoAnalisisSeguimientoIA?> BuscarCompatibleAsync(ClaveSolicitudSeguimientoIA clave, CancellationToken token)
    {
        var fila = await InformesAutorizados(clave.NutricionistaId, clave.PacienteId)
            .SingleOrDefaultAsync(o => o.InicioSemana == clave.InicioSemana && o.HuellaContexto == clave.HuellaContexto, token);
        return fila is null ? null : LeerInforme(fila, reutilizado: true);
    }

    internal Task<ReservaSeguimientoIA> ReservarAsync(ClaveSolicitudSeguimientoIA clave,
        PeriodoResumenSeguimientoDto periodo, PeriodoResumenSeguimientoDto comparacion, CancellationToken token)
    {
        // Una repetición de la transacción por error de conexión conserva el mismo ID de intento.
        var id = Guid.NewGuid();
        return EjecutarAtomicoAsync(async (ahora, ct) =>
        {
            if (!await PerteneceAsync(clave.NutricionistaId, clave.PacienteId, ct))
            {
                return new ReservaSeguimientoIA(EstadoAnalisisSeguimientoIA.PacienteNoEncontrado);
            }

            var coincidentes = context.OperacionesSeguimientoIA.Where(o => o.NutricionistaId == clave.NutricionistaId
                && o.PacienteId == clave.PacienteId && o.InicioSemana == clave.InicioSemana && o.HuellaContexto == clave.HuellaContexto);
            var vigente = await coincidentes.SingleOrDefaultAsync(o => o.Estado == EstadoOperacionSeguimientoIA.Pendiente
                || o.Estado == EstadoOperacionSeguimientoIA.Completada || o.Estado == EstadoOperacionSeguimientoIA.Incierta, ct);
            if (vigente is not null)
            {
                return await ResolverReservaExistenteAsync(vigente, id, ahora, ct);
            }

            var desde = ahora.AddSeconds(-opciones.Value.VentanaDuplicadosSegundos);
            if (await coincidentes.AnyAsync(o => o.Estado == EstadoOperacionSeguimientoIA.Fallida
                && o.CuentaParaCuota && o.FechaFinalizacionUtc > desde, ct))
            {
                return new ReservaSeguimientoIA(EstadoAnalisisSeguimientoIA.SolicitudRepetida);
            }

            var (inicioDia, inicioMes) = InicioVentanas(ahora);
            var contadores = await ContarConsumoAsync(clave.NutricionistaId, inicioDia, inicioMes, ct);
            var permitido = PoliticaConsumoIA.Evaluar(contadores, opciones.Value.Consumo);
            if (permitido != EstadoReservaConsumoIA.Aceptada)
            {
                return new ReservaSeguimientoIA(permitido == EstadoReservaConsumoIA.LimiteAlcanzado
                    ? EstadoAnalisisSeguimientoIA.LimiteAlcanzado : EstadoAnalisisSeguimientoIA.PersistenciaNoDisponible);
            }

            context.OperacionesSeguimientoIA.Add(new OperacionSeguimientoIA
            {
                Id = id, NutricionistaId = clave.NutricionistaId, PacienteId = clave.PacienteId, InicioSemana = clave.InicioSemana,
                HastaAnalizado = periodo.Hasta, DesdeComparacion = comparacion.Desde, HastaComparacion = comparacion.Hasta,
                HuellaContexto = clave.HuellaContexto, VersionPrompt = PromptSeguimientoIA.Version, Modelo = opciones.Value.Modelo,
                Estado = EstadoOperacionSeguimientoIA.Pendiente, FechaReservaUtc = ahora, CuentaParaCuota = true,
                ReservaHastaUtc = ahora.AddSeconds(opciones.Value.TimeoutSegundos + 60)
            });
            await context.SaveChangesAsync(ct);
            return new ReservaSeguimientoIA(EstadoAnalisisSeguimientoIA.Exito, id);
        }, token);
    }

    private async Task<ReservaSeguimientoIA> ResolverReservaExistenteAsync(
        OperacionSeguimientoIA existente, Guid id, DateTime ahora, CancellationToken token)
    {
        if (existente.Estado == EstadoOperacionSeguimientoIA.Completada)
        {
            var resultado = LeerInforme(existente, reutilizado: true);
            return new ReservaSeguimientoIA(resultado.Estado, Informe: resultado.Informe);
        }

        if (existente.Estado == EstadoOperacionSeguimientoIA.Pendiente)
        {
            if (existente.ReservaHastaUtc > ahora)
            {
                return existente.Id == id
                    ? new ReservaSeguimientoIA(EstadoAnalisisSeguimientoIA.Exito, id)
                    : new ReservaSeguimientoIA(EstadoAnalisisSeguimientoIA.SolicitudRepetida);
            }

            existente.Estado = EstadoOperacionSeguimientoIA.Incierta;
            existente.FechaFinalizacionUtc = ahora;
            await context.SaveChangesAsync(token);
        }

        return new ReservaSeguimientoIA(EstadoAnalisisSeguimientoIA.ResultadoIncierto);
    }

    internal Task<ResultadoAnalisisSeguimientoIA> FinalizarAsync(Guid id, EstadoAnalisisSeguimientoIA estado,
        bool incierta, bool cuentaParaCuota, ContenidoInformeSeguimientoIA? contenido, CancellationToken token)
    {
        var json = contenido is null ? null : JsonSerializer.Serialize(contenido, JsonInforme);
        return EjecutarAtomicoAsync(async (ahora, ct) =>
        {
            var operacion = await context.OperacionesSeguimientoIA.SingleOrDefaultAsync(o => o.Id == id, ct);
            if (operacion is null)
            {
                return new ResultadoAnalisisSeguimientoIA(EstadoAnalisisSeguimientoIA.PersistenciaNoDisponible);
            }

            var pertenece = await PerteneceAsync(operacion.NutricionistaId, operacion.PacienteId, ct);
            if (operacion.Estado == EstadoOperacionSeguimientoIA.Completada)
            {
                return pertenece ? LeerInforme(operacion, reutilizado: false) : new(EstadoAnalisisSeguimientoIA.PacienteNoEncontrado);
            }

            if (operacion.Estado == EstadoOperacionSeguimientoIA.Fallida)
            {
                return new ResultadoAnalisisSeguimientoIA(!pertenece ? EstadoAnalisisSeguimientoIA.PacienteNoEncontrado
                    : estado == EstadoAnalisisSeguimientoIA.Exito ? EstadoAnalisisSeguimientoIA.PersistenciaNoDisponible : estado);
            }

            operacion.FechaFinalizacionUtc = ahora < operacion.FechaReservaUtc ? operacion.FechaReservaUtc : ahora;
            operacion.CuentaParaCuota = cuentaParaCuota;
            if (pertenece && json is not null)
            {
                var versionAnterior = await context.OperacionesSeguimientoIA.Where(o => o.NutricionistaId == operacion.NutricionistaId
                    && o.PacienteId == operacion.PacienteId && o.InicioSemana == operacion.InicioSemana
                    && o.Estado == EstadoOperacionSeguimientoIA.Completada).MaxAsync(o => o.VersionSemana, ct);
                operacion.Estado = EstadoOperacionSeguimientoIA.Completada;
                operacion.VersionSemana = (versionAnterior ?? 0) + 1;
                operacion.InformeJson = json;
                await context.SaveChangesAsync(ct);
                return PublicarInforme(operacion, contenido!, reutilizado: false);
            }

            operacion.Estado = incierta ? EstadoOperacionSeguimientoIA.Incierta : EstadoOperacionSeguimientoIA.Fallida;
            await context.SaveChangesAsync(ct);
            return new ResultadoAnalisisSeguimientoIA(pertenece ? estado : EstadoAnalisisSeguimientoIA.PacienteNoEncontrado);
        }, token);
    }

    private async Task<T> EjecutarAtomicoAsync<T>(Func<DateTime, CancellationToken, Task<T>> accion, CancellationToken token)
    {
        if (!context.Database.IsRelational())
        {
            await BloqueoInMemory.WaitAsync(token);
            try
            {
                context.ChangeTracker.Clear();
                return await accion(reloj.GetUtcNow().UtcDateTime, token);
            }
            finally
            {
                BloqueoInMemory.Release();
            }
        }

        return await context.Database.CreateExecutionStrategy().ExecuteAsync(async ct =>
        {
            context.ChangeTracker.Clear();
            await using var transaccion = await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
            await context.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({BloqueoGlobalSeguimiento})", ct);
            var resultado = await accion(await ObtenerUtcAsync(ct), ct);
            await transaccion.CommitAsync(ct);
            return resultado;
        }, token);
    }

    private async Task<DateTime> ObtenerUtcAsync(CancellationToken token) => context.Database.IsRelational()
        ? DateTime.SpecifyKind(await context.Database.SqlQueryRaw<DateTime>("SELECT clock_timestamp() AS \"Value\"").SingleAsync(token), DateTimeKind.Utc)
        : reloj.GetUtcNow().UtcDateTime;

    private async Task<ContadoresConsumoIA> ContarConsumoAsync(int nutricionistaId, DateTime inicioDia, DateTime inicioMes, CancellationToken token)
    {
        var operacion = await context.OperacionesSeguimientoIA.AsNoTracking()
            .Where(o => o.CuentaParaCuota && o.FechaReservaUtc >= inicioMes && o.FechaReservaUtc < inicioMes.AddMonths(1))
            .GroupBy(_ => 1)
            .Select(g => new ContadoresConsumoIA(
                g.Count(o => o.NutricionistaId == nutricionistaId && o.FechaReservaUtc >= inicioDia),
                g.Count(o => o.NutricionistaId == nutricionistaId), g.Count(o => o.FechaReservaUtc >= inicioDia), g.Count(), false))
            .SingleOrDefaultAsync(token);
        return operacion ?? new ContadoresConsumoIA(0, 0, 0, 0, false);
    }

    private static (DateTime Dia, DateTime Mes) InicioVentanas(DateTime ahora) =>
        (ahora.Date, new DateTime(ahora.Year, ahora.Month, 1, 0, 0, 0, DateTimeKind.Utc));
}
