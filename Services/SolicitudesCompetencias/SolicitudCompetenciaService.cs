using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NutriApi.DTOs.SolicitudesCompetencias;
using NutriApi.Services.Notificaciones;
using NutriApp.Data;
using NutriApp.Enums.Competencias;
using NutriApp.Enums.Notificaciones;
using NutriApp.Models.Competencias;

namespace NutriApi.Services.SolicitudesCompetencias;

public class SolicitudCompetenciaService : ISolicitudCompetenciaService
{
    private readonly NutriAppDbContext _context;
    private readonly INotificacionService _notificacionService;
    private readonly ILogger<SolicitudCompetenciaService> _logger;

    private static readonly Expression<
        Func<SolicitudCompetencia, SolicitudCompetenciaDto>
    > Proyeccion = s => new SolicitudCompetenciaDto
    {
        Id = s.Id,
        PacienteId = s.PacienteId,
        PacienteNombre = s.Paciente.Nombre + " " + s.Paciente.Apellido,
        Nombre = s.Nombre,
        Disciplina = s.Disciplina,
        FechaInicio = s.FechaInicio,
        FechaFin = s.FechaFin,
        Lugar = s.Lugar,
        ComentarioPaciente = s.ComentarioPaciente,
        Estado = s.Estado,
        MotivoRechazo = s.MotivoRechazo,
        CompetenciaId = s.CompetenciaId,
        FechaSolicitud = s.FechaSolicitud,
        FechaResolucion = s.FechaResolucion,
    };

    public SolicitudCompetenciaService(
        NutriAppDbContext context,
        INotificacionService notificacionService,
        ILogger<SolicitudCompetenciaService> logger
    )
    {
        _context = context;
        _notificacionService = notificacionService;
        _logger = logger;
    }

    // ==========================================
    // PACIENTE - CREAR SOLICITUD
    // ==========================================

    public async Task<ResultadoSolicitudCompetencia<SolicitudCompetenciaDto>> CrearAsync(
        int pacienteId,
        CrearSolicitudCompetenciaDto dto
    )
    {
        // ==========================================
        // VALIDAR PACIENTE
        // ==========================================

        var paciente = await _context
            .Pacientes.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == pacienteId);

        if (paciente is null)
        {
            return Error<SolicitudCompetenciaDto>(
                "Paciente no encontrado.",
                TipoErrorSolicitudCompetencia.NoEncontrado
            );
        }

        if (!paciente.Activo)
        {
            return Error<SolicitudCompetenciaDto>(
                "No se pueden crear solicitudes para un paciente inactivo.",
                TipoErrorSolicitudCompetencia.Validacion
            );
        }

        // ==========================================
        // VALIDAR DATOS
        // ==========================================

        var error = ValidarDatos(
            dto.Nombre,
            dto.Disciplina,
            dto.FechaInicio,
            dto.FechaFin,
            dto.Lugar,
            dto.ComentarioPaciente
        );

        if (error is not null)
        {
            return Error<SolicitudCompetenciaDto>(error, TipoErrorSolicitudCompetencia.Validacion);
        }

        // ==========================================
        // CREAR SOLICITUD
        // ==========================================

        var solicitud = new SolicitudCompetencia
        {
            PacienteId = pacienteId,

            Nombre = dto.Nombre.Trim(),

            Disciplina = dto.Disciplina.Trim(),

            FechaInicio = dto.FechaInicio,

            FechaFin = dto.FechaFin,

            Lugar = Limpiar(dto.Lugar),

            ComentarioPaciente = Limpiar(dto.ComentarioPaciente),

            Estado = EstadoSolicitudCompetencia.Pendiente,

            FechaSolicitud = DateTime.UtcNow,
        };

        _context.SolicitudesCompetencias.Add(solicitud);

        // ==========================================
        // PERSISTIR Y CONTROLAR DUPLICADOS
        // ==========================================

        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException ex)
            when (ex.InnerException is PostgresException postgresException
                && postgresException.SqlState == PostgresErrorCodes.UniqueViolation
                && postgresException.ConstraintName == "UX_SolicitudesCompetencias_NoDuplicadas"
            )
        {
            _context.Entry(solicitud).State = EntityState.Detached;

            return Error<SolicitudCompetenciaDto>(
                "Ya existe una solicitud pendiente o aprobada para esta competencia.",
                TipoErrorSolicitudCompetencia.Conflicto
            );
        }

        // ==========================================
        // NOTIFICAR AL NUTRICIONISTA
        // ==========================================

        int? nutricionistaId = paciente.NutricionistaId;

        if (nutricionistaId is > 0)
        {
            var nombrePaciente = ObtenerNombre(paciente.Nombre, paciente.Apellido);

            await IntentarCrearNotificacionAsync(
                nutricionistaId.Value,
                TipoNotificacion.SolicitudCompetenciaRecibida,
                "Nueva solicitud de competencia",
                $"{nombrePaciente} informó una competencia: "
                    + $"{solicitud.Nombre}. Revisá la solicitud pendiente.",
                solicitud.Id
            );
        }

        // ==========================================
        // RESPUESTA
        // ==========================================

        return Exito(Mapear(solicitud, paciente.Nombre, paciente.Apellido));
    }

    // ==========================================
    // PACIENTE - MIS SOLICITUDES
    // ==========================================

    public async Task<
        ResultadoSolicitudCompetencia<List<SolicitudCompetenciaDto>>
    > ObtenerPropiasAsync(int pacienteId)
    {
        var existe = await _context.Pacientes.AsNoTracking().AnyAsync(p => p.Id == pacienteId);

        if (!existe)
        {
            return Error<List<SolicitudCompetenciaDto>>(
                "Paciente no encontrado.",
                TipoErrorSolicitudCompetencia.NoEncontrado
            );
        }

        var solicitudes = await _context
            .SolicitudesCompetencias.AsNoTracking()
            .Where(s => s.PacienteId == pacienteId)
            .OrderByDescending(s => s.FechaSolicitud)
            .ThenByDescending(s => s.Id)
            .Select(Proyeccion)
            .ToListAsync();

        return Exito(solicitudes);
    }

    // ==========================================
    // NUTRICIONISTA - SOLICITUDES RECIBIDAS
    // ==========================================

    public async Task<
        ResultadoSolicitudCompetencia<List<SolicitudCompetenciaDto>>
    > ObtenerNutricionistaAsync(int nutricionistaId, EstadoSolicitudCompetencia? estado = null)
    {
        if (estado.HasValue && !Enum.IsDefined(estado.Value))
        {
            return Error<List<SolicitudCompetenciaDto>>(
                "El estado solicitado no es válido.",
                TipoErrorSolicitudCompetencia.Validacion
            );
        }

        var consulta = _context
            .SolicitudesCompetencias.AsNoTracking()
            .Where(s => s.Paciente.NutricionistaId == nutricionistaId);

        if (estado.HasValue)
        {
            consulta = consulta.Where(s => s.Estado == estado.Value);
        }

        var solicitudes = await consulta
            .OrderByDescending(s => s.FechaSolicitud)
            .ThenByDescending(s => s.Id)
            .Select(Proyeccion)
            .ToListAsync();

        return Exito(solicitudes);
    }

    // ==========================================
    // NUTRICIONISTA - APROBAR SOLICITUD
    // ==========================================

    public async Task<ResultadoSolicitudCompetencia<SolicitudCompetenciaDto>> AprobarAsync(
        int nutricionistaId,
        int solicitudId
    )
    {
        var estrategia = _context.Database.CreateExecutionStrategy();

        var aprobacion = await estrategia.ExecuteAsync(async () =>
        {
            _context.ChangeTracker.Clear();

            await using var transaccion = await _context.Database.BeginTransactionAsync();

            var solicitud = await _context
                .SolicitudesCompetencias.AsNoTracking()
                .Include(s => s.Paciente)
                .FirstOrDefaultAsync(s =>
                    s.Id == solicitudId && s.Paciente.NutricionistaId == nutricionistaId
                );

            if (solicitud is null)
            {
                return new ResultadoAprobacion(
                    Error<SolicitudCompetenciaDto>(
                        "Solicitud no encontrada.",
                        TipoErrorSolicitudCompetencia.NoEncontrado
                    ),
                    false,
                    0
                );
            }

            if (
                solicitud.Estado == EstadoSolicitudCompetencia.Aprobada
                && solicitud.CompetenciaId.HasValue
            )
            {
                return new ResultadoAprobacion(
                    Exito(
                        Mapear(solicitud, solicitud.Paciente.Nombre, solicitud.Paciente.Apellido)
                    ),
                    false,
                    solicitud.PacienteId
                );
            }

            if (solicitud.Estado != EstadoSolicitudCompetencia.Pendiente)
            {
                return new ResultadoAprobacion(
                    Error<SolicitudCompetenciaDto>(
                        "La solicitud ya fue resuelta.",
                        TipoErrorSolicitudCompetencia.Conflicto
                    ),
                    false,
                    0
                );
            }

            if (!solicitud.Paciente.Activo)
            {
                return new ResultadoAprobacion(
                    Error<SolicitudCompetenciaDto>(
                        "No se puede aprobar una solicitud de un paciente inactivo.",
                        TipoErrorSolicitudCompetencia.Validacion
                    ),
                    false,
                    0
                );
            }

            var ahora = DateTime.UtcNow;

            // Reclamo atómico de la solicitud pendiente.

            var actualizadas = await _context
                .SolicitudesCompetencias.Where(s =>
                    s.Id == solicitudId
                    && s.Estado == EstadoSolicitudCompetencia.Pendiente
                    && s.CompetenciaId == null
                    && s.Paciente.NutricionistaId == nutricionistaId
                )
                .ExecuteUpdateAsync(actualizacion =>
                    actualizacion
                        .SetProperty(s => s.Estado, EstadoSolicitudCompetencia.Aprobada)
                        .SetProperty(s => s.FechaResolucion, (DateTime?)ahora)
                );

            if (actualizadas != 1)
            {
                return new ResultadoAprobacion(
                    Error<SolicitudCompetenciaDto>(
                        "La solicitud ya fue procesada.",
                        TipoErrorSolicitudCompetencia.Conflicto
                    ),
                    false,
                    0
                );
            }

            // Creamos la competencia confirmada.

            var competencia = new Competencia
            {
                PacienteId = solicitud.PacienteId,
                Nombre = solicitud.Nombre,
                Disciplina = solicitud.Disciplina,
                FechaInicio = solicitud.FechaInicio,
                FechaFin = solicitud.FechaFin,
                Lugar = solicitud.Lugar,
                Observaciones = null,
                Estado = EstadoCompetencia.Programada,
                FechaCreacion = ahora,
            };

            _context.Competencias.Add(competencia);

            await _context.SaveChangesAsync();

            // Vinculamos la solicitud a la competencia.

            var vinculadas = await _context
                .SolicitudesCompetencias.Where(s =>
                    s.Id == solicitudId
                    && s.Estado == EstadoSolicitudCompetencia.Aprobada
                    && s.CompetenciaId == null
                )
                .ExecuteUpdateAsync(actualizacion =>
                    actualizacion.SetProperty(s => s.CompetenciaId, (int?)competencia.Id)
                );

            if (vinculadas != 1)
            {
                throw new InvalidOperationException(
                    "No se pudo vincular la competencia con su solicitud."
                );
            }

            await transaccion.CommitAsync();

            solicitud.Estado = EstadoSolicitudCompetencia.Aprobada;
            solicitud.CompetenciaId = competencia.Id;
            solicitud.FechaResolucion = ahora;

            return new ResultadoAprobacion(
                Exito(Mapear(solicitud, solicitud.Paciente.Nombre, solicitud.Paciente.Apellido)),
                true,
                solicitud.PacienteId
            );
        });

        // Sólo notificamos cuando ocurrió una
        // aprobación nueva y ya fue confirmada.

        if (aprobacion.NuevaAprobacion)
        {
            await IntentarCrearNotificacionAsync(
                aprobacion.PacienteId,
                TipoNotificacion.SolicitudCompetenciaAprobada,
                "Competencia aprobada",
                "Tu nutricionista aprobó tu solicitud de competencia. "
                    + "Ya podés verla en tu agenda.",
                solicitudId,
                nutricionistaId
            );
        }

        return aprobacion.Resultado;
    }

    // ==========================================
    // NUTRICIONISTA - RECHAZAR SOLICITUD
    // ==========================================

    public async Task<ResultadoSolicitudCompetencia<SolicitudCompetenciaDto>> RechazarAsync(
        int nutricionistaId,
        int solicitudId,
        RechazarSolicitudCompetenciaDto dto
    )
    {
        if (string.IsNullOrWhiteSpace(dto.Motivo))
        {
            return Error<SolicitudCompetenciaDto>(
                "El motivo del rechazo es obligatorio.",
                TipoErrorSolicitudCompetencia.Validacion
            );
        }

        var motivo = dto.Motivo.Trim();

        if (motivo.Length > 500)
        {
            return Error<SolicitudCompetenciaDto>(
                "El motivo no puede superar los 500 caracteres.",
                TipoErrorSolicitudCompetencia.Validacion
            );
        }

        var solicitud = await _context
            .SolicitudesCompetencias.AsNoTracking()
            .Include(s => s.Paciente)
            .FirstOrDefaultAsync(s =>
                s.Id == solicitudId && s.Paciente.NutricionistaId == nutricionistaId
            );

        if (solicitud is null)
        {
            return Error<SolicitudCompetenciaDto>(
                "Solicitud no encontrada.",
                TipoErrorSolicitudCompetencia.NoEncontrado
            );
        }

        if (solicitud.Estado != EstadoSolicitudCompetencia.Pendiente)
        {
            return Error<SolicitudCompetenciaDto>(
                "La solicitud ya fue resuelta.",
                TipoErrorSolicitudCompetencia.Conflicto
            );
        }

        var ahora = DateTime.UtcNow;

        var actualizadas = await _context
            .SolicitudesCompetencias.Where(s =>
                s.Id == solicitudId
                && s.Estado == EstadoSolicitudCompetencia.Pendiente
                && s.CompetenciaId == null
                && s.Paciente.NutricionistaId == nutricionistaId
            )
            .ExecuteUpdateAsync(actualizacion =>
                actualizacion
                    .SetProperty(s => s.Estado, EstadoSolicitudCompetencia.Rechazada)
                    .SetProperty(s => s.MotivoRechazo, motivo)
                    .SetProperty(s => s.FechaResolucion, (DateTime?)ahora)
            );

        if (actualizadas != 1)
        {
            return Error<SolicitudCompetenciaDto>(
                "La solicitud ya fue procesada.",
                TipoErrorSolicitudCompetencia.Conflicto
            );
        }

        solicitud.Estado = EstadoSolicitudCompetencia.Rechazada;
        solicitud.MotivoRechazo = motivo;
        solicitud.FechaResolucion = ahora;

        // El rechazo quedó persistido.
        // La notificación no debe revertirlo.

        await IntentarCrearNotificacionAsync(
            solicitud.PacienteId,
            TipoNotificacion.SolicitudCompetenciaRechazada,
            "Solicitud de competencia rechazada",
            "Tu nutricionista rechazó tu solicitud de competencia. "
                + "Revisá el motivo en tus solicitudes.",
            solicitud.Id,
            nutricionistaId
        );

        return Exito(Mapear(solicitud, solicitud.Paciente.Nombre, solicitud.Paciente.Apellido));
    }

    // ==========================================
    // NOTIFICACIONES
    // ==========================================

    private async Task IntentarCrearNotificacionAsync(
        int destinatarioId,
        TipoNotificacion tipo,
        string titulo,
        string mensaje,
        int solicitudId,
        int? emisorNutricionistaId = null
    )
    {
        try
        {
            await _notificacionService.CrearAsync(
                destinatarioId,
                tipo,
                titulo,
                mensaje,
                "SolicitudCompetencia",
                solicitudId,
                emisorNutricionistaId
            );
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "No se pudo notificar la solicitud de competencia {SolicitudId} "
                    + "al usuario {UsuarioId}. Tipo: {TipoNotificacion}.",
                solicitudId,
                destinatarioId,
                tipo
            );
        }
    }

    // ==========================================
    // VALIDACIÓN
    // ==========================================

    private static string? ValidarDatos(
        string? nombre,
        string? disciplina,
        DateOnly fechaInicio,
        DateOnly? fechaFin,
        string? lugar,
        string? comentario
    )
    {
        if (string.IsNullOrWhiteSpace(nombre))
        {
            return "El nombre de la competencia es obligatorio.";
        }

        if (nombre.Trim().Length > 150)
        {
            return "El nombre no puede superar los 150 caracteres.";
        }

        if (string.IsNullOrWhiteSpace(disciplina))
        {
            return "La disciplina es obligatoria.";
        }

        if (disciplina.Trim().Length > 100)
        {
            return "La disciplina no puede superar los 100 caracteres.";
        }

        if (fechaInicio == default)
        {
            return "La fecha de inicio es obligatoria.";
        }

        if (fechaFin.HasValue && fechaFin.Value < fechaInicio)
        {
            return "La fecha de fin no puede ser anterior al inicio.";
        }

        if (lugar?.Trim().Length > 200)
        {
            return "El lugar no puede superar los 200 caracteres.";
        }

        if (comentario?.Trim().Length > 1000)
        {
            return "El comentario no puede superar los 1000 caracteres.";
        }

        return null;
    }

    // ==========================================
    // MAPEO
    // ==========================================

    private static SolicitudCompetenciaDto Mapear(
        SolicitudCompetencia solicitud,
        string? nombre,
        string? apellido
    )
    {
        return new SolicitudCompetenciaDto
        {
            Id = solicitud.Id,
            PacienteId = solicitud.PacienteId,
            PacienteNombre = ObtenerNombre(nombre, apellido),
            Nombre = solicitud.Nombre,
            Disciplina = solicitud.Disciplina,
            FechaInicio = solicitud.FechaInicio,
            FechaFin = solicitud.FechaFin,
            Lugar = solicitud.Lugar,
            ComentarioPaciente = solicitud.ComentarioPaciente,
            Estado = solicitud.Estado,
            MotivoRechazo = solicitud.MotivoRechazo,
            CompetenciaId = solicitud.CompetenciaId,
            FechaSolicitud = solicitud.FechaSolicitud,
            FechaResolucion = solicitud.FechaResolucion,
        };
    }

    private static string ObtenerNombre(string? nombre, string? apellido)
    {
        var nombreCompleto = $"{nombre} {apellido}".Trim();

        return string.IsNullOrWhiteSpace(nombreCompleto) ? "Paciente" : nombreCompleto;
    }

    private static string? Limpiar(string? valor)
    {
        return string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();
    }

    // ==========================================
    // RESULTADOS
    // ==========================================

    private static ResultadoSolicitudCompetencia<T> Exito<T>(T datos)
    {
        return new ResultadoSolicitudCompetencia<T>
        {
            Exitoso = true,
            Datos = datos,
            TipoError = TipoErrorSolicitudCompetencia.Ninguno,
        };
    }

    private static ResultadoSolicitudCompetencia<T> Error<T>(
        string mensaje,
        TipoErrorSolicitudCompetencia tipo
    )
    {
        return new ResultadoSolicitudCompetencia<T>
        {
            Exitoso = false,
            Error = mensaje,
            TipoError = tipo,
        };
    }

    private sealed record ResultadoAprobacion(
        ResultadoSolicitudCompetencia<SolicitudCompetenciaDto> Resultado,
        bool NuevaAprobacion,
        int PacienteId
    );
}
