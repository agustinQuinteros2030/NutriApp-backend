using Microsoft.EntityFrameworkCore;
using Npgsql;
using NutriApi.DTOs.RegistroDiario;
using NutriApp.Models.Seguimiento;
using static NutriApi.Services.RegistroDiario.PesoRegistrado;
using static NutriApi.Utilidades.CalendarioSeguimiento;

namespace NutriApi.Services.RegistroDiario;

public partial class RegistroDiarioService
{
    private const int EspacioBloqueosSeguimientoDiario = 603257;
    private const string RegistroDiarioUnico = "IX_RegistrosDiariosPacientes_PacienteId_Fecha";

    public Task<ResultadoRegistroDiario<PesoDiarioDto>> GuardarPesoAsync(
        int pacienteId, GuardarPesoDiarioDto dto, CancellationToken token
    ) => EjecutarEscrituraDiariaAsync(pacienteId, null, async ct =>
    {
        var ahora = _reloj.GetUtcNow().UtcDateTime;
        if (dto.Fecha == default || dto.Fecha > FechaLocal(ahora))
        {
            return FechaRegistroInvalida<PesoDiarioDto>();
        }

        if (dto.PesoKg is <= 0 or > 9999.99m || decimal.Round(dto.PesoKg, 2) != dto.PesoKg)
        {
            return Error<PesoDiarioDto>(
                "Ingresá un peso positivo de hasta 9999,99 kg y con hasta dos decimales.",
                TipoErrorRegistroDiario.Validacion
            );
        }

        var dia = await BuscarRegistroDiarioAsync(pacienteId, dto.Fecha, ct);
        if (dia?.PesoKg == dto.PesoKg)
        {
            return ExitoSeguimiento(new PesoDiarioDto(dto.Fecha, dto.PesoKg, OrigenRegistroDiario));
        }

        var pesosSemanales = await LeerPesosSemanalesAsync(pacienteId, dto.Fecha, dto.Fecha, ct);
        var pesoSemanal = pesosSemanales.FirstOrDefault();
        if (pesoSemanal?.PesoKg == dto.PesoKg)
        {
            if (dia?.PesoKg is not null)
            {
                dia.PesoKg = null;
                dia.FechaActualizacion = ahora;
                await _context.SaveChangesAsync(ct);
            }

            return ExitoSeguimiento(pesoSemanal);
        }

        await GuardarCamposRegistroDiarioAsync(pacienteId, dto.Fecha, dia, r => r.PesoKg = dto.PesoKg, ahora, ct);
        return ExitoSeguimiento(new PesoDiarioDto(dto.Fecha, dto.PesoKg, OrigenRegistroDiario));
    }, token);

    public Task<ResultadoRegistroDiario<PasosDiariosDto>> GuardarPasosAsync(
        int pacienteId, GuardarPasosDiariosDto dto, CancellationToken token
    ) => EjecutarEscrituraDiariaAsync(pacienteId, null, async ct =>
    {
        var ahora = _reloj.GetUtcNow().UtcDateTime;
        if (dto.Fecha == default || dto.Fecha > FechaLocal(ahora))
        {
            return FechaRegistroInvalida<PasosDiariosDto>();
        }

        if (dto.Pasos < 0)
        {
            return Error<PasosDiariosDto>("Los pasos deben ser un entero no negativo.", TipoErrorRegistroDiario.Validacion);
        }

        if (!await _context.ConfiguracionesSeguimientoDiarioPacientes.AnyAsync(
            c => c.PacienteId == pacienteId && c.SeguimientoPasosHabilitado, ct))
        {
            return Error<PasosDiariosDto>("El seguimiento de pasos está deshabilitado.", TipoErrorRegistroDiario.Conflicto);
        }

        ahora = ahora.AddTicks(-(ahora.Ticks % TimeSpan.TicksPerMicrosecond));
        var registro = await _context.RegistrosPasosPacientes.FindAsync([pacienteId, dto.Fecha], ct);
        if (registro is null)
        {
            registro = new RegistroPasosPaciente
            {
                PacienteId = pacienteId,
                Fecha = dto.Fecha,
                Pasos = dto.Pasos,
                FechaCreacion = ahora
            };
            _context.RegistrosPasosPacientes.Add(registro);
        }
        else if (registro.Pasos != dto.Pasos)
        {
            registro.Pasos = dto.Pasos;
            registro.FechaActualizacion = ahora;
        }

        await _context.SaveChangesAsync(ct);
        return ExitoSeguimiento(new PasosDiariosDto(
            registro.PacienteId, registro.Fecha, registro.Pasos, registro.FechaCreacion, registro.FechaActualizacion
        ));
    }, token);

    public Task<ResultadoRegistroDiario<IReadOnlyList<PesoDiarioDto>>> ObtenerPesosAsync(
        int pacienteId, int? nutricionistaId, DateOnly? desde, DateOnly? hasta, CancellationToken token
    ) => ObtenerHistorialAsync(pacienteId, nutricionistaId, desde, hasta, LeerPesosAsync, token);

    public Task<ResultadoRegistroDiario<IReadOnlyList<PasosDiariosDto>>> ObtenerPasosAsync(
        int pacienteId, int? nutricionistaId, DateOnly? desde, DateOnly? hasta, CancellationToken token
    ) => ObtenerHistorialAsync(pacienteId, nutricionistaId, desde, hasta, LeerPasosAsync, token);

    public async Task<ResultadoRegistroDiario<ConfiguracionSeguimientoDiarioDto>> ObtenerConfiguracionAsync(
        int pacienteId, int nutricionistaId, CancellationToken token
    )
    {
        if (!await ExistePacienteAsync(pacienteId, nutricionistaId, token))
        {
            return PacienteNoEncontrado<ConfiguracionSeguimientoDiarioDto>();
        }

        return ExitoSeguimiento(MapearConfiguracion(await LeerConfiguracionAsync(pacienteId, token)));
    }

    public Task<ResultadoRegistroDiario<ConfiguracionSeguimientoDiarioDto>> GuardarConfiguracionAsync(
        int pacienteId, int nutricionistaId, ConfiguracionSeguimientoDiarioDto dto, CancellationToken token
    ) => EjecutarEscrituraDiariaAsync(pacienteId, nutricionistaId, async ct =>
    {
        var error = ValidarConfiguracion(dto, out var frecuencia, out var dias);
        if (error is not null)
        {
            return Error<ConfiguracionSeguimientoDiarioDto>(error, TipoErrorRegistroDiario.Validacion);
        }

        if (!await ActualizarVigenciaPasosAsync(pacienteId, dto, ct))
        {
            return Error<ConfiguracionSeguimientoDiarioDto>(
                "La configuración de pasos tiene una vigencia posterior a la fecha local actual.", TipoErrorRegistroDiario.Conflicto);
        }

        var configuracion = await _context.ConfiguracionesSeguimientoDiarioPacientes.FindAsync([pacienteId], ct);
        if (configuracion is null)
        {
            configuracion = new ConfiguracionSeguimientoDiarioPaciente { PacienteId = pacienteId };
            _context.ConfiguracionesSeguimientoDiarioPacientes.Add(configuracion);
        }

        configuracion.ObjetivoDiarioPasos = dto.ObjetivoDiarioPasos;
        configuracion.SeguimientoPasosHabilitado = dto.SeguimientoPasosHabilitado;
        configuracion.RecordatoriosPesoHabilitados = dto.RecordatoriosPesoHabilitados;
        configuracion.FrecuenciaPesaje = frecuencia;
        configuracion.DiasPesaje = dias;
        await _context.SaveChangesAsync(ct);

        return ExitoSeguimiento(MapearConfiguracion(configuracion));
    }, token);

    public async Task<ResultadoRegistroDiario<RecordatoriosSeguimientoDiarioDto>> ObtenerRecordatoriosAsync(
        int pacienteId, CancellationToken token
    )
    {
        var hoy = HoySeguimiento();
        var estado = await ConsultarRecordatorios(pacienteId, hoy).SingleOrDefaultAsync(token);
        if (estado is null)
        {
            return PacienteNoEncontrado<RecordatoriosSeguimientoDiarioDto>();
        }

        var configuracion = estado.Configuracion;
        var correspondePeso = configuracion?.RecordatoriosPesoHabilitados == true
            && (configuracion.FrecuenciaPesaje == FrecuenciaPesaje.Diaria
                || (configuracion.DiasPesaje & (1 << (DiaIso(hoy) - 1))) != 0);

        return ExitoSeguimiento(new RecordatoriosSeguimientoDiarioDto(
            hoy, correspondePeso, estado.PesoRegistrado, correspondePeso && !estado.PesoRegistrado,
            estado.FaltanPasos, MapearConfiguracion(configuracion)
        ));
    }

    internal sealed record EstadoRecordatorios(
        ConfiguracionSeguimientoDiarioPaciente? Configuracion, bool PesoRegistrado, bool FaltanPasos);

    internal IQueryable<EstadoRecordatorios> ConsultarRecordatorios(int pacienteId, DateOnly hoy)
    {
        var inicioUtc = InicioDiaUtc(hoy);
        var finUtc = InicioDiaUtc(hoy.AddDays(1));

        return
            from paciente in _context.Pacientes.AsNoTracking()
            where paciente.Id == pacienteId
            join c in _context.ConfiguracionesSeguimientoDiarioPacientes
                on paciente.Id equals c.PacienteId into configuraciones
            from config in configuraciones.DefaultIfEmpty()
            select new EstadoRecordatorios(
                config,
                _context.RegistrosDiariosPacientes.Any(r =>
                    r.PacienteId == paciente.Id && r.Fecha == hoy && r.PesoKg != null)
                || _context.SeguimientosSemanalesPacientes.Any(s =>
                    s.PacienteId == paciente.Id && s.FechaRespuesta >= inicioUtc
                    && s.FechaRespuesta < finUtc && s.PesoActual > 0),
                config != null && config.SeguimientoPasosHabilitado
                && !_context.RegistrosPasosPacientes.Any(p => p.PacienteId == paciente.Id && p.Fecha == hoy)
            );
    }

    public async Task<ResultadoRegistroDiario<ResumenSemanalSeguimientoDiarioDto>> ObtenerResumenAsync(
        int pacienteId, int? nutricionistaId, DateOnly? fecha, CancellationToken token
    )
    {
        var hoy = HoySeguimiento();
        var referencia = fecha ?? hoy;
        if (referencia == default || referencia > hoy)
        {
            return FechaRegistroInvalida<ResumenSemanalSeguimientoDiarioDto>();
        }

        if (!await ExistePacienteAsync(pacienteId, nutricionistaId, token))
        {
            return PacienteNoEncontrado<ResumenSemanalSeguimientoDiarioDto>();
        }

        var (lunes, domingo) = LimitesSemanaSeguimiento(referencia);
        var hastaDisponible = domingo > hoy ? hoy : domingo;
        var pesos = await LeerPesosAsync(pacienteId, lunes, hastaDisponible, token);
        var pasos = await LeerPasosAsync(pacienteId, lunes, hastaDisponible, token);
        var vigencias = await VigenciasObjetivosPasos.LeerAsync(_context, pacienteId, lunes, hastaDisponible, incluirSiguiente: false, token);
        var (total, promedio, cumplimiento) = VigenciasObjetivosPasos.Resumir(
            lunes, hastaDisponible, pasos.ToDictionary(p => p.Fecha, p => p.Pasos), vigencias);
        var inicioComparacion = lunes.DayNumber >= 7 ? lunes.AddDays(-7) : lunes;
        var complementos = await LecturaComplementosSeguimiento.LeerAsync(_context, pacienteId, inicioComparacion, hastaDisponible, token);
        var finComparacion = hastaDisponible.DayNumber >= 7 ? hastaDisponible.AddDays(-7) : inicioComparacion;
        var objetivo = (await LeerConfiguracionAsync(pacienteId, token))?.ObjetivoDiarioPasos;
        var pesoInicialProfesional = await _context.PerfilesPacientes.AsNoTracking()
            .Where(p => p.PacienteId == pacienteId)
            .Select(p => p.PesoInicial)
            .SingleOrDefaultAsync(token);
        var evolucion = pesos.Count >= 2
            ? new EvolucionPesoSemanalDto(
                pesos[0].Fecha, pesos[0].PesoKg, pesos[^1].Fecha, pesos[^1].PesoKg, pesos[^1].PesoKg - pesos[0].PesoKg)
            : null;

        return ExitoSeguimiento(new ResumenSemanalSeguimientoDiarioDto(lunes, domingo, pesos, pasos,
            promedio.HasValue ? Math.Round(promedio.Value, 2) : null, total.GetValueOrDefault(), cumplimiento.DiasRegistrados,
            objetivo, cumplimiento.DiasEvaluables == 0 ? null : cumplimiento.DiasCumplidos, evolucion, pesoInicialProfesional)
        {
            CumplimientoPasos = cumplimiento,
            Hidratacion = LecturaComplementosSeguimiento.ResumirHidratacion(complementos.Hidratacion.Where(d => d.Fecha >= lunes)),
            Suplementacion = LecturaComplementosSeguimiento.ResumirSuplementacion(complementos.Suplementacion.Where(d => d.Fecha >= lunes)),
            ComplementosSemanaAnterior = inicioComparacion == lunes ? null : new ComplementosSemanaAnteriorDto(inicioComparacion, finComparacion,
                LecturaComplementosSeguimiento.ResumirHidratacion(complementos.Hidratacion.Where(d => d.Fecha <= finComparacion)),
                LecturaComplementosSeguimiento.ResumirSuplementacion(complementos.Suplementacion.Where(d => d.Fecha <= finComparacion)))
        });
    }

    private async Task<ResultadoRegistroDiario<T>> ObtenerHistorialAsync<T>(
        int pacienteId, int? nutricionistaId, DateOnly? desde, DateOnly? hasta,
        Func<int, DateOnly, DateOnly, CancellationToken, Task<T>> leer, CancellationToken token
    )
    {
        if (desde is not DateOnly inicio || hasta is not DateOnly fin || inicio == default
            || inicio > fin || fin > HoySeguimiento())
        {
            return Error<T>(
                "Indicá un rango inclusivo válido desde y hasta, sin fechas futuras.", TipoErrorRegistroDiario.Validacion
            );
        }

        if (!await ExistePacienteAsync(pacienteId, nutricionistaId, token))
        {
            return PacienteNoEncontrado<T>();
        }

        return ExitoSeguimiento(await leer(pacienteId, inicio, fin, token));
    }

    private async Task<IReadOnlyList<PesoDiarioDto>> LeerPesosAsync(
        int pacienteId, DateOnly desde, DateOnly hasta, CancellationToken token
    )
    {
        var diarios = await _context.RegistrosDiariosPacientes.AsNoTracking()
            .Where(r => r.PacienteId == pacienteId && r.Fecha >= desde && r.Fecha <= hasta && r.PesoKg != null)
            .Select(r => new PesoDiarioDto(r.Fecha, r.PesoKg!.Value, OrigenRegistroDiario))
            .ToListAsync(token);
        var semanales = await LeerPesosSemanalesAsync(pacienteId, desde, hasta, token);

        return CombinarPesosPorFecha(diarios, semanales);
    }

    private async Task<IReadOnlyList<PesoDiarioDto>> LeerPesosSemanalesAsync(
        int pacienteId, DateOnly desde, DateOnly hasta, CancellationToken token
    )
    {
        var inicioUtc = InicioDiaUtc(desde);
        var finUtc = InicioDiaUtc(hasta.AddDays(1));
        var respuestas = await _context.SeguimientosSemanalesPacientes.AsNoTracking()
            .Where(s => s.PacienteId == pacienteId && s.FechaRespuesta >= inicioUtc && s.FechaRespuesta < finUtc
                && s.PesoActual > 0)
            .OrderByDescending(s => s.FechaRespuesta)
            .ThenByDescending(s => s.Id)
            .Select(s => new { s.FechaRespuesta, s.PesoActual })
            .ToListAsync(token);

        return respuestas.Select(s => new PesoDiarioDto(
            FechaLocal(s.FechaRespuesta), s.PesoActual, OrigenSeguimientoSemanal
        )).ToArray();
    }

    private async Task<IReadOnlyList<PasosDiariosDto>> LeerPasosAsync(
        int pacienteId, DateOnly desde, DateOnly hasta, CancellationToken token
    ) => await _context.RegistrosPasosPacientes.AsNoTracking()
        .Where(p => p.PacienteId == pacienteId && p.Fecha >= desde && p.Fecha <= hasta)
        .OrderBy(p => p.Fecha)
        .Select(p => new PasosDiariosDto(p.PacienteId, p.Fecha, p.Pasos, p.FechaCreacion, p.FechaActualizacion))
        .ToListAsync(token);

    private Task<bool> ExistePacienteAsync(int pacienteId, int? nutricionistaId, CancellationToken token) =>
        _context.Pacientes.AsNoTracking().AnyAsync(
            p => p.Id == pacienteId && (!nutricionistaId.HasValue || p.NutricionistaId == nutricionistaId), token
        );

    private Task<RegistroDiarioPaciente?> BuscarRegistroDiarioAsync(
        int pacienteId, DateOnly fecha, CancellationToken token
    ) => _context.RegistrosDiariosPacientes.SingleOrDefaultAsync(r => r.PacienteId == pacienteId && r.Fecha == fecha, token);

    private async Task GuardarCamposRegistroDiarioAsync(
        int pacienteId, DateOnly fecha, RegistroDiarioPaciente? registro,
        Action<RegistroDiarioPaciente> aplicarCampos, DateTime ahora, CancellationToken token
    )
    {
        if (registro is not null)
        {
            aplicarCampos(registro);
            registro.FechaActualizacion = ahora;
            await _context.SaveChangesAsync(token);
            return;
        }

        var nuevo = new RegistroDiarioPaciente { PacienteId = pacienteId, Fecha = fecha, FechaCreacion = ahora };
        aplicarCampos(nuevo);
        _context.RegistrosDiariosPacientes.Add(nuevo);

        try
        {
            await _context.SaveChangesAsync(token);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: RegistroDiarioUnico
        })
        {
            // El check-in pudo crear la fila durante el alta. Aplicar solo los campos de este guardado.
            _context.Entry(nuevo).State = EntityState.Detached;
            registro = await BuscarRegistroDiarioAsync(pacienteId, fecha, token);
            if (registro is null)
            {
                throw;
            }

            aplicarCampos(registro);
            registro.FechaActualizacion = ahora;
            await _context.SaveChangesAsync(token);
        }
    }

    private Task<ConfiguracionSeguimientoDiarioPaciente?> LeerConfiguracionAsync(int pacienteId, CancellationToken token) =>
        _context.ConfiguracionesSeguimientoDiarioPacientes.AsNoTracking()
            .SingleOrDefaultAsync(c => c.PacienteId == pacienteId, token);

    private Task<ResultadoRegistroDiario<T>> EjecutarEscrituraDiariaAsync<T>(
        int pacienteId, int? nutricionistaId,
        Func<CancellationToken, Task<ResultadoRegistroDiario<T>>> operacion, CancellationToken token
    ) => _context.Database.CreateExecutionStrategy().ExecuteAsync(async ct =>
    {
        _context.ChangeTracker.Clear();
        if (!await ExistePacienteAsync(pacienteId, nutricionistaId, ct))
        {
            return PacienteNoEncontrado<T>();
        }

        await using var transaccion = _context.Database.IsRelational()
            ? await _context.Database.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted, ct)
            : null;
        if (transaccion is not null)
        {
            await _context.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT pg_advisory_xact_lock({EspacioBloqueosSeguimientoDiario}, {pacienteId})", ct
            );
        }

        var resultado = await operacion(ct);
        if (transaccion is not null && resultado.Exitoso)
        {
            await transaccion.CommitAsync(ct);
        }
        return resultado;
    }, token);

    private static string? ValidarConfiguracion(
        ConfiguracionSeguimientoDiarioDto dto, out FrecuenciaPesaje? frecuencia, out int dias
    )
    {
        frecuencia = null;
        dias = 0;
        if (dto.ObjetivoDiarioPasos < 0)
        {
            return "El objetivo diario de pasos debe ser no negativo.";
        }

        if (dto.FrecuenciaPesaje is not null)
        {
            if (!Enum.TryParse<FrecuenciaPesaje>(dto.FrecuenciaPesaje, true, out var valor)
                || !string.Equals(Enum.GetName(valor), dto.FrecuenciaPesaje, StringComparison.OrdinalIgnoreCase))
            {
                return "Elegí una frecuencia de pesaje válida.";
            }
            frecuencia = valor;
        }

        var seleccion = dto.DiasPesaje ?? [];
        if (seleccion.Count > 7 || seleccion.Any(d => d is < 1 or > 7)
            || seleccion.Distinct().Count() != seleccion.Count)
        {
            return "Indicá días ISO únicos entre 1 (lunes) y 7 (domingo).";
        }

        var compatible = frecuencia switch
        {
            FrecuenciaPesaje.Diaria => seleccion.Count == 0,
            FrecuenciaPesaje.Semanal => seleccion.Count == 1,
            FrecuenciaPesaje.DiasSeleccionados => seleccion.Count > 0,
            _ => !dto.RecordatoriosPesoHabilitados && seleccion.Count == 0
        };
        if (!compatible)
        {
            return "Los días de pesaje y la activación deben coincidir con la frecuencia elegida.";
        }

        foreach (var dia in seleccion)
        {
            dias |= 1 << (dia - 1);
        }
        return null;
    }

    private static ConfiguracionSeguimientoDiarioDto MapearConfiguracion(ConfiguracionSeguimientoDiarioPaciente? configuracion)
    {
        var mascara = configuracion?.DiasPesaje ?? 0;
        return new ConfiguracionSeguimientoDiarioDto(
            configuracion?.ObjetivoDiarioPasos,
            configuracion?.SeguimientoPasosHabilitado ?? false,
            configuracion?.RecordatoriosPesoHabilitados ?? false,
            configuracion?.FrecuenciaPesaje?.ToString(),
            Enumerable.Range(1, 7).Where(d => (mascara & (1 << (d - 1))) != 0).ToArray()
        );
    }

    private DateOnly HoySeguimiento() => FechaLocal(_reloj.GetUtcNow().UtcDateTime);

    private static ResultadoRegistroDiario<T> ExitoSeguimiento<T>(T datos) => new() { Exitoso = true, Datos = datos };

    private static ResultadoRegistroDiario<T> PacienteNoEncontrado<T>() =>
        Error<T>("Paciente no encontrado.", TipoErrorRegistroDiario.NoEncontrado);

    private static ResultadoRegistroDiario<T> FechaRegistroInvalida<T>() =>
        Error<T>("Indicá una fecha válida que no sea futura.", TipoErrorRegistroDiario.Validacion);
}
