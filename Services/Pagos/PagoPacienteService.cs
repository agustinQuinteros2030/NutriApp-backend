using Microsoft.EntityFrameworkCore;
using NutriApi.Configuracion;
using NutriApi.DTOs.Pagos;
using NutriApp.Data;
using NutriApp.Models.Pagos;

namespace NutriApi.Services.Pagos;

public class PagoPacienteService : IPagoPacienteService
{
    private readonly NutriAppDbContext _context;

    public PagoPacienteService(NutriAppDbContext context)
    {
        _context = context;
    }

    // ==========================================
    // CREAR PAGO
    // ==========================================

    public async Task<ResultadoPago<PagoPacienteDto>> CrearAsync(
        int nutricionistaId,
        int pacienteId,
        CrearPagoPacienteDto dto
    )
    {
        var pacienteExiste = await PacientePerteneceAsync(nutricionistaId, pacienteId);

        if (!pacienteExiste)
        {
            return Error<PagoPacienteDto>("Paciente no encontrado.", TipoErrorPago.NoEncontrado);
        }

        var errorValidacion = ValidarPago(dto.FechaPago, dto.ProximoVencimiento, dto.Monto);

        if (errorValidacion is not null)
        {
            return Error<PagoPacienteDto>(errorValidacion, TipoErrorPago.Validacion);
        }

        var pago = new PagoPaciente
        {
            PacienteId = pacienteId,

            FechaPago = dto.FechaPago,

            ProximoVencimiento = dto.ProximoVencimiento,

            Monto = dto.Monto,

            MetodoPago = Limpiar(dto.MetodoPago),

            Observaciones = Limpiar(dto.Observaciones),

            FechaCreacion = DateTime.UtcNow,
        };

        _context.PagosPacientes.Add(pago);

        await _context.SaveChangesAsync();

        return new ResultadoPago<PagoPacienteDto>
        {
            Exitoso = true,

            Datos = MapearPago(pago),

            TipoError = TipoErrorPago.Ninguno,
        };
    }

    // ==========================================
    // HISTORIAL
    // ==========================================

    public async Task<ResultadoPago<List<PagoPacienteDto>>> ObtenerTodosAsync(
        int nutricionistaId,
        int pacienteId,
        CancellationToken cancellationToken = default,
        PaginacionOpcional? paginacion = null
    )
    {
        var pacienteExiste = await PacientePerteneceAsync(nutricionistaId, pacienteId, cancellationToken);

        if (!pacienteExiste)
        {
            return Error<List<PagoPacienteDto>>(
                "Paciente no encontrado.",
                TipoErrorPago.NoEncontrado
            );
        }

        var pagos = await _context
            .PagosPacientes.AsNoTracking()
            .Where(p => p.PacienteId == pacienteId && p.Paciente.NutricionistaId == nutricionistaId)
            .OrderByDescending(p => p.FechaPago)
            .ThenByDescending(p => p.Id)
            .Paginar(paginacion)
            .Select(p => new PagoPacienteDto
            {
                Id = p.Id,

                PacienteId = p.PacienteId,

                CuotaPacienteId = p.CuotaPacienteId,

                FechaPago = p.FechaPago,

                ProximoVencimiento = p.ProximoVencimiento,

                Monto = p.Monto,

                MetodoPago = p.MetodoPago,

                Observaciones = p.Observaciones,

                FechaCreacion = p.FechaCreacion,
            })
            .ToListAsync(cancellationToken);

        return new ResultadoPago<List<PagoPacienteDto>>
        {
            Exitoso = true,

            Datos = pagos,

            TipoError = TipoErrorPago.Ninguno,
        };
    }

    // ==========================================
    // ESTADO ACTUAL
    // ==========================================

    public async Task<ResultadoPago<EstadoPagoPacienteDto>> ObtenerEstadoAsync(
        int nutricionistaId,
        int pacienteId,
        CancellationToken cancellationToken = default
    )
    {
        if (!await PacientePerteneceAsync(nutricionistaId, pacienteId, cancellationToken))
        {
            return Error<EstadoPagoPacienteDto>(
                "Paciente no encontrado.",
                TipoErrorPago.NoEncontrado
            );
        }

        var hoy = ObtenerHoy();

        var ultimoPago = await _context
            .PagosPacientes.AsNoTracking()
            .Where(p => p.PacienteId == pacienteId && p.Paciente.NutricionistaId == nutricionistaId)
            .OrderByDescending(p => p.FechaPago)
            .ThenByDescending(p => p.Id)
            .FirstOrDefaultAsync(cancellationToken);

        var cuotas = await _context
            .CuotasPacientes.AsNoTracking()
            .Where(c => c.PacienteId == pacienteId && c.Paciente.NutricionistaId == nutricionistaId)
            .Select(c => new
            {
                c.Anulada,
                c.FechaVencimiento,
                Saldo = c.Monto - (c.Pagos.Sum(p => p.Monto) ?? 0m),
            })
            .ToListAsync(cancellationToken);

        var dto = new EstadoPagoPacienteDto
        {
            TienePagos = ultimoPago is not null,
            TieneCuotas = cuotas.Count > 0,
            Estado = "SinRegistro",
        };

        if (ultimoPago is not null)
        {
            dto.UltimoPago = ultimoPago.FechaPago;
            dto.MontoUltimoPago = ultimoPago.Monto;
        }

        DateOnly? vencimiento = null;

        if (dto.TieneCuotas)
        {
            var pendientes = cuotas
                .Where(c => !c.Anulada && c.Saldo > 0)
                .OrderBy(c => c.FechaVencimiento)
                .ToList();

            dto.SaldoPendiente = pendientes.Sum(c => c.Saldo);
            dto.SaldoVencido = pendientes
    .Where(c => CriterioVencimientos.EstaVencido(
        c.FechaVencimiento,
        hoy
    ))
    .Sum(c => c.Saldo);

            vencimiento = pendientes.FirstOrDefault()?.FechaVencimiento;
            dto.Estado = "AlDia";
        }
        else if (ultimoPago is not null)
        {
            vencimiento = ultimoPago.ProximoVencimiento;
        }

        if (vencimiento is DateOnly fecha)
        {
            dto.ProximoVencimiento = fecha;

            dto.Vencido = CriterioVencimientos
                .EstaVencido(fecha, hoy);

            dto.VenceHoy = CriterioVencimientos
                .VenceHoy(fecha, hoy);

            dto.DiasParaVencer = CriterioVencimientos
                .DiasParaVencer(fecha, hoy);

            dto.DiasVencido = CriterioVencimientos
                .DiasVencido(fecha, hoy);

            dto.Estado =
                dto.Vencido ? "Vencido"
                : dto.VenceHoy ? "VenceHoy"
                : "AlDia";
        }
        return new ResultadoPago<EstadoPagoPacienteDto>
        {
            Exitoso = true,
            Datos = dto,
            TipoError = TipoErrorPago.Ninguno,
        };
    }

    // ==========================================
    // EDITAR PAGO
    // ==========================================

    public async Task<ResultadoPago<PagoPacienteDto>> EditarAsync(
        int nutricionistaId,
        int pacienteId,
        int pagoId,
        EditarPagoPacienteDto dto
    )
    {
        var pago = await _context.PagosPacientes.FirstOrDefaultAsync(p =>
            p.Id == pagoId
            && p.PacienteId == pacienteId
            && p.Paciente.NutricionistaId == nutricionistaId
        );

        if (pago is null)
        {
            return Error<PagoPacienteDto>("Pago no encontrado.", TipoErrorPago.NoEncontrado);
        }

        if (pago.CuotaPacienteId.HasValue)
        {
            return Error<PagoPacienteDto>(
                "Los pagos asociados a cuotas deben gestionarse desde el módulo de cobros.",
                TipoErrorPago.Validacion
            );
        }

        var errorValidacion = ValidarPago(dto.FechaPago, dto.ProximoVencimiento, dto.Monto);

        if (errorValidacion is not null)
        {
            return Error<PagoPacienteDto>(errorValidacion, TipoErrorPago.Validacion);
        }

        pago.FechaPago = dto.FechaPago;

        pago.ProximoVencimiento = dto.ProximoVencimiento;

        pago.Monto = dto.Monto;

        pago.MetodoPago = Limpiar(dto.MetodoPago);

        pago.Observaciones = Limpiar(dto.Observaciones);

        await _context.SaveChangesAsync();

        return new ResultadoPago<PagoPacienteDto>
        {
            Exitoso = true,

            Datos = MapearPago(pago),

            TipoError = TipoErrorPago.Ninguno,
        };
    }

    // ==========================================
    // OWNERSHIP
    // ==========================================

    private async Task<bool> PacientePerteneceAsync(
        int nutricionistaId,
        int pacienteId,
        CancellationToken cancellationToken = default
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
    private static string? ValidarPago(
        DateOnly fechaPago,
        DateOnly proximoVencimiento,
        decimal? monto
    )
    {
        // ==========================================
        // FECHA LOCAL
        // ==========================================

        var hoy = ObtenerHoy();

        // ==========================================
        // FECHA DE PAGO
        // ==========================================

        var errorFecha = ValidacionPago.Fecha(fechaPago, hoy);
        if (errorFecha is not null)
        {
            return errorFecha;
        }

        // ==========================================
        // PRÓXIMO VENCIMIENTO
        // ==========================================

        if (proximoVencimiento <= fechaPago)
        {
            return "El próximo vencimiento debe ser posterior a la fecha de pago.";
        }

        // ==========================================
        // MONTO
        // ==========================================

        if (monto.HasValue && monto.Value <= 0)
        {
            return "El monto debe ser mayor a cero.";
        }

        if (monto.HasValue && !ValidacionPago.TienePrecisionValida(monto.Value))
        {
            return "El importe admite hasta dos decimales.";
        }

        return null;
    }

    private static DateOnly ObtenerHoy()
    {
        return CriterioVencimientos.ObtenerHoy();
    }
    // ==========================================
    // MAPPER
    // ==========================================

    private static PagoPacienteDto MapearPago(PagoPaciente pago)
    {
        return new PagoPacienteDto
        {
            Id = pago.Id,

            PacienteId = pago.PacienteId,

            FechaPago = pago.FechaPago,

            ProximoVencimiento = pago.ProximoVencimiento,

            Monto = pago.Monto,

            MetodoPago = pago.MetodoPago,

            Observaciones = pago.Observaciones,

            FechaCreacion = pago.FechaCreacion,
            CuotaPacienteId = pago.CuotaPacienteId,
        };
    }

    // ==========================================
    // LIMPIAR STRING
    // ==========================================

    private static string? Limpiar(string? valor)
    {
        if (string.IsNullOrWhiteSpace(valor))
        {
            return null;
        }

        return valor.Trim();
    }

    // ==========================================
    // ERROR
    // ==========================================

    private static ResultadoPago<T> Error<T>(string mensaje, TipoErrorPago tipo)
    {
        return new ResultadoPago<T>
        {
            Exitoso = false,

            Error = mensaje,

            TipoError = tipo,
        };
    }
}
