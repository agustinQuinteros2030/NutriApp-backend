using Microsoft.EntityFrameworkCore;
using NutriApi.Configuracion;
using NutriApi.DTOs.Pagos;
using NutriApp.Data;
using NutriApp.Enums.Pagos;
using NutriApp.Models.Pagos;

namespace NutriApi.Services.Pagos;

public class GestionCobrosService : IGestionCobrosService
{
    private readonly NutriAppDbContext _context;

    public GestionCobrosService(NutriAppDbContext context)
    {
        _context = context;
    }

    // ==========================================
    // DASHBOARD FINANCIERO
    // ==========================================
    public async Task<ResultadoPago<DashboardCobrosDto>> ObtenerDashboardAsync(
        int nutricionistaId,
        DateOnly? periodo = null,
        CancellationToken cancellationToken = default
    )
    {
        var hoy = ObtenerHoy();

        var mes = periodo ?? new DateOnly(hoy.Year, hoy.Month, 1);

        if (mes.Day != 1 || mes.Year < 2 || mes.Year > 9998)
        {
            return Error<DashboardCobrosDto>(
                "El período debe ser el primer día de un mes válido."
            );
        }

        var desde = mes.AddMonths(-5);

        var hasta = mes.AddMonths(1);

        // ==========================================
        // INGRESOS AGRUPADOS EN POSTGRESQL
        // ==========================================

        var pagosAgrupados = await _context
            .PagosPacientes.AsNoTracking()
            .Where(p =>
                p.Paciente.NutricionistaId == nutricionistaId
                && p.FechaPago >= desde
                && p.FechaPago < hasta
            )
            .GroupBy(p => new
            {
                Anio = p.FechaPago.Year,

                Mes = p.FechaPago.Month,
            })
            .Select(g => new
            {
                g.Key.Anio,

                g.Key.Mes,

                TotalCobrado = g.Sum(p => p.Monto ?? 0m),

                CantidadPagos = g.Count(),

                PagosSinMonto = g.Count(p => !p.Monto.HasValue),
            })
            .ToListAsync(cancellationToken);

        var ingresosPorMes = pagosAgrupados.ToDictionary(
            p => new DateOnly(p.Anio, p.Mes, 1),
            p => new IngresoMensualDto
            {
                Periodo = new DateOnly(p.Anio, p.Mes, 1),

                TotalCobrado = p.TotalCobrado,

                CantidadPagos = p.CantidadPagos,

                PagosSinMonto = p.PagosSinMonto,
            }
        );

        // ==========================================
        // COMPLETAR LOS SEIS MESES
        // ==========================================

        var ingresos = Enumerable
            .Range(0, 6)
            .Select(i =>
            {
                var fecha = desde.AddMonths(i);

                return ingresosPorMes.TryGetValue(
                    fecha,
                    out var ingreso
                )
                    ? ingreso
                    : new IngresoMensualDto
                    {
                        Periodo = fecha,
                    };
            })
            .ToList();

        // ==========================================
        // PROYECCIÓN FINANCIERA OPTIMIZADA
        // ==========================================

        var dashboard = await ConsultarResumenCuotas(nutricionistaId, mes, hoy)
            .SingleOrDefaultAsync(cancellationToken) ?? new DashboardCobrosDto();

        var ingresoPeriodo = ingresos[^1];
        dashboard.Periodo = mes;
        dashboard.FechaCorte = hoy;
        dashboard.TotalCobradoPeriodo = ingresoPeriodo.TotalCobrado;
        dashboard.CantidadPagosPeriodo = ingresoPeriodo.CantidadPagos;
        dashboard.PagosSinMontoPeriodo = ingresoPeriodo.PagosSinMonto;
        dashboard.IngresosMensuales = ingresos;

        return Exito(dashboard);
    }

    internal IQueryable<DashboardCobrosDto> ConsultarResumenCuotas(
        int nutricionistaId,
        DateOnly mes,
        DateOnly hoy
    )
    {
        var limite = hoy.AddDays(CriterioVencimientos.DiasProximosVencimientos);

        // Una fila por cuota, incluso si no tiene pagos o recibió varios abonos.
        var saldos =
            from c in _context.CuotasPacientes.AsNoTracking()
            where !c.Anulada && c.Paciente.NutricionistaId == nutricionistaId
            from pago in c.Pagos.DefaultIfEmpty()
            group pago by new { c.Id, c.PacienteId, c.Periodo, c.FechaVencimiento, c.Monto } into g
            select new
            {
                g.Key.PacienteId,
                g.Key.Periodo,
                g.Key.Monto,
                Saldo = g.Key.Monto - (g.Sum(p => p.Monto) ?? 0m),
                Vencida = g.Key.FechaVencimiento < hoy,
                Proxima = g.Key.FechaVencimiento >= hoy && g.Key.FechaVencimiento < limite,
            };

        return saldos.GroupBy(_ => 1)
            .Select(g => new DashboardCobrosDto
            {
                TotalCuotasEmitidasPeriodo = g.Where(c => c.Periodo == mes).Sum(c => c.Monto),
                TotalPendiente = g.Where(c => c.Saldo > 0m).Sum(c => c.Saldo),
                TotalVencido = g.Where(c => c.Saldo > 0m && c.Vencida).Sum(c => c.Saldo),
                CantidadPacientesDeudores = g.Where(c => c.Saldo > 0m && c.Vencida)
                    .Select(c => c.PacienteId)
                    .Distinct()
                    .Count(),
                CantidadCuotasVencidas = g.Count(c => c.Saldo > 0m && c.Vencida),
                CantidadCuotasPorVencer = g.Count(c => c.Saldo > 0m && c.Proxima),
                TotalPorVencer = g.Where(c => c.Saldo > 0m && c.Proxima).Sum(c => c.Saldo),
            });
    }

    // ==========================================
    // LISTADO DE DEUDORES
    // ==========================================

    public async Task<ResultadoPago<List<DeudorPacienteDto>>> ObtenerDeudoresAsync(
        int nutricionistaId,
        string? buscar = null,
        bool? activo = null,
        CancellationToken cancellationToken = default
    )
    {
        var hoy = ObtenerHoy();

        var pendientes = await ConsultarCuotasPendientes(nutricionistaId, buscar, activo, hoy)
            .ToListAsync(cancellationToken);

        var deudores = pendientes
            .GroupBy(c => c.PacienteId)
            .Select(g => new
            {
                Cuotas = g.ToList(),

                Vencidas = g.Where(c => c.FechaVencimiento < hoy)
                    .OrderBy(c => c.FechaVencimiento)
                    .ThenBy(c => c.CuotaId)
                    .ToList(),
            })
            .Where(g => g.Vencidas.Count > 0)
            .Select(g =>
            {
                var primera = g.Vencidas[0];

                return new DeudorPacienteDto
                {
                    PacienteId = primera.PacienteId,

                    Nombre = primera.Nombre,

                    Apellido = primera.Apellido,

                    Telefono = primera.Telefono,

                    Activo = primera.PacienteActivo,

                    TotalVencido = g.Vencidas.Sum(c => c.SaldoPendiente),

                    TotalPendiente = g.Cuotas.Sum(c => c.SaldoPendiente),

                    CantidadCuotasVencidas = g.Vencidas.Count,

                    VencimientoMasAntiguo = primera.FechaVencimiento,

                    DiasVencido = hoy.DayNumber - primera.FechaVencimiento.DayNumber,

                    CuotasVencidas = g.Vencidas.Select(MapearCuota).ToList(),
                };
            })
            .OrderByDescending(d => d.TotalVencido)
            .ThenByDescending(d => d.DiasVencido)
            .ThenBy(d => d.PacienteId)
            .ToList();

        return Exito(deudores);
    }

    // ==========================================
    // PRÓXIMOS VENCIMIENTOS
    // ==========================================

    public async Task<ResultadoPago<List<CuotaPendienteCobroDto>>> ObtenerVencimientosAsync(
        int nutricionistaId,
        int dias = 7,
        CancellationToken cancellationToken = default
    )
    {
        if (dias < 1 || dias > 90)
        {
            return Error<List<CuotaPendienteCobroDto>>("El rango debe ser de 1 a 90 días.");
        }

        var hoy = ObtenerHoy();

        var cuotas = await ConsultarCuotasPendientes(
            nutricionistaId,
            desdeVencimiento: hoy,
            hastaVencimiento: hoy.AddDays(dias)
        )
            .OrderBy(c => c.FechaVencimiento)
            .ThenBy(c => c.CuotaId)
            .Select(c => MapearCuota(c))
            .ToListAsync(cancellationToken);

        return Exito(cuotas);
    }

    // ==========================================
    // GESTIÓN MENSUAL DE PACIENTES
    // ==========================================

    public async Task<ResultadoPago<GestionMensualCobrosDto>> ObtenerPacientesMensualAsync(
        int nutricionistaId,
        DateOnly? periodo = null,
        string? buscar = null,
        bool? activo = null,
        string? estado = null,
        CancellationToken cancellationToken = default
    )
    {
        var hoy = ObtenerHoy();

        var mes = periodo ?? new DateOnly(hoy.Year, hoy.Month, 1);

        if (mes == default || mes.Day != 1)
        {
            return Error<GestionMensualCobrosDto>("El período debe ser el primer día del mes.");
        }

        var filtro = string.IsNullOrWhiteSpace(estado) ? null : estado.Trim();

        var estados = new[] { "SinCuota", "Pendiente", "Parcial", "Pagada", "Vencida", "Anulada" };

        if (filtro is not null && !estados.Contains(filtro, StringComparer.OrdinalIgnoreCase))
        {
            return Error<GestionMensualCobrosDto>("El estado financiero no es válido.");
        }

        // ==========================================
        // PACIENTES Y CUOTAS DEL PERÍODO
        // ==========================================

        var filas = await ConsultarGestionMensual(nutricionistaId, mes, hoy).ToListAsync(cancellationToken);

        // ==========================================
        // RESUMEN FINANCIERO DEL PERÍODO
        // ==========================================

        var emitidas = filas
            .Where(p => p.Cuota is not null && p.Cuota.Estado != EstadoCuotaPaciente.Anulada)
            .Select(p => p.Cuota!)
            .ToList();

        var resumen = new ResumenGestionMensualDto
        {
            TotalPacientes = filas.Count,

            PacientesActivosSinCuota = filas.Count(p => p.PuedeGenerarCuota),

            CantidadCuotasEmitidas = emitidas.Count,

            CantidadCuotasAnuladas = filas.Count(p =>
                p.Cuota?.Estado == EstadoCuotaPaciente.Anulada
            ),

            TotalCuotasEmitidas = emitidas.Sum(c => c.Monto),

            TotalAbonado = emitidas.Sum(c => c.MontoAbonado),

            TotalPendiente = emitidas.Sum(c => c.SaldoPendiente),

            TotalVencido = emitidas.Where(c => c.Vencida).Sum(c => c.SaldoPendiente),
        };

        // ==========================================
        // FILTROS
        // ==========================================

        IEnumerable<PacienteGestionMensualDto> consulta = filas;

        if (activo.HasValue)
        {
            consulta = consulta.Where(p => p.Activo == activo.Value);
        }

        // ==========================================
        // BUSCADOR
        // ==========================================

        if (!string.IsNullOrWhiteSpace(buscar))
        {
            var termino = buscar.Trim();

            var comparador = System.Globalization.CultureInfo.GetCultureInfo("es-AR").CompareInfo;

            const System.Globalization.CompareOptions opciones =
                System.Globalization.CompareOptions.IgnoreCase
                | System.Globalization.CompareOptions.IgnoreNonSpace;

            consulta = consulta.Where(p =>
                comparador.IndexOf(p.Nombre + " " + p.Apellido, termino, opciones) >= 0
                || comparador.IndexOf(p.Apellido + " " + p.Nombre, termino, opciones) >= 0
            );
        }

        // ==========================================
        // FILTRO POR ESTADO FINANCIERO
        // ==========================================

        if (filtro is not null)
        {
            consulta = consulta.Where(p =>
                string.Equals(filtro, "Vencida", StringComparison.OrdinalIgnoreCase)
                    ? p.Cuota?.Vencida == true
                    : string.Equals(p.Estado, filtro, StringComparison.OrdinalIgnoreCase)
            );
        }

        // ==========================================
        // RESPUESTA
        // ==========================================

        return Exito(
            new GestionMensualCobrosDto
            {
                Periodo = mes,

                FechaCorte = hoy,

                Resumen = resumen,

                Pacientes = consulta
                    .OrderBy(p => p.Apellido)
                    .ThenBy(p => p.Nombre)
                    .ThenBy(p => p.PacienteId)
                    .ToList(),
            }
        );
    }

    internal IQueryable<PacienteGestionMensualDto> ConsultarGestionMensual(
        int nutricionistaId,
        DateOnly mes,
        DateOnly hoy
    )
    {
        // El índice único por paciente y período garantiza como máximo una cuota por fila.
        return
            from p in _context.Pacientes.AsNoTracking()
            where p.NutricionistaId == nutricionistaId
            join c in _context.CuotasPacientes.Where(c => c.Periodo == mes)
                on p.Id equals c.PacienteId into cuotas
            from cuota in cuotas.DefaultIfEmpty()
            select MapearGestionMensual(
                p.Id, p.Nombre, p.Apellido, p.Activo, cuota, hoy,
                cuota == null ? 0m : cuota.Pagos.Sum(pago => pago.Monto) ?? 0m,
                cuota == null ? 0 : cuota.Pagos.Count()
            );
    }

    private static PacienteGestionMensualDto MapearGestionMensual(
        int pacienteId,
        string nombre,
        string apellido,
        bool activo,
        CuotaPaciente? entidad,
        DateOnly hoy,
        decimal abonado,
        int cantidadPagos
    )
    {
        var cuota = entidad is null
            ? null
            : CuotaPacienteService.MapearCuota(entidad, hoy, abonado, cantidadPagos);

        return new PacienteGestionMensualDto
        {
            PacienteId = pacienteId,
            Nombre = nombre,
            Apellido = apellido,
            Activo = activo,
            Estado = cuota?.Estado.ToString() ?? "SinCuota",
            Cuota = cuota,
            PuedeGenerarCuota = activo && cuota is null,
            PuedeRegistrarCobro =
                cuota is not null
                && cuota.Estado != EstadoCuotaPaciente.Anulada
                && cuota.Estado != EstadoCuotaPaciente.Pagada
                && cuota.SaldoPendiente > 0m,
        };
    }

    // ==========================================
    // CONSULTA COMPARTIDA DE CUOTAS
    // ==========================================

    internal IQueryable<CuotaResumen> ConsultarCuotasPendientes(
        int nutricionistaId,
        string? buscar = null,
        bool? activo = null,
        DateOnly? fechaCorte = null,
        DateOnly? desdeVencimiento = null,
        DateOnly? hastaVencimiento = null
    )
    {
        var query = _context
            .CuotasPacientes.AsNoTracking()
            .Where(c => !c.Anulada && c.Paciente.NutricionistaId == nutricionistaId);

        if (activo is bool estado)
        {
            query = query.Where(c => c.Paciente.Activo == estado);
        }

        if (!string.IsNullOrWhiteSpace(buscar))
        {
            var termino = $"%{buscar.Trim()}%";

            query = query.Where(c =>
                EF.Functions.ILike(c.Paciente.Nombre, termino)
                || EF.Functions.ILike(c.Paciente.Apellido, termino)
                || EF.Functions.ILike(c.Paciente.Nombre + " " + c.Paciente.Apellido, termino)
            );
        }

        if (fechaCorte is DateOnly corte)
        {
            query = query.Where(c =>
                _context.CuotasPacientes.Any(v =>
                    v.PacienteId == c.PacienteId
                    && !v.Anulada
                    && v.FechaVencimiento < corte
                    && v.Monto > (v.Pagos.Sum(p => p.Monto) ?? 0m)
                )
            );
        }

        if (desdeVencimiento is DateOnly desde)
        {
            query = query.Where(c => c.FechaVencimiento >= desde);
        }

        if (hastaVencimiento is DateOnly hasta)
        {
            query = query.Where(c => c.FechaVencimiento < hasta);
        }

        // Conservar cuotas sin pagos y filtrar el saldo sobre la suma de todos sus abonos.
        return
            from c in query
            from pago in c.Pagos.DefaultIfEmpty()
            group pago by new
            {
                c.Id,
                c.PacienteId,
                c.Paciente.Nombre,
                c.Paciente.Apellido,
                Telefono = c.Paciente.PhoneNumber,
                PacienteActivo = c.Paciente.Activo,
                c.Concepto,
                c.Periodo,
                c.FechaVencimiento,
                c.Monto,
            } into g
            where g.Key.Monto > (g.Sum(p => p.Monto) ?? 0m)
            select new CuotaResumen
            {
                CuotaId = g.Key.Id,
                PacienteId = g.Key.PacienteId,
                Nombre = g.Key.Nombre,
                Apellido = g.Key.Apellido,
                Telefono = g.Key.Telefono,
                PacienteActivo = g.Key.PacienteActivo,
                Concepto = g.Key.Concepto,
                Periodo = g.Key.Periodo,
                FechaVencimiento = g.Key.FechaVencimiento,
                Monto = g.Key.Monto,
                MontoAbonado = g.Sum(p => p.Monto) ?? 0m,
            };
    }

    // ==========================================
    // MAPPER
    // ==========================================

    private static CuotaPendienteCobroDto MapearCuota(CuotaResumen c)
    {
        return new CuotaPendienteCobroDto
        {
            CuotaId = c.CuotaId,

            PacienteId = c.PacienteId,

            Nombre = c.Nombre,

            Apellido = c.Apellido,

            PacienteActivo = c.PacienteActivo,

            Concepto = c.Concepto,

            Periodo = c.Periodo,

            FechaVencimiento = c.FechaVencimiento,

            Monto = c.Monto,

            MontoAbonado = c.MontoAbonado,

            SaldoPendiente = c.SaldoPendiente,
        };
    }

    // ==========================================
    // FECHA LOCAL
    // ==========================================

    private static DateOnly ObtenerHoy()
    {
        return CriterioVencimientos.ObtenerHoy();
    }

    // ==========================================
    // RESPUESTAS
    // ==========================================

    private static ResultadoPago<T> Exito<T>(T datos)
    {
        return new ResultadoPago<T>
        {
            Exitoso = true,
            Datos = datos,
            TipoError = TipoErrorPago.Ninguno,
        };
    }

    private static ResultadoPago<T> Error<T>(string error)
    {
        return new ResultadoPago<T>
        {
            Exitoso = false,
            Error = error,
            TipoError = TipoErrorPago.Validacion,
        };
    }

    // ==========================================
    // PROYECCIÓN INTERNA
    // ==========================================

    internal sealed class CuotaResumen
    {
        public int CuotaId { get; set; }

        public int PacienteId { get; set; }

        public string Nombre { get; set; } = string.Empty;

        public string Apellido { get; set; } = string.Empty;

        public string? Telefono { get; set; }

        public bool PacienteActivo { get; set; }

        public string Concepto { get; set; } = string.Empty;

        public DateOnly Periodo { get; set; }

        public DateOnly FechaVencimiento { get; set; }

        public decimal Monto { get; set; }

        public decimal MontoAbonado { get; set; }

        public decimal SaldoPendiente => Math.Max(0m, Monto - MontoAbonado);
    }
}
