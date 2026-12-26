using Microsoft.EntityFrameworkCore;
using NutriApi.DTOs.Turnos;
using NutriApi.Services.Notificaciones;
using NutriApp.Data;
using NutriApp.Enums.Notificaciones;

namespace NutriApi.Services.Turnos;

public class TurnoService : ITurnoService
{
    private readonly NutriAppDbContext _context;

    private readonly INotificacionService _notificacionService;

    private readonly ILogger<TurnoService> _logger;

    public TurnoService(
        NutriAppDbContext context,
        INotificacionService notificacionService,
        ILogger<TurnoService> logger
    )
    {
        _context = context;

        _notificacionService = notificacionService;

        _logger = logger;
    }

    // ==========================================
    // NUTRICIONISTA - CREAR
    // ==========================================

    public async Task<ResultadoTurno<TurnoDto>> CrearAsync(
        int nutricionistaId,
        int pacienteId,
        CrearTurnoDto dto
    )
    {
        var estrategia = _context.Database.CreateExecutionStrategy();

        var resultado = await estrategia.ExecuteAsync(async () =>
        {
            _context.ChangeTracker.Clear();

            await using var transaccion = await _context.Database.BeginTransactionAsync();

            // Bloqueamos la agenda del nutricionista.
            await BloquearAgendaAsync(_context, nutricionistaId);

            var fechaHoraUtc = dto.FechaHora.UtcDateTime;
            var paciente = await ConsultarAlta(nutricionistaId, pacienteId, fechaHoraUtc)
                .FirstOrDefaultAsync();

            if (paciente is null)
            {
                return Error<TurnoDto>("Paciente no encontrado.", TipoErrorTurno.NoEncontrado);
            }

            if (!paciente.Activo)
            {
                return Error<TurnoDto>(
                    "No se pueden crear turnos para un paciente inactivo.",
                    TipoErrorTurno.Validacion
                );
            }

            var errorValidacion = ValidarDatosTurno(dto.FechaHora, dto.Modalidad);

            if (errorValidacion is not null)
            {
                return Error<TurnoDto>(errorValidacion, TipoErrorTurno.Validacion);
            }

            if (paciente.HorarioOcupado)
            {
                return Error<TurnoDto>(
                    "Ya existe otro turno programado en ese horario.",
                    TipoErrorTurno.Conflicto
                );
            }

            var turno = new Turno
            {
                PacienteId = pacienteId,

                FechaHora = fechaHoraUtc,

                Modalidad = dto.Modalidad,

                Estado = EstadoTurno.Programado,

                Lugar = Limpiar(dto.Lugar),

                LinkReunion = Limpiar(dto.LinkReunion),

                Motivo = Limpiar(dto.Motivo),

                Observaciones = Limpiar(dto.Observaciones),

                FechaCreacion = DateTime.UtcNow,
            };

            _context.Turnos.Add(turno);

            await _context.SaveChangesAsync();

            await transaccion.CommitAsync();

            return Exito(Mapear(turno, paciente.Nombre, paciente.Apellido));
        });

        // Notificamos después del commit.
        if (resultado.Exitoso)
        {
            await IntentarCrearNotificacionAsync(
                pacienteId,
                TipoNotificacion.TurnoProgramado,
                "Nueva consulta programada",
                "Tu nutricionista programó una nueva consulta. Revisá tu agenda para ver la fecha y los detalles.",
                "Turno",
                resultado.Datos!.Id
            );
        }

        return resultado;
    }

    // ==========================================
    // NUTRICIONISTA - EDITAR / REPROGRAMAR
    // ==========================================

    public async Task<ResultadoTurno<TurnoDto>> EditarAsync(
        int nutricionistaId,
        int pacienteId,
        int turnoId,
        EditarTurnoDto dto
    )
    {
        var estrategia = _context.Database.CreateExecutionStrategy();

        try
        {
            var operacion = await estrategia.ExecuteAsync(async () =>
            {
                _context.ChangeTracker.Clear();

                await using var transaccion = await _context.Database.BeginTransactionAsync();

                // Bloqueamos la agenda antes de consultar el turno.
                await BloquearAgendaAsync(_context, nutricionistaId);

                var nuevaFechaHoraUtc = dto.FechaHora.UtcDateTime;
                var agenda = await ConsultarEdicion(
                    nutricionistaId, pacienteId, turnoId, nuevaFechaHoraUtc
                ).FirstOrDefaultAsync();

                if (agenda is null)
                {
                    return (
                        Resultado: Error<TurnoDto>(
                            "Turno no encontrado.",
                            TipoErrorTurno.NoEncontrado
                        ),
                        FechaModificada: false
                    );
                }

                if (!agenda.Activo)
                {
                    return (
                        Resultado: Error<TurnoDto>(
                            "No se pueden reprogramar turnos de un paciente inactivo.",
                            TipoErrorTurno.Validacion
                        ),
                        FechaModificada: false
                    );
                }

                var turno = agenda.Turno;
                if (turno.Estado != EstadoTurno.Programado)
                {
                    return (
                        Resultado: Error<TurnoDto>(
                            "Solo se pueden editar turnos programados.",
                            TipoErrorTurno.Validacion
                        ),
                        FechaModificada: false
                    );
                }

                var errorValidacion = ValidarDatosTurno(dto.FechaHora, dto.Modalidad);

                if (errorValidacion is not null)
                {
                    return (
                        Resultado: Error<TurnoDto>(errorValidacion, TipoErrorTurno.Validacion),
                        FechaModificada: false
                    );
                }

                if (agenda.HorarioOcupado)
                {
                    return (
                        Resultado: Error<TurnoDto>(
                            "Ya existe otro turno programado en ese horario.",
                            TipoErrorTurno.Conflicto
                        ),
                        FechaModificada: false
                    );
                }

                var fechaModificada = turno.FechaHora != nuevaFechaHoraUtc;

                turno.FechaHora = nuevaFechaHoraUtc;

                turno.Modalidad = dto.Modalidad;

                turno.Lugar = Limpiar(dto.Lugar);

                turno.LinkReunion = Limpiar(dto.LinkReunion);

                turno.Motivo = Limpiar(dto.Motivo);

                turno.Observaciones = Limpiar(dto.Observaciones);

                turno.FechaActualizacion = DateTime.UtcNow;

                await _context.SaveChangesAsync();

                await transaccion.CommitAsync();

                return (
                    Resultado: Exito(Mapear(turno, agenda.Nombre, agenda.Apellido)),
                    FechaModificada: fechaModificada
                );
            });

            if (operacion.Resultado.Exitoso && operacion.FechaModificada)
            {
                await IntentarCrearNotificacionAsync(
                    pacienteId,
                    TipoNotificacion.TurnoReprogramado,
                    "Consulta reprogramada",
                    "Tu nutricionista modificó la fecha u hora de una consulta. Revisá tu agenda para ver la nueva programación.",
                    "Turno",
                    turnoId
                );
            }

            return operacion.Resultado;
        }
        catch (DbUpdateConcurrencyException)
        {
            return Error<TurnoDto>(
                "El turno fue modificado por otra operación. Actualizá los datos e intentá nuevamente.",
                TipoErrorTurno.Conflicto
            );
        }
    }

    // ==========================================
    // NUTRICIONISTA - CANCELAR
    // ==========================================

    public async Task<ResultadoTurno<TurnoDto>> CancelarAsync(
        int nutricionistaId,
        int pacienteId,
        int turnoId
    )
    {
        var turno = await _context
            .Turnos.Include(t => t.Paciente)
            .FirstOrDefaultAsync(t =>
                t.Id == turnoId
                && t.PacienteId == pacienteId
                && t.Paciente.NutricionistaId == nutricionistaId
            );

        if (turno is null)
        {
            return Error<TurnoDto>("Turno no encontrado.", TipoErrorTurno.NoEncontrado);
        }

        if (turno.Estado == EstadoTurno.Cancelado)
        {
            return Error<TurnoDto>(
                "El turno ya se encuentra cancelado.",
                TipoErrorTurno.Validacion
            );
        }

        if (turno.Estado == EstadoTurno.Realizado)
        {
            return Error<TurnoDto>(
                "No se puede cancelar un turno que ya fue realizado.",
                TipoErrorTurno.Validacion
            );
        }

        turno.Estado = EstadoTurno.Cancelado;

        turno.FechaActualizacion = DateTime.UtcNow;

        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            return Error<TurnoDto>(
                "El turno fue modificado por otra operación. Actualizá los datos e intentá nuevamente.",
                TipoErrorTurno.Conflicto
            );
        }

        await IntentarCrearNotificacionAsync(
            turno.PacienteId,
            TipoNotificacion.TurnoCancelado,
            "Consulta cancelada",
            "Tu nutricionista canceló una consulta programada. Podés consultar tu agenda para ver los detalles.",
            "Turno",
            turno.Id
        );

        return Exito(Mapear(turno, turno.Paciente.Nombre, turno.Paciente.Apellido));
    }

    // ==========================================
    // NUTRICIONISTA - MARCAR REALIZADO
    // ==========================================

    public async Task<ResultadoTurno<TurnoDto>> MarcarRealizadoAsync(
        int nutricionistaId,
        int pacienteId,
        int turnoId
    )
    {
        var turno = await _context
            .Turnos.Include(t => t.Paciente)
            .FirstOrDefaultAsync(t =>
                t.Id == turnoId
                && t.PacienteId == pacienteId
                && t.Paciente.NutricionistaId == nutricionistaId
            );

        if (turno is null)
        {
            return Error<TurnoDto>("Turno no encontrado.", TipoErrorTurno.NoEncontrado);
        }

        if (turno.Estado == EstadoTurno.Realizado)
        {
            return Error<TurnoDto>(
                "El turno ya fue marcado como realizado.",
                TipoErrorTurno.Validacion
            );
        }

        if (turno.Estado == EstadoTurno.Cancelado)
        {
            return Error<TurnoDto>(
                "No se puede marcar como realizado un turno cancelado.",
                TipoErrorTurno.Validacion
            );
        }

        /*
         * Evitamos marcar accidentalmente como
         * realizada una consulta futura.
         */

        if (turno.FechaHora > DateTime.UtcNow)
        {
            return Error<TurnoDto>(
                "No se puede marcar como realizado un turno que todavía no ocurrió.",
                TipoErrorTurno.Validacion
            );
        }

        turno.Estado = EstadoTurno.Realizado;

        turno.FechaActualizacion = DateTime.UtcNow;

        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            return Error<TurnoDto>(
                "El turno fue modificado por otra operación. Actualizá los datos e intentá nuevamente.",
                TipoErrorTurno.Conflicto
            );
        }

        /*
         * No generamos notificación:
         *
         * "Tu turno fue realizado"
         *
         * porque no aporta valor al paciente.
         */

        return Exito(Mapear(turno, turno.Paciente.Nombre, turno.Paciente.Apellido));
    }

    // ==========================================
    // NUTRICIONISTA - PRÓXIMOS TURNOS
    // ==========================================

    public async Task<ResultadoTurno<List<TurnoDto>>> ObtenerProximosNutricionistaAsync(
        int nutricionistaId,
        CancellationToken cancellationToken = default,
        PaginacionOpcional? paginacion = null
    )
    {
        var ahora = DateTime.UtcNow;

        var turnos = await _context
            .Turnos.AsNoTracking()
            .Where(t =>
                t.Paciente.NutricionistaId == nutricionistaId
                && t.Estado == EstadoTurno.Programado
                && t.FechaHora >= ahora
            )
            .OrderBy(t => t.FechaHora)
            .ThenBy(t => t.Id)
            .Paginar(paginacion)
            .Select(t => Mapear(t, t.Paciente.Nombre, t.Paciente.Apellido))
            .ToListAsync(cancellationToken);

        return Exito(turnos);
    }

    // ==========================================
    // NUTRICIONISTA - HISTORIAL PACIENTE
    // ==========================================

    public async Task<ResultadoTurno<List<TurnoDto>>> ObtenerPacienteAsync(
        int nutricionistaId,
        int pacienteId,
        CancellationToken cancellationToken = default,
        PaginacionOpcional? paginacion = null
    )
    {
        var pertenece = await PacientePerteneceAsync(
            nutricionistaId,
            pacienteId,
            cancellationToken
        );

        if (!pertenece)
        {
            return Error<List<TurnoDto>>(
                "Paciente no encontrado.",
                TipoErrorTurno.NoEncontrado
            );
        }

        var turnos = await _context
            .Turnos.AsNoTracking()
            .Where(t =>
                t.PacienteId == pacienteId
                && t.Paciente.NutricionistaId == nutricionistaId
            )
            .OrderByDescending(t => t.FechaHora)
            .ThenByDescending(t => t.Id)
            .Paginar(paginacion)
            .Select(t => Mapear(t, t.Paciente.Nombre, t.Paciente.Apellido))
            .ToListAsync(cancellationToken);

        return Exito(turnos);
    }

    // ==========================================
    // NUTRICIONISTA - DETALLE
    // ==========================================

    public async Task<ResultadoTurno<TurnoDto>> ObtenerDetalleAsync(
        int nutricionistaId,
        int pacienteId,
        int turnoId,
        CancellationToken cancellationToken = default
    )
    {
        var turno = await _context
            .Turnos.AsNoTracking()
            .Where(t =>
                t.Id == turnoId
                && t.PacienteId == pacienteId
                && t.Paciente.NutricionistaId == nutricionistaId
            )
            .Select(t => new
            {
                Turno = t,

                Nombre = t.Paciente.Nombre,

                Apellido = t.Paciente.Apellido,
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (turno is null)
        {
            return Error<TurnoDto>(
                "Turno no encontrado.",
                TipoErrorTurno.NoEncontrado
            );
        }

        return Exito(
            Mapear(
                turno.Turno,
                turno.Nombre,
                turno.Apellido
            )
        );
    }
    // ==========================================
    // PACIENTE - MIS TURNOS
    // ==========================================

    public async Task<ResultadoTurno<List<TurnoDto>>> ObtenerPropiosAsync(
        int pacienteId,
        CancellationToken cancellationToken = default,
        PaginacionOpcional? paginacion = null
    )
    {
        var pacienteExiste = await _context
            .Pacientes.AsNoTracking()
            .AnyAsync(p => p.Id == pacienteId, cancellationToken);

        if (!pacienteExiste)
        {
            return Error<List<TurnoDto>>(
                "Paciente no encontrado.",
                TipoErrorTurno.NoEncontrado
            );
        }

        var turnos = await _context
            .Turnos.AsNoTracking()
            .Where(t => t.PacienteId == pacienteId)
            .OrderByDescending(t => t.FechaHora)
            .ThenByDescending(t => t.Id)
            .Paginar(paginacion)
            .Select(t => Mapear(t, t.Paciente.Nombre, t.Paciente.Apellido))
            .ToListAsync(cancellationToken);

        return Exito(turnos);
    }

    // ==========================================
    // PACIENTE - PRÓXIMO TURNO
    // ==========================================

    public async Task<ResultadoTurno<ProximoTurnoDto?>> ObtenerProximoPacienteAsync(
        int pacienteId,
        CancellationToken cancellationToken = default
    )
    {
        var pacienteExiste = await _context
            .Pacientes.AsNoTracking()
            .AnyAsync(p => p.Id == pacienteId, cancellationToken);

        if (!pacienteExiste)
        {
            return Error<ProximoTurnoDto?>("Paciente no encontrado.", TipoErrorTurno.NoEncontrado);
        }

        var ahora = DateTime.UtcNow;

        var turno = await _context
            .Turnos.AsNoTracking()
            .Where(t =>
                t.PacienteId == pacienteId
                && t.Estado == EstadoTurno.Programado
                && t.FechaHora >= ahora
            )
            .OrderBy(t => t.FechaHora)
            .ThenBy(t => t.Id)
            .FirstOrDefaultAsync(cancellationToken);

        if (turno is null)
        {
            /*
             * No tener próximos turnos NO es error.
             */

            return Exito<ProximoTurnoDto?>(null);
        }

        var dto = new ProximoTurnoDto
        {
            Id = turno.Id,

            FechaHora = turno.FechaHora,

            Modalidad = turno.Modalidad.ToString(),

            Lugar = turno.Lugar,

            LinkReunion = turno.LinkReunion,

            Motivo = turno.Motivo,
        };

        return Exito<ProximoTurnoDto?>(dto);
    }

    // ==========================================
    // COLISIÓN DE AGENDA
    // ==========================================

    private IQueryable<Turno> ProgramadosEn(int nutricionistaId, DateTime fechaHoraUtc) =>
        _context.Turnos.Where(t =>
            t.Paciente.NutricionistaId == nutricionistaId
            && t.Estado == EstadoTurno.Programado
            && t.FechaHora == fechaHoraUtc
        );

    internal sealed record DatosAlta(string Nombre, string Apellido, bool Activo, bool HorarioOcupado);

    internal IQueryable<DatosAlta> ConsultarAlta(
        int nutricionistaId, int pacienteId, DateTime fechaHoraUtc
    )
    {
        var programados = ProgramadosEn(nutricionistaId, fechaHoraUtc);
        return _context.Pacientes
            .Where(p => p.Id == pacienteId && p.NutricionistaId == nutricionistaId)
            .Select(p => new DatosAlta(p.Nombre, p.Apellido, p.Activo, programados.Any()));
    }

    internal sealed record DatosEdicion(
        Turno Turno, string Nombre, string Apellido, bool Activo, bool HorarioOcupado
    );

    internal IQueryable<DatosEdicion> ConsultarEdicion(
        int nutricionistaId, int pacienteId, int turnoId, DateTime fechaHoraUtc
    )
    {
        var programados = ProgramadosEn(nutricionistaId, fechaHoraUtc);
        // EF conserva el seguimiento del turno y su versión xmin para la escritura.
        return _context.Turnos
            .Where(t => t.Id == turnoId && t.PacienteId == pacienteId
                && t.Paciente.NutricionistaId == nutricionistaId)
            .Select(t => new DatosEdicion(
                t, t.Paciente.Nombre, t.Paciente.Apellido, t.Paciente.Activo,
                programados.Any(otro => otro.Id != turnoId)
            ));
    }

    // ==========================================
    // OWNERSHIP
    // ==========================================

    private async Task<bool> PacientePerteneceAsync(
        int nutricionistaId,
        int pacienteId,
        CancellationToken cancellationToken
    )
    {
        return await _context
            .Pacientes.AsNoTracking()
            .AnyAsync(
                p => p.Id == pacienteId && p.NutricionistaId == nutricionistaId,
                cancellationToken
            );
    }

    // ==========================================
    // VALIDACIÓN
    // ==========================================

    private static string? ValidarDatosTurno(DateTimeOffset fechaHora, ModalidadTurno modalidad)
    {
        if (!Enum.IsDefined(modalidad))
        {
            return "La modalidad del turno no es válida.";
        }

        var fechaUtc = fechaHora.UtcDateTime;

        if (fechaUtc <= DateTime.UtcNow)
        {
            return "La fecha y hora del turno deben ser futuras.";
        }

        return null;
    }

    // ==========================================
    // NOTIFICACIONES
    // ==========================================

    private async Task IntentarCrearNotificacionAsync(
        int usuarioId,
        TipoNotificacion tipo,
        string titulo,
        string mensaje,
        string recursoTipo,
        int recursoId
    )
    {
        try
        {
            await _notificacionService.CrearAsync(
                usuarioId,
                tipo,
                titulo,
                mensaje,
                recursoTipo,
                recursoId
            );
        }
        catch (Exception ex)
        {
            /*
             * La agenda ya fue modificada.
             *
             * Una falla secundaria al crear una
             * notificación no debe transformar
             * una operación exitosa en un 500.
             */

            _logger.LogError("No se pudo notificar el turno. Tipo de error {TipoError}.", ex.GetType().Name);
        }
    }

    // ==========================================
    // MAPPER
    // ==========================================

    private static TurnoDto Mapear(Turno turno, string? nombre, string? apellido)
    {
        return new TurnoDto
        {
            Id = turno.Id,

            PacienteId = turno.PacienteId,

            NombrePaciente = ObtenerNombrePaciente(nombre, apellido),

            FechaHora = turno.FechaHora,

            Modalidad = turno.Modalidad.ToString(),

            Estado = turno.Estado.ToString(),

            Lugar = turno.Lugar,

            LinkReunion = turno.LinkReunion,

            Motivo = turno.Motivo,

            Observaciones = turno.Observaciones,

            FechaCreacion = turno.FechaCreacion,

            FechaActualizacion = turno.FechaActualizacion,
        };
    }

    // ==========================================
    // NOMBRE PACIENTE
    // ==========================================

    private static string ObtenerNombrePaciente(string? nombre, string? apellido)
    {
        var nombreCompleto = $"{nombre} {apellido}".Trim();

        return string.IsNullOrWhiteSpace(nombreCompleto) ? "Paciente" : nombreCompleto;
    }

    // ==========================================
    // LIMPIEZA
    // ==========================================

    private static string? Limpiar(string? valor)
    {
        return string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();
    }

    // ==========================================
    // RESULTADOS
    // ==========================================

    private static ResultadoTurno<T> Exito<T>(T datos)
    {
        return new ResultadoTurno<T>
        {
            Exitoso = true,

            Datos = datos,

            TipoError = TipoErrorTurno.Ninguno,
        };
    }

    private static ResultadoTurno<T> Error<T>(string mensaje, TipoErrorTurno tipo)
    {
        return new ResultadoTurno<T>
        {
            Exitoso = false,

            Error = mensaje,

            TipoError = tipo,
        };
    }

    internal static async Task BloquearAgendaAsync(NutriAppDbContext context, int nutricionistaId)
    {
        if (context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException(
                "El bloqueo de agenda requiere una transacción de PostgreSQL."
            );
        }

        await context.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(760231, {nutricionistaId})"
        );
    }
}
