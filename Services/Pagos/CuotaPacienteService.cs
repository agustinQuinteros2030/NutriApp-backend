using Microsoft.EntityFrameworkCore;
using Npgsql;
using NutriApi.Configuracion;
using NutriApi.DTOs.Pagos;
using NutriApp.Data;
using NutriApp.Enums.Pagos;
using NutriApp.Models.Pagos;

namespace NutriApi.Services.Pagos;

public class CuotaPacienteService : ICuotaPacienteService
{
    private readonly NutriAppDbContext _context;

    public CuotaPacienteService(NutriAppDbContext context)
    {
        _context = context;
    }

    // ==========================================
    // CREAR CUOTA
    // ==========================================

    public async Task<ResultadoPago<CuotaPacienteDto>> CrearAsync(
        int nutricionistaId,
        int pacienteId,
        GuardarCuotaPacienteDto dto
    )
    {
        var (resultado, _) = await CrearCuotaInternaAsync(
            nutricionistaId,
            pacienteId,
            dto,
            requiereActivo: false
        );

        return resultado;
    }

    // ==========================================
    // CREACIÓN COMPARTIDA
    // ==========================================

    private async Task<(
    ResultadoPago<CuotaPacienteDto> Resultado,
    bool Duplicada
)> CrearCuotaInternaAsync(
    int nutricionistaId,
    int pacienteId,
    GuardarCuotaPacienteDto dto,
    bool requiereActivo
)
    {
        const string errorDuplicada =
            "El paciente ya tiene una cuota para ese período.";

        try
        {
            return await ConcurrenciaCobrosPaciente.EjecutarAsync<(
                ResultadoPago<CuotaPacienteDto> Resultado,
                bool Duplicada
            )>(
                _context,
                nutricionistaId,
                pacienteId,
                () => (
                    Error<CuotaPacienteDto>(
                        "Paciente no encontrado.",
                        TipoErrorPago.NoEncontrado
                    ),
                    false
                ),
                async () =>
                {
                    var paciente = await _context
                        .Pacientes.AsNoTracking()
                        .Where(p =>
                            p.Id == pacienteId
                            && p.NutricionistaId == nutricionistaId
                        )
                        .Select(p => new
                        {
                            p.Activo,
                            Duplicada = _context.CuotasPacientes.Any(c =>
                                c.PacienteId == p.Id && c.Periodo == dto.Periodo)
                        })
                        .FirstOrDefaultAsync();

                    if (paciente is null)
                    {
                        return (
                            Error<CuotaPacienteDto>(
                                "Paciente no encontrado.",
                                TipoErrorPago.NoEncontrado
                            ),
                            false
                        );
                    }

                    if (requiereActivo && !paciente.Activo)
                    {
                        return (
                            Error<CuotaPacienteDto>(
                                "El paciente está inactivo.",
                                TipoErrorPago.Validacion
                            ),
                            false
                        );
                    }

                    var error = ValidarCuota(dto);

                    if (error is not null)
                    {
                        return (
                            Error<CuotaPacienteDto>(
                                error,
                                TipoErrorPago.Validacion
                            ),
                            false
                        );
                    }

                    if (paciente.Duplicada)
                    {
                        return (
                            Error<CuotaPacienteDto>(
                                errorDuplicada,
                                TipoErrorPago.Validacion
                            ),
                            true
                        );
                    }

                    var cuota = new CuotaPaciente
                    {
                        PacienteId = pacienteId,

                        Concepto = dto.Concepto.Trim(),

                        Periodo = dto.Periodo,

                        Monto = dto.Monto,

                        FechaVencimiento = dto.FechaVencimiento,

                        Observaciones = Limpiar(dto.Observaciones),

                        Anulada = false,

                        FechaCreacion = DateTime.UtcNow,
                    };

                    _context.CuotasPacientes.Add(cuota);

                    await _context.SaveChangesAsync();

                    return (
                        Exito(MapearCuota(cuota, ObtenerHoy())),
                        false
                    );
                }
            );
        }
        catch (DbUpdateException ex)
            when (
                ex.InnerException is PostgresException postgres
                && postgres.SqlState == PostgresErrorCodes.UniqueViolation
                && postgres.ConstraintName
                    == "UX_CuotasPacientes_Paciente_Periodo"
            )
        {
            _context.ChangeTracker.Clear();

            return (
                Error<CuotaPacienteDto>(
                    errorDuplicada,
                    TipoErrorPago.Validacion
                ),
                true
            );
        }
    }

    // ==========================================
    // GENERACIÓN MASIVA DE CUOTAS
    // ==========================================

    public async Task<ResultadoPago<ResultadoGeneracionCuotasDto>> GenerarMasivasAsync(
        int nutricionistaId,
        GenerarCuotasMasivasDto dto
    )
    {
        const int maximoPacientes = 100;

        var pacientes = dto.Pacientes;

        // ==========================================
        // VALIDAR SELECCIÓN
        // ==========================================

        if (pacientes is null || pacientes.Count == 0 || pacientes.Count > maximoPacientes)
        {
            return Error<ResultadoGeneracionCuotasDto>(
                $"Seleccioná entre 1 y {maximoPacientes} pacientes.",
                TipoErrorPago.Validacion
            );
        }

        if (
            pacientes.Any(p => p is null || p.PacienteId <= 0)
            || pacientes.Select(p => p.PacienteId).Distinct().Count() != pacientes.Count
        )
        {
            return Error<ResultadoGeneracionCuotasDto>(
                "La selección contiene pacientes inválidos o repetidos.",
                TipoErrorPago.Validacion
            );
        }

        // ==========================================
        // CONFIGURACIÓN GENERAL
        // ==========================================

        var configuracion = new GuardarCuotaPacienteDto
        {
            Concepto = dto.Concepto,

            Periodo = dto.Periodo,

            Monto = dto.Monto,

            FechaVencimiento = dto.FechaVencimiento,

            Observaciones = dto.Observaciones,
        };

        var error = ValidarCuota(configuracion);

        if (error is not null)
        {
            return Error<ResultadoGeneracionCuotasDto>(error, TipoErrorPago.Validacion);
        }

        var respuesta = new ResultadoGeneracionCuotasDto
        {
            Periodo = dto.Periodo,

            TotalSolicitadas = pacientes.Count,
        };

        // ==========================================
        // PROCESAR PACIENTES
        // ==========================================

        foreach (var paciente in pacientes)
        {
            var cuotaDto = new GuardarCuotaPacienteDto
            {
                Concepto = configuracion.Concepto,

                Periodo = configuracion.Periodo,

                Monto = paciente.Monto ?? configuracion.Monto,

                FechaVencimiento = paciente.FechaVencimiento ?? configuracion.FechaVencimiento,

                Observaciones = configuracion.Observaciones,
            };

            var (resultado, duplicada) = await CrearCuotaInternaAsync(
                nutricionistaId,
                paciente.PacienteId,
                cuotaDto,
                requiereActivo: true
            );

            var item = new ResultadoGeneracionCuotaItemDto { PacienteId = paciente.PacienteId };

            // ==========================================
            // CUOTA CREADA
            // ==========================================

            if (resultado.Exitoso && resultado.Datos is not null)
            {
                item.Estado = "Creada";

                item.Cuota = resultado.Datos;

                respuesta.Creadas++;

                respuesta.TotalEmitido += resultado.Datos.Monto;
            }
            // ==========================================
            // CUOTA DUPLICADA
            // ==========================================

            else if (duplicada)
            {
                item.Estado = "Omitida";

                item.Mensaje = resultado.Error;

                respuesta.Omitidas++;
            }
            // ==========================================
            // CUOTA RECHAZADA
            // ==========================================

            else
            {
                item.Estado = "Rechazada";

                item.Mensaje = resultado.Error;

                respuesta.Rechazadas++;
            }

            respuesta.Resultados.Add(item);
        }

        return Exito(respuesta);
    }

    // ==========================================
    // LISTAR CUOTAS
    // ==========================================

    public async Task<ResultadoPago<List<CuotaPacienteDto>>> ObtenerTodasAsync(
        int nutricionistaId,
        int pacienteId,
        CancellationToken cancellationToken = default,
        PaginacionOpcional? paginacion = null
    )
    {
        if (!await PacientePerteneceAsync(nutricionistaId, pacienteId, cancellationToken))
        {
            return Error<List<CuotaPacienteDto>>(
                "Paciente no encontrado.",
                TipoErrorPago.NoEncontrado
            );
        }

        var hoy = ObtenerHoy();
        var cuotas = await CuotasPropias(nutricionistaId, pacienteId)
            .AsNoTracking()
            .OrderByDescending(c => c.Periodo)
            .Paginar(paginacion, c => c.Id)
            .Select(c => MapearCuota(c, hoy, c.Pagos.Sum(p => p.Monto ?? 0m), c.Pagos.Count))
            .ToListAsync(cancellationToken);

        return Exito(cuotas);
    }

    // ==========================================
    // DETALLE
    // ==========================================

    public async Task<ResultadoPago<CuotaPacienteDto>> ObtenerPorIdAsync(
        int nutricionistaId,
        int pacienteId,
        int cuotaId,
        CancellationToken cancellationToken = default
    )
    {
        var cuota = await CuotasPropias(nutricionistaId, pacienteId)
            .AsNoTracking()
            .Where(c => c.Id == cuotaId)
            .Select(c => new { Cuota = c, Abonado = c.Pagos.Sum(p => p.Monto ?? 0m), Cantidad = c.Pagos.Count })
            .FirstOrDefaultAsync(cancellationToken);

        if (cuota is null)
        {
            return Error<CuotaPacienteDto>("Cuota no encontrada.", TipoErrorPago.NoEncontrado);
        }

        return Exito(MapearCuota(cuota.Cuota, ObtenerHoy(), cuota.Abonado, cuota.Cantidad));
    }

    // ==========================================
    // EDITAR
    // ==========================================

    public Task<ResultadoPago<CuotaPacienteDto>> EditarAsync(
        int nutricionistaId,
        int pacienteId,
        int cuotaId,
        GuardarCuotaPacienteDto dto
    )
    {
        return ModificarCuotaAsync(
            nutricionistaId,
            pacienteId,
            cuotaId,
            cuota =>
            {
                var error = ValidarCuota(dto);

                if (error is not null)
                {
                    return error;
                }

                if (cuota.Periodo != dto.Periodo)
                {
                    return "No se puede modificar el período de una cuota.";
                }

                cuota.Concepto = dto.Concepto.Trim();

                cuota.Monto = dto.Monto;

                cuota.FechaVencimiento = dto.FechaVencimiento;

                cuota.Observaciones = Limpiar(dto.Observaciones);

                return null;
            }
        );
    }

    // ==========================================
    // REGISTRAR PAGO
    // ==========================================

    public Task<ResultadoPago<CuotaPacienteDto>> RegistrarPagoAsync(
    int nutricionistaId,
    int pacienteId,
    int cuotaId,
    RegistrarPagoCuotaDto dto
)
    {
        return ConcurrenciaCobrosPaciente.EjecutarAsync(
            _context,
            nutricionistaId,
            pacienteId,
            () => Error<CuotaPacienteDto>(
                "Cuota no encontrada.",
                TipoErrorPago.NoEncontrado
            ),
            async () =>
            {
                var datos = await ConsultarCobro(
                    nutricionistaId, pacienteId, cuotaId, dto.ClaveIdempotencia
                ).FirstOrDefaultAsync();

                if (datos is null)
                {
                    return Error<CuotaPacienteDto>(
                        "Cuota no encontrada.",
                        TipoErrorPago.NoEncontrado
                    );
                }

                // ==========================================
                // VALIDAR CLAVE DE IDEMPOTENCIA
                // ==========================================

                if (dto.ClaveIdempotencia == Guid.Empty)
                {
                    return Error<CuotaPacienteDto>(
                        "La clave de idempotencia es obligatoria.",
                        TipoErrorPago.Validacion
                    );
                }

                var hoy = ObtenerHoy();

                var error = ValidarPagoCuota(dto, hoy);

                if (error is not null)
                {
                    return Error<CuotaPacienteDto>(
                        error,
                        TipoErrorPago.Validacion
                    );
                }

                var metodoPago = Limpiar(dto.MetodoPago);

                var observaciones = Limpiar(dto.Observaciones);

                // ==========================================
                // VERIFICAR OPERACIÓN EXISTENTE
                // ==========================================

                var cuota = datos.Cuota;
                var pagoExistente = datos.PagoExistente;

                if (pagoExistente is not null)
                {
                    var coincide =
                        pagoExistente.CuotaPacienteId == cuotaId
                        && pagoExistente.Monto == dto.Monto
                        && pagoExistente.FechaPago == dto.FechaPago
                        && pagoExistente.MetodoPago == metodoPago
                        && pagoExistente.Observaciones == observaciones;

                    if (!coincide)
                    {
                        return Error<CuotaPacienteDto>(
                            "La clave de idempotencia ya fue utilizada "
                                + "para una operación diferente.",
                            TipoErrorPago.Validacion
                        );
                    }

                    return Exito(MapearCuota(cuota, hoy, datos.Abonado, datos.Cantidad));
                }

                // ==========================================
                // VALIDAR ESTADO DE LA CUOTA
                // ==========================================

                if (cuota.Anulada)
                {
                    return Error<CuotaPacienteDto>(
                        "No se pueden registrar pagos en una cuota anulada.",
                        TipoErrorPago.Validacion
                    );
                }

                // ==========================================
                // SALDO ACTUAL
                // ==========================================

                var saldoPendiente = cuota.Monto - datos.Abonado;

                if (saldoPendiente <= 0)
                {
                    return Error<CuotaPacienteDto>(
                        "La cuota ya se encuentra pagada.",
                        TipoErrorPago.Validacion
                    );
                }

                if (dto.Monto > saldoPendiente)
                {
                    return Error<CuotaPacienteDto>(
                        "El importe supera el saldo pendiente de la cuota.",
                        TipoErrorPago.Validacion
                    );
                }

                // ==========================================
                // CREAR PAGO
                // ==========================================

                var pago = new PagoPaciente
                {
                    PacienteId = pacienteId,

                    CuotaPacienteId = cuota.Id,

                    CuotaPaciente = cuota,

                    ClaveIdempotencia = dto.ClaveIdempotencia,

                    Monto = dto.Monto,

                    FechaPago = dto.FechaPago,

                    ProximoVencimiento = cuota.FechaVencimiento,

                    MetodoPago = metodoPago,

                    Observaciones = observaciones,

                    FechaCreacion = DateTime.UtcNow,
                };

                _context.PagosPacientes.Add(pago);

                cuota.FechaActualizacion = DateTime.UtcNow;

                await _context.SaveChangesAsync();

                return Exito(MapearCuota(cuota, hoy, datos.Abonado + dto.Monto, datos.Cantidad + 1));
            }
        );
    }

    // ==========================================
    // VALIDAR PAGO DE CUOTA
    // ==========================================

    private static string? ValidarPagoCuota(RegistrarPagoCuotaDto dto, DateOnly hoy)
    {
        if (dto.Monto <= 0 || dto.Monto > 9999999999999999.99m)
        {
            return "El importe del pago no es válido.";
        }

        if (decimal.Round(dto.Monto, 2) != dto.Monto)
        {
            return "El importe admite hasta dos decimales.";
        }

        if (dto.FechaPago == default)
        {
            return "La fecha de pago es obligatoria.";
        }

        if (dto.FechaPago > hoy)
        {
            return "La fecha de pago no puede ser futura.";
        }

        if (dto.MetodoPago?.Trim().Length > 100)
        {
            return "El método de pago no puede superar los 100 caracteres.";
        }

        if (dto.Observaciones?.Trim().Length > 1000)
        {
            return "Las observaciones no pueden superar los 1000 caracteres.";
        }

        return null;
    }

    // ==========================================
    // ANULAR
    // ==========================================

    public Task<ResultadoPago<CuotaPacienteDto>> AnularAsync(
        int nutricionistaId,
        int pacienteId,
        int cuotaId
    )
    {
        return ModificarCuotaAsync(
            nutricionistaId,
            pacienteId,
            cuotaId,
            cuota =>
            {
                cuota.Anulada = true;

                return null;
            }
        );
    }

    // ==========================================
    // MODIFICACIÓN COMPARTIDA
    // ==========================================

    private Task<ResultadoPago<CuotaPacienteDto>> ModificarCuotaAsync(
    int nutricionistaId,
    int pacienteId,
    int cuotaId,
    Func<CuotaPaciente, string?> modificar
)
    {
        return ConcurrenciaCobrosPaciente.EjecutarAsync(
            _context,
            nutricionistaId,
            pacienteId,
            () => Error<CuotaPacienteDto>(
                "Cuota no encontrada.",
                TipoErrorPago.NoEncontrado
            ),
            async () =>
            {
                var datos = await CuotasPropias(nutricionistaId, pacienteId)
                    .Where(c => c.Id == cuotaId)
                    .Select(c => new { Cuota = c, TienePagos = c.Pagos.Any() })
                    .FirstOrDefaultAsync();

                if (datos is null)
                {
                    return Error<CuotaPacienteDto>(
                        "Cuota no encontrada.",
                        TipoErrorPago.NoEncontrado
                    );
                }

                var cuota = datos.Cuota;
                if (cuota.Anulada)
                {
                    return Error<CuotaPacienteDto>(
                        "No se puede modificar una cuota anulada.",
                        TipoErrorPago.Validacion
                    );
                }

                if (datos.TienePagos)
                {
                    return Error<CuotaPacienteDto>(
                        "No se puede modificar o anular una cuota que tiene pagos registrados.",
                        TipoErrorPago.Validacion
                    );
                }

                var error = modificar(cuota);

                if (error is not null)
                {
                    return Error<CuotaPacienteDto>(
                        error,
                        TipoErrorPago.Validacion
                    );
                }

                cuota.FechaActualizacion = DateTime.UtcNow;

                await _context.SaveChangesAsync();

                return Exito(MapearCuota(cuota, ObtenerHoy()));
            }
        );
    }

    // ==========================================
    // OWNERSHIP
    // ==========================================

    internal sealed record PagoPrevio(
        int? CuotaPacienteId, decimal? Monto, DateOnly FechaPago, string? MetodoPago, string? Observaciones
    );

    internal sealed record DatosCobro(CuotaPaciente Cuota, decimal Abonado, int Cantidad, PagoPrevio? PagoExistente);

    internal IQueryable<DatosCobro> ConsultarCobro(
        int nutricionistaId, int pacienteId, int cuotaId, Guid clave
    ) =>
        CuotasPropias(nutricionistaId, pacienteId)
            .Where(c => c.Id == cuotaId)
            .Select(c => new DatosCobro(
                c,
                c.Pagos.Sum(p => p.Monto ?? 0m),
                c.Pagos.Count,
                // La clave es única por paciente, incluso entre cuotas diferentes.
                _context.PagosPacientes
                    .Where(p => p.PacienteId == c.PacienteId && p.ClaveIdempotencia == clave)
                    .Select(p => new PagoPrevio(
                        p.CuotaPacienteId, p.Monto, p.FechaPago, p.MetodoPago, p.Observaciones
                    ))
                    .FirstOrDefault()
            ));

    private IQueryable<CuotaPaciente> CuotasPropias(int nutricionistaId, int pacienteId)
    {
        return _context
            .CuotasPacientes
            .Where(c =>
                c.PacienteId == pacienteId && c.Paciente.NutricionistaId == nutricionistaId
            );
    }

    private Task<bool> PacientePerteneceAsync(
        int nutricionistaId,
        int pacienteId,
        CancellationToken cancellationToken = default
    )
    {
        return _context
            .Pacientes.AsNoTracking()
            .AnyAsync(
                p => p.Id == pacienteId && p.NutricionistaId == nutricionistaId,
                cancellationToken
            );
    }

    // ==========================================
    // VALIDACIONES DE CUOTA
    // ==========================================

    private static string? ValidarCuota(GuardarCuotaPacienteDto dto)
    {
        if (string.IsNullOrWhiteSpace(dto.Concepto))
        {
            return "El concepto es obligatorio.";
        }

        if (dto.Concepto.Trim().Length > 150)
        {
            return "El concepto no puede superar los 150 caracteres.";
        }

        if (dto.Periodo == default || dto.Periodo.Day != 1)
        {
            return "El período debe representar el primer día del mes.";
        }

        if (dto.Monto <= 0 || dto.Monto > 9999999999999999.99m)
        {
            return "El monto de la cuota no es válido.";
        }

        if (decimal.Round(dto.Monto, 2) != dto.Monto)
        {
            return "El monto admite hasta dos decimales.";
        }

        if (dto.FechaVencimiento == default)
        {
            return "La fecha de vencimiento es obligatoria.";
        }

        if (dto.Observaciones?.Trim().Length > 1000)
        {
            return "Las observaciones no pueden superar los 1000 caracteres.";
        }

        return null;
    }

    // ==========================================
    // MAPPER Y ESTADO FINANCIERO
    // ==========================================

    private static CuotaPacienteDto MapearCuota(CuotaPaciente cuota, DateOnly hoy)
    {
        return MapearCuota(cuota, hoy, cuota.Pagos.Sum(p => p.Monto ?? 0m), cuota.Pagos.Count);
    }

    internal static CuotaPacienteDto MapearCuota(
        CuotaPaciente cuota,
        DateOnly hoy,
        decimal abonado,
        int cantidadPagos
    )
    {
        var saldo = cuota.Anulada ? 0m : Math.Max(0m, cuota.Monto - abonado);

        var vencida = !cuota.Anulada
       && saldo > 0
       && CriterioVencimientos.EstaVencido(
           cuota.FechaVencimiento,
           hoy
       );

        var diasVencida = vencida
            ? CriterioVencimientos.DiasVencido(
                cuota.FechaVencimiento,
                hoy
            )
            : 0;



        var estado = ObtenerEstado(cuota, abonado, saldo, vencida);

        return new CuotaPacienteDto
        {
            Id = cuota.Id,

            PacienteId = cuota.PacienteId,

            Concepto = cuota.Concepto,

            Periodo = cuota.Periodo,

            Monto = cuota.Monto,

            MontoAbonado = abonado,

            SaldoPendiente = saldo,

            FechaVencimiento = cuota.FechaVencimiento,

            Estado = estado,

            Vencida = vencida,

            DiasVencida = diasVencida,

            CantidadPagos = cantidadPagos,

            Observaciones = cuota.Observaciones,

            FechaCreacion = cuota.FechaCreacion,

            FechaActualizacion = cuota.FechaActualizacion,
        };
    }

    // ==========================================
    // OBTENER ESTADO DE CUOTA
    // ==========================================

    private static EstadoCuotaPaciente ObtenerEstado(
        CuotaPaciente cuota,
        decimal abonado,
        decimal saldo,
        bool vencida
    )
    {
        if (cuota.Anulada)
        {
            return EstadoCuotaPaciente.Anulada;
        }

        if (saldo == 0)
        {
            return EstadoCuotaPaciente.Pagada;
        }

        if (abonado > 0)
        {
            return EstadoCuotaPaciente.Parcial;
        }

        return vencida ? EstadoCuotaPaciente.Vencida : EstadoCuotaPaciente.Pendiente;
    }

    // ==========================================
    // FECHA LOCAL
    // ==========================================

    private static DateOnly ObtenerHoy()
    {
        return CriterioVencimientos.ObtenerHoy();
    }

    // ==========================================
    // LIMPIAR STRING
    // ==========================================

    private static string? Limpiar(string? valor)
    {
        return string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();
    }

    // ==========================================
    // RESPUESTA EXITOSA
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

    // ==========================================
    // RESPUESTA DE ERROR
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
