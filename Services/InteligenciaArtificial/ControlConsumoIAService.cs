using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using NutriApi.Configuracion;
using NutriApp.Data;
using NutriApp.Models.InteligenciaArtificial;

namespace NutriApi.Services.InteligenciaArtificial;

public sealed class ControlConsumoIAService
{
    // PostgreSQL distingue los bloqueos bigint
    // de los bloqueos compuestos por dos enteros.
    //
    // Reservamos una clave específica para
    // el presupuesto global de THRESH AI.

    private const long ClaveBloqueoGlobal = 603215000001L;

    private static readonly TimeSpan DuracionReserva =
        TimeSpan.FromMinutes(10);

    private readonly IServiceScopeFactory _scopeFactory;

    private readonly ControlConsumoIAOpciones _opciones;

    private readonly ILogger<ControlConsumoIAService> _logger;

    public ControlConsumoIAService(
        IServiceScopeFactory scopeFactory,

        IOptions<ControlConsumoIAOpciones> opciones,

        ILogger<ControlConsumoIAService> logger
    )
    {
        _scopeFactory = scopeFactory;

        _opciones = opciones.Value;

        _logger = logger;
    }

    // ==========================================
    // RESERVAR GENERACION
    // ==========================================

    public async Task<ReservaConsumoIA> ReservarAsync(
    int nutricionistaId,

    int pacienteId,

    Guid claveIdempotencia,

    string hashSolicitud,

    CancellationToken cancellationToken = default
)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (nutricionistaId <= 0

            || claveIdempotencia == Guid.Empty

            || string.IsNullOrWhiteSpace(hashSolicitud)

            || hashSolicitud.Length != 64

            || !hashSolicitud.All(Uri.IsHexDigit)

            || !_opciones.EsValida()
            || pacienteId <= 0)

        {
            return new ReservaConsumoIA(
                EstadoReservaConsumoIA.NoDisponible
            );
        }

        try
        {
            await using var scope =
                _scopeFactory.CreateAsyncScope();

            var context = scope.ServiceProvider
                .GetRequiredService<NutriAppDbContext>();

            var estrategia =
                context.Database.CreateExecutionStrategy();

            return await estrategia.ExecuteAsync(
                async token =>
                {
                    context.ChangeTracker.Clear();

                    await using var transaccion =
                        await context.Database
                            .BeginTransactionAsync(token);

                    // ======================================
                    // BLOQUEO GLOBAL TRANSACCIONAL
                    // ======================================

                    await context.Database
                        .ExecuteSqlInterpolatedAsync(
                            $"""
                            SELECT pg_advisory_xact_lock(
                                {ClaveBloqueoGlobal}
                            )
                            """,

                            token
                        );

                    // ======================================
                    // VERIFICAR IDEMPOTENCIA
                    // ======================================

                    var existente = await context
                        .OperacionesGeneracionIA
                        .AsNoTracking()
                        .SingleOrDefaultAsync(
                            x =>
                                x.NutricionistaId
                                    == nutricionistaId

                                && x.ClaveIdempotencia
                                    == claveIdempotencia,

                            token
                        );

                    if (existente is not null)
                    {
                        var mismoContenido =
                            string.Equals(
                                existente.HashSolicitud,

                                hashSolicitud,

                                StringComparison.Ordinal
                            );

                        return new ReservaConsumoIA(
                            mismoContenido

                                ? EstadoReservaConsumoIA
                                    .SolicitudRepetida

                                : EstadoReservaConsumoIA
                                    .ConflictoIdempotencia,

                            existente.Id
                        );
                    }

                    // ======================================
                    // VALIDAR NUTRICIONISTA
                    // ======================================

                    var existeNutricionista =
                        await context.Nutricionistas
                            .AsNoTracking()
                            .AnyAsync(
                                n => n.Id == nutricionistaId,

                                token
                            );

                    if (!existeNutricionista)
                    {
                        return new ReservaConsumoIA(
                            EstadoReservaConsumoIA
                                .NoDisponible
                        );
                    }
                    var pacientePertenece =
                     await context.Pacientes
                     .AsNoTracking()
                     .AnyAsync(
                     p =>
                        p.Id == pacienteId

                        && p.NutricionistaId
                        == nutricionistaId,

                         token
                            );

                    if (!pacientePertenece)
                    {
                        return new ReservaConsumoIA(
                            EstadoReservaConsumoIA.NoDisponible
                        );
                    }

                    // ======================================
                    // OBTENER HORA DE POSTGRESQL
                    // ======================================

                    var ahora = await context.Database
                        .SqlQueryRaw<DateTime>(
                            """
                            SELECT clock_timestamp() AS "Value"
                            """
                        )
                        .SingleAsync(token);

                    ahora = DateTime.SpecifyKind(
                        ahora,

                        DateTimeKind.Utc
                    );

                    var inicioDia = ahora.Date;

                    var inicioMes = new DateTime(
                        ahora.Year,

                        ahora.Month,

                        1,

                        0,

                        0,

                        0,

                        DateTimeKind.Utc
                    );

                    // ======================================
                    // CONSULTAR OPERACIONES
                    // ======================================

                    var operaciones = context
                        .OperacionesGeneracionIA
                        .AsNoTracking();

                    var operacionesPropias =
                        operaciones.Where(
                            x => x.NutricionistaId
                                == nutricionistaId
                        );

                    // ======================================
                    // CONTROLAR CONCURRENCIA
                    // ======================================

                    var tieneGeneracionEnCurso =
                        await operacionesPropias.AnyAsync(
                            x =>
                                (
                                    x.Estado
                                        == EstadoOperacionGeneracionIA
                                            .Reservada

                                    || x.Estado
                                        == EstadoOperacionGeneracionIA
                                            .Incierta
                                )

                                && x.BloqueoHastaUtc > ahora,

                            token
                        );

                    if (tieneGeneracionEnCurso)
                    {
                        return new ReservaConsumoIA(
                            EstadoReservaConsumoIA
                                .GeneracionEnCurso
                        );
                    }

                    // ======================================
                    // CONSUMO INDIVIDUAL
                    // ======================================

                    var diarioNutricionista =
                        await operacionesPropias.CountAsync(
                            x =>
                                x.FechaCreacionUtc
                                    >= inicioDia,

                            token
                        );

                    var mensualNutricionista =
                        await operacionesPropias.CountAsync(
                            x =>
                                x.FechaCreacionUtc
                                    >= inicioMes,

                            token
                        );

                    // ======================================
                    // CONSUMO GLOBAL
                    // ======================================

                    var diarioGlobal =
                        await operaciones.CountAsync(
                            x =>
                                x.FechaCreacionUtc
                                    >= inicioDia,

                            token
                        );

                    var mensualGlobal =
                        await operaciones.CountAsync(
                            x =>
                                x.FechaCreacionUtc
                                    >= inicioMes,

                            token
                        );

                    var contadores =
                        new ContadoresConsumoIA(
                            diarioNutricionista,

                            mensualNutricionista,

                            diarioGlobal,

                            mensualGlobal,

                            tieneGeneracionEnCurso
                        );

                    var decision =
                        PoliticaConsumoIA.Evaluar(
                            contadores,

                            _opciones
                        );

                    if (decision
                        != EstadoReservaConsumoIA.Aceptada)
                    {
                        return new ReservaConsumoIA(
                            decision
                        );
                    }

                    // ======================================
                    // REGISTRAR RESERVA
                    // ======================================

                    var operacion =
                        new OperacionGeneracionIA
                        {
                            Id = Guid.NewGuid(),

                            NutricionistaId =
                                nutricionistaId,

                            ClaveIdempotencia =
                                claveIdempotencia,

                            HashSolicitud =
                                hashSolicitud,

                            Estado =
                                EstadoOperacionGeneracionIA
                                    .Reservada,

                            FechaCreacionUtc =
                                ahora,

                            BloqueoHastaUtc =
                                ahora.Add(DuracionReserva),


                            PacienteId = pacienteId
                        };

                    context.OperacionesGeneracionIA
                        .Add(operacion);

                    await context.SaveChangesAsync(token);

                    await transaccion.CommitAsync(token);

                    return new ReservaConsumoIA(
                        EstadoReservaConsumoIA.Aceptada,

                        operacion.Id
                    );
                },

                cancellationToken
            );
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(
                "No se pudo reservar consumo de IA. "
                + "Tipo: {Tipo}.",

                ex.GetType().Name
            );

            // Si no podemos asegurar la reserva,
            // no permitimos contactar con Groq.

            return new ReservaConsumoIA(
                EstadoReservaConsumoIA.NoDisponible
            );
        }
    }

    // ==========================================
    // FINALIZAR OPERACION
    // ==========================================

    public async Task<bool> FinalizarAsync(
     Guid operacionId,

     int nutricionistaId,

     EstadoOperacionGeneracionIA estado,

     int? tokensEntrada,

     int? tokensSalida,

     string? hashPropuesta = null,

     string? hashCatalogo = null
 )
    {
        if (estado
                != EstadoOperacionGeneracionIA.Completada

            && estado
                != EstadoOperacionGeneracionIA.Fallida

            && estado
                != EstadoOperacionGeneracionIA.Incierta)
        {
            throw new ArgumentOutOfRangeException(
                nameof(estado)
            );
        }

        // Una generación completada debe tener
        // sus dos huellas de integridad.

        if (estado
            == EstadoOperacionGeneracionIA.Completada)
        {
            if (!HuellaConfirmacionIA.EsValida(hashPropuesta)

                || !HuellaConfirmacionIA.EsValida(hashCatalogo))
            {
                return false;
            }
        }
        else
        {
            hashPropuesta = null;

            hashCatalogo = null;
        }

        using var cts =
            new CancellationTokenSource(
                TimeSpan.FromSeconds(8)
            );

        try
        {
            await using var scope =
                _scopeFactory.CreateAsyncScope();

            var context = scope.ServiceProvider
                .GetRequiredService<NutriAppDbContext>();

            var fecha = DateTime.UtcNow;

            int? entrada =
                tokensEntrada is >= 0
                    ? tokensEntrada
                    : null;

            int? salida =
                tokensSalida is >= 0
                    ? tokensSalida
                    : null;

            var filas =
                await context.OperacionesGeneracionIA
                    .Where(x =>
                        x.Id == operacionId

                        && x.NutricionistaId
                            == nutricionistaId

                        && x.Estado
                            == EstadoOperacionGeneracionIA.Reservada
                    )
                    .ExecuteUpdateAsync(
                        setters => setters

                            .SetProperty(
                                x => x.Estado,

                                estado
                            )

                            .SetProperty(
                                x => x.FechaFinalizacionUtc,

                                (DateTime?)fecha
                            )

                            .SetProperty(
                                x => x.TokensEntrada,

                                entrada
                            )

                            .SetProperty(
                                x => x.TokensSalida,

                                salida
                            )

                            .SetProperty(
                                x => x.HashPropuesta,

                                hashPropuesta
                            )

                            .SetProperty(
                                x => x.HashCatalogo,

                                hashCatalogo
                            ),

                        cts.Token
                    );

            if (filas == 1)
            {
                return true;
            }

            // Puede haberse completado anteriormente
            // durante un reintento de persistencia.

            return await context.OperacionesGeneracionIA
                .AsNoTracking()
                .AnyAsync(
                    x =>
                        x.Id == operacionId

                        && x.NutricionistaId
                            == nutricionistaId

                        && x.Estado == estado

                        && x.HashPropuesta
                            == hashPropuesta

                        && x.HashCatalogo
                            == hashCatalogo,

                    cts.Token
                );
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                "No se pudo finalizar la reserva de IA. "
                + "Tipo: {Tipo}.",

                ex.GetType().Name
            );

            return false;
        }
    }
}