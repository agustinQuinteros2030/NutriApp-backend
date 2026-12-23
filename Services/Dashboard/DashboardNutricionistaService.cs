using Microsoft.EntityFrameworkCore;
using NutriApi.DTOs.Dashboard;
using NutriApp.Data;
using NutriApp.Enums;

namespace NutriApi.Services.Dashboard;

public class DashboardNutricionistaService : IDashboardNutricionistaService
{
    private readonly NutriAppDbContext _context;

    private const int DiasProximosVencimientos = 7;

    public DashboardNutricionistaService(NutriAppDbContext context)
    {
        _context = context;
    }

    public async Task<DashboardNutricionistaDto> ObtenerAsync(
        int nutricionistaId,
        CancellationToken cancellationToken = default
    )
    {
        var hoy = ObtenerFechaActualArgentina();

        var limiteProximosVencimientos = hoy.AddDays(DiasProximosVencimientos);

        // ======================================
        // PACIENTES
        // ======================================

        var pacientesQuery = _context
            .Pacientes.AsNoTracking()
            .Where(p => p.NutricionistaId == nutricionistaId);

        var resumenPacientes = await pacientesQuery
            .GroupBy(p => 1)
            .Select(g => new
            {
                Total = g.Count(),

                Activos = g.Count(p => p.Activo),

                Inactivos = g.Count(p => !p.Activo),

                PendientesActivacion = g.Count(p =>
                    p.Activo && p.PasswordHash == null
                ),
            })
            .SingleOrDefaultAsync(cancellationToken); ;

        var totalPacientes = resumenPacientes?.Total ?? 0;

        var pacientesActivos = resumenPacientes?.Activos ?? 0;

        var pacientesInactivos = resumenPacientes?.Inactivos ?? 0;

        var pendientesActivacion =
            resumenPacientes?.PendientesActivacion ?? 0;

        // ======================================
        // DIETAS
        // ======================================

        var dietasQuery = _context
            .Dietas.AsNoTracking()
            .Where(d =>
                d.Paciente.NutricionistaId == nutricionistaId
            );

        var resumenDietas = await dietasQuery
            .GroupBy(d => 1)
            .Select(g => new
            {
                Borradores = g.Count(d =>
                    d.Estado == EstadoDieta.Borrador
                ),

                Activas = g.Count(d =>
                    d.Estado == EstadoDieta.Activa
                ),

                Archivadas = g.Count(d =>
                    d.Estado == EstadoDieta.Archivada
                ),
            })
            .SingleOrDefaultAsync(cancellationToken);

        var dietasBorrador = resumenDietas?.Borradores ?? 0;

        var dietasActivas = resumenDietas?.Activas ?? 0;

        var dietasArchivadas = resumenDietas?.Archivadas ?? 0;

        // ======================================
        // SEGUIMIENTOS PENDIENTES
        // ======================================

        /*
         * Un seguimiento está pendiente mientras
         * no tenga FechaRevisionNutricionista.
         *
         * Solamente mostramos pacientes activos
         * del nutricionista autenticado.
         */

        var seguimientosPendientesQuery = _context
            .SeguimientosSemanalesPacientes.AsNoTracking()
            .Where(s =>
                s.Paciente.NutricionistaId == nutricionistaId
                && s.Paciente.Activo
                && s.FechaRevisionNutricionista == null
            );

        var cantidadSeguimientosPendientes =
            await seguimientosPendientesQuery.CountAsync(cancellationToken);

        /*
         * Para la lista del dashboard mostramos
         * solamente los 5 más antiguos.
         *
         * El contador sí contiene TODOS.
         */

        var seguimientosPendientes = await seguimientosPendientesQuery
            .OrderBy(s => s.FechaRespuesta)
            .Take(5)
            .Select(s => new SeguimientoPendienteDashboardDto
            {
                SeguimientoId = s.Id,

                PacienteId = s.PacienteId,

                NombrePaciente =
                    s.Paciente.Nombre + " " + s.Paciente.Apellido,

                FechaInicioSemana = s.FechaInicioSemana,

                FechaFinSemana = s.FechaFinSemana,

                FechaRespuesta = s.FechaRespuesta,
            })
            .ToListAsync(cancellationToken);

        // ======================================
        // ESTADO ACTUAL DE COBROS POR PACIENTE
        // ======================================

        var ultimosPagos = await _context
            .PagosPacientes.AsNoTracking()
            .Where(p =>
                p.Paciente.NutricionistaId == nutricionistaId
                && p.Paciente.Activo
            )
            .GroupBy(p => p.PacienteId)
            .Select(grupo =>
                grupo
                    .OrderByDescending(p => p.FechaPago)
                    .ThenByDescending(p => p.Id)
                    .Select(p => new
                    {
                        p.PacienteId,

                        NombrePaciente =
                            p.Paciente.Nombre + " " + p.Paciente.Apellido,

                        UltimoPago = p.FechaPago,

                        p.ProximoVencimiento,
                    })
                    .First()
            )
            .ToListAsync(cancellationToken);

        var cuotas = await ConsultarVencimientosPorPaciente(nutricionistaId)
            .ToListAsync(cancellationToken);

        // Incluso una cuota anulada identifica al paciente como usuario
        // del nuevo sistema: no se recuperan vencimientos históricos.

        var pacientesConCuotas = cuotas
            .Select(c => c.PacienteId)
            .ToHashSet();

        var ultimoPagoPorPaciente = ultimosPagos.ToDictionary(
            p => p.PacienteId,
            p => (DateOnly?)p.UltimoPago
        );

        var cobrosHistoricos = ultimosPagos
            .Where(p => !pacientesConCuotas.Contains(p.PacienteId))
            .Select(p => new
            {
                p.PacienteId,

                p.NombrePaciente,

                UltimoPago = (DateOnly?)p.UltimoPago,

                p.ProximoVencimiento,
            });

        var cobrosPorCuotas = cuotas
            .Where(c => c.Vencimiento.HasValue)
            .Select(c => new
            {
                c.PacienteId,
                c.NombrePaciente,
                UltimoPago = ultimoPagoPorPaciente.GetValueOrDefault(c.PacienteId),
                ProximoVencimiento = c.Vencimiento!.Value,
            });

        var cobrosActuales = cobrosHistoricos
            .Concat(cobrosPorCuotas)
            .ToList();

        // ======================================
        // COBROS VENCIDOS
        // ======================================

        var cobrosVencidosTodos = cobrosActuales
            .Where(p => p.ProximoVencimiento < hoy)
            .OrderBy(p => p.ProximoVencimiento)
            .ThenBy(p => p.PacienteId)
            .ToList();

        var cantidadCobrosVencidos = cobrosVencidosTodos.Count;

        /*
         * Igual que seguimientos:
         *
         * contador -> todos
         * detalle  -> primeros 5
         */

        var cobrosVencidos = cobrosVencidosTodos
            .Take(5)
            .Select(p => new CobroVencidoDashboardDto
            {
                PacienteId = p.PacienteId,

                NombrePaciente = p.NombrePaciente,

                UltimoPago = p.UltimoPago,

                ProximoVencimiento = p.ProximoVencimiento,

                DiasVencido =
                    hoy.DayNumber - p.ProximoVencimiento.DayNumber,
            })
            .ToList();

        // ======================================
        // COBROS PRÓXIMOS A VENCER
        // ======================================

        /*
         * Incluimos:
         *
         * hoy
         * hasta (sin incluir)
         * hoy + 7 días
         *
         * Un vencimiento de hoy NO está vencido.
         */

        var cobrosProximosTodos = cobrosActuales
            .Where(p =>
                p.ProximoVencimiento >= hoy
                && p.ProximoVencimiento < limiteProximosVencimientos
            )
            .OrderBy(p => p.ProximoVencimiento)
            .ThenBy(p => p.PacienteId)
            .ToList();

        var cantidadCobrosProximos = cobrosProximosTodos.Count;

        var cobrosProximos = cobrosProximosTodos
            .Take(5)
            .Select(p => new CobroProximoDashboardDto
            {
                PacienteId = p.PacienteId,

                NombrePaciente = p.NombrePaciente,

                UltimoPago = p.UltimoPago,

                ProximoVencimiento = p.ProximoVencimiento,

                DiasParaVencimiento =
                    p.ProximoVencimiento.DayNumber - hoy.DayNumber,
            })
            .ToList();

        // ======================================
        // PACIENTES RECIENTES
        // ======================================

        var pacientesRecientes = await pacientesQuery
            .OrderByDescending(p => p.FechaCreacion)
            .Take(5)
            .Select(p => new PacienteRecienteDashboardDto
            {
                Id = p.Id,

                NombreCompleto = p.Nombre + " " + p.Apellido,

                Email = p.Email ?? string.Empty,

                Activo = p.Activo,

                CuentaActivada = p.PasswordHash != null,

                FechaCreacion = p.FechaCreacion,
            })
            .ToListAsync(cancellationToken);

        // ======================================
        // RESPUESTA
        // ======================================

        return new DashboardNutricionistaDto
        {
            // ------------------------------
            // PACIENTES
            // ------------------------------

            TotalPacientes = totalPacientes,

            PacientesActivos = pacientesActivos,

            PacientesInactivos = pacientesInactivos,

            PacientesPendientesActivacion = pendientesActivacion,

            // ------------------------------
            // DIETAS
            // ------------------------------

            DietasBorrador = dietasBorrador,

            DietasActivas = dietasActivas,

            DietasArchivadas = dietasArchivadas,

            // ------------------------------
            // SEGUIMIENTOS
            // ------------------------------

            SeguimientosPendientesRevision =
                cantidadSeguimientosPendientes,

            SeguimientosPendientes = seguimientosPendientes,

            // ------------------------------
            // COBROS
            // ------------------------------

            CobrosVencidos = cantidadCobrosVencidos,

            CobrosProximosAVencer = cantidadCobrosProximos,

            CobrosVencidosDetalle = cobrosVencidos,

            CobrosProximosAVencerDetalle = cobrosProximos,

            // ------------------------------
            // ACTIVIDAD
            // ------------------------------

            PacientesRecientes = pacientesRecientes,
        };
    }
    internal sealed record VencimientoCuotas(int PacienteId, string NombrePaciente, DateOnly? Vencimiento);

    internal IQueryable<VencimientoCuotas> ConsultarVencimientosPorPaciente(int nutricionistaId)
    {
        // Agrupar todas las cuotas conserva al paciente aunque ninguna tenga saldo pendiente.
        return _context.CuotasPacientes.AsNoTracking()
            .Where(c => c.Paciente.NutricionistaId == nutricionistaId && c.Paciente.Activo)
            .GroupBy(c => new { c.PacienteId, c.Paciente.Nombre, c.Paciente.Apellido })
            .Select(g => new VencimientoCuotas(
                g.Key.PacienteId,
                g.Key.Nombre + " " + g.Key.Apellido,
                g.Min(c => !c.Anulada && c.Monto - (c.Pagos.Sum(p => p.Monto) ?? 0m) > 0m
                    ? (DateOnly?)c.FechaVencimiento
                    : null)
            ));
    }

    // ==========================================
    // FECHA LOCAL
    // ==========================================

    private static DateOnly ObtenerFechaActualArgentina()
    {
        try
        {
            var zonaHoraria = TimeZoneInfo.FindSystemTimeZoneById("America/Argentina/Buenos_Aires");

            var fechaLocal = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, zonaHoraria);

            return DateOnly.FromDateTime(fechaLocal);
        }
        catch (TimeZoneNotFoundException)
        {
            /*
             * Fallback para evitar romper
             * el dashboard si el sistema no
             * reconoce el identificador IANA.
             */

            return DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-3));
        }
        catch (InvalidTimeZoneException)
        {
            return DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-3));
        }
    }
}
