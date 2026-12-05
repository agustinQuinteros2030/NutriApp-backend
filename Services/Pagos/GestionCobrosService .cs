using Microsoft.EntityFrameworkCore;
using NutriApi.Configuracion;
using NutriApi.DTOs.Pagos;
using NutriApp.Data;
using NutriApp.Enums.Pagos;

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
    DateOnly? periodo = null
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
            .ToListAsync();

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

        var cuotas = await _context
            .CuotasPacientes.AsNoTracking()
            .Where(c =>
                !c.Anulada
                && c.Paciente.NutricionistaId == nutricionistaId
            )
            .Select(c => new
            {
                c.PacienteId,

                c.Periodo,

                c.FechaVencimiento,

                c.Monto,

                Saldo = c.Monto - (
                    c.Pagos.Sum(p => p.Monto) ?? 0m
                ),
            })
            .ToListAsync();

        // ==========================================
        // CUOTAS PENDIENTES
        // ==========================================

        var pendientes = cuotas
            .Where(c => c.Saldo > 0m)
            .ToList();

        // ==========================================
        // CUOTAS VENCIDAS
        // ==========================================

        var vencidas = pendientes
            .Where(c => c.FechaVencimiento < hoy)
            .ToList();

        // ==========================================
        // PRÓXIMOS VENCIMIENTOS
        // ==========================================

        var limiteProximosVencimientos = hoy.AddDays(7);

        var proximas = pendientes
            .Where(c =>
                c.FechaVencimiento >= hoy
                && c.FechaVencimiento < limiteProximosVencimientos
            )
            .ToList();

        var ingresoPeriodo = ingresos[^1];

        // ==========================================
        // RESPUESTA
        // ==========================================

        return Exito(
            new DashboardCobrosDto
            {
                Periodo = mes,

                FechaCorte = hoy,

                TotalCobradoPeriodo =
                    ingresoPeriodo.TotalCobrado,

                CantidadPagosPeriodo =
                    ingresoPeriodo.CantidadPagos,

                PagosSinMontoPeriodo =
                    ingresoPeriodo.PagosSinMonto,

                TotalCuotasEmitidasPeriodo = cuotas
                    .Where(c => c.Periodo == mes)
                    .Sum(c => c.Monto),

                TotalPendiente = pendientes
                    .Sum(c => c.Saldo),

                TotalVencido = vencidas
                    .Sum(c => c.Saldo),

                CantidadPacientesDeudores = vencidas
                    .Select(c => c.PacienteId)
                    .Distinct()
                    .Count(),

                CantidadCuotasVencidas = vencidas.Count,

                CantidadCuotasPorVencer = proximas.Count,

                TotalPorVencer = proximas
                    .Sum(c => c.Saldo),

                IngresosMensuales = ingresos,
            }
        );
    }

    // ==========================================
    // LISTADO DE DEUDORES
    // ==========================================

    public async Task<ResultadoPago<List<DeudorPacienteDto>>> ObtenerDeudoresAsync(
        int nutricionistaId,
        string? buscar = null,
        bool? activo = null
    )
    {
        var hoy = ObtenerHoy();

        var cuotas = await ConsultarCuotasAsync(nutricionistaId, buscar, activo, hoy);

        var pendientes = cuotas.Where(c => c.SaldoPendiente > 0).ToList();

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
        int dias = 7
    )
    {
        if (dias < 1 || dias > 90)
        {
            return Error<List<CuotaPendienteCobroDto>>("El rango debe ser de 1 a 90 días.");
        }

        var hoy = ObtenerHoy();

        var cuotas = await ConsultarCuotasAsync(
            nutricionistaId,
            desdeVencimiento: hoy,
            hastaVencimiento: hoy.AddDays(dias)
        );

        var resultado = cuotas
            .Where(c => c.SaldoPendiente > 0)
            .OrderBy(c => c.FechaVencimiento)
            .ThenBy(c => c.CuotaId)
            .Select(MapearCuota)
            .ToList();

        return Exito(resultado);
    }

    // ==========================================
    // GESTIÓN MENSUAL DE PACIENTES
    // ==========================================

    public async Task<ResultadoPago<GestionMensualCobrosDto>> ObtenerPacientesMensualAsync(
        int nutricionistaId,
        DateOnly? periodo = null,
        string? buscar = null,
        bool? activo = null,
        string? estado = null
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
        // PACIENTES DEL NUTRICIONISTA
        // ==========================================

        var pacientes = await _context
            .Pacientes.AsNoTracking()
            .Where(p => p.NutricionistaId == nutricionistaId)
            .Select(p => new
            {
                p.Id,
                p.Nombre,
                p.Apellido,
                p.Activo,
            })
            .ToListAsync();

        // ==========================================
        // CUOTAS DEL PERÍODO SELECCIONADO
        // ==========================================

        var cuotas = await _context
            .CuotasPacientes.AsNoTracking()
            .Where(c => c.Paciente.NutricionistaId == nutricionistaId && c.Periodo == mes)
            .Select(c => new
            {
                Cuota = c,

                Abonado = c.Pagos.Sum(p => p.Monto) ?? 0m,

                CantidadPagos = c.Pagos.Count(),
            })
            .ToListAsync();

        var cuotasPorPaciente = cuotas.ToDictionary(
            c => c.Cuota.PacienteId,
            c => CuotaPacienteService.MapearCuota(c.Cuota, hoy, c.Abonado, c.CantidadPagos)
        );

        // ==========================================
        // ESTADO FINANCIERO POR PACIENTE
        // ==========================================

        var filas = pacientes
            .Select(p =>
            {
                var cuota = cuotasPorPaciente.GetValueOrDefault(p.Id);

                return new PacienteGestionMensualDto
                {
                    PacienteId = p.Id,

                    Nombre = p.Nombre,

                    Apellido = p.Apellido,

                    Activo = p.Activo,

                    Estado = cuota?.Estado.ToString() ?? "SinCuota",

                    Cuota = cuota,

                    PuedeGenerarCuota = p.Activo && cuota is null,

                    PuedeRegistrarCobro =
                        cuota is not null
                        && cuota.Estado != EstadoCuotaPaciente.Anulada
                        && cuota.Estado != EstadoCuotaPaciente.Pagada
                        && cuota.SaldoPendiente > 0m,
                };
            })
            .ToList();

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

    // ==========================================
    // CONSULTA COMPARTIDA DE CUOTAS
    // ==========================================

    private async Task<List<CuotaResumen>> ConsultarCuotasAsync(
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

        return await query
            .Select(c => new CuotaResumen
            {
                CuotaId = c.Id,

                PacienteId = c.PacienteId,

                Nombre = c.Paciente.Nombre,

                Apellido = c.Paciente.Apellido,

                Telefono = c.Paciente.PhoneNumber,

                PacienteActivo = c.Paciente.Activo,

                Concepto = c.Concepto,

                Periodo = c.Periodo,

                FechaVencimiento = c.FechaVencimiento,

                Monto = c.Monto,

                MontoAbonado = c.Pagos.Sum(p => p.Monto) ?? 0m,
            })
            .ToListAsync();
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
        var zona = TimeZoneInfo.FindSystemTimeZoneById(
            ConfiguracionSeguimientoSemanal.ZonaHorariaId
        );

        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, zona));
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

    private sealed class CuotaResumen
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
