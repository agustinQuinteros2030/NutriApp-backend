using Microsoft.EntityFrameworkCore;
using NutriApi.DTOs.RegistroDiario;
using NutriApi.Services.Dietas;
using NutriApp.Data;
using NutriApp.Models.Seguimiento;
using static NutriApi.Utilidades.CalendarioSeguimiento;

namespace NutriApi.Services.RegistroDiario;

public sealed class ComplementosSeguimientoService(NutriAppDbContext context, TimeProvider reloj)
{
    private const int MaxMililitrosPorRegistro = 10000;
    private const int MaxDiasConsulta = 31;

    public Task<ResultadoRegistroDiario<RegistroHidratacionDto>> CrearConsumoAsync(int pacienteId, CrearConsumoAguaDto dto,
        CancellationToken token) => EscribirAsync(pacienteId, async ct =>
    {
        var ahora = AhoraUtc();
        if (!FechaValida(dto.Fecha, ahora) || !CantidadValida(dto.Mililitros) || dto.ClaveIdempotencia == Guid.Empty)
        {
            return Error<RegistroHidratacionDto>("Indicá una fecha válida, entre 1 y 10000 mililitros y una clave de idempotencia UUID.");
        }

        var previo = await context.RegistrosHidratacionPacientes.AsNoTracking()
            .SingleOrDefaultAsync(r => r.PacienteId == pacienteId && r.ClaveIdempotencia == dto.ClaveIdempotencia, ct);
        if (previo is not null)
        {
            var repeticion = previo.Fecha == dto.Fecha && previo.MililitrosIniciales == dto.Mililitros;
            return repeticion && previo.FechaEliminacionUtc is null ? Exito(MapearAgua(previo))
                : Error<RegistroHidratacionDto>("La clave ya se usó para otro consumo o para un registro eliminado.", TipoErrorRegistroDiario.Conflicto);
        }

        var dia = await FijarHidratacionAsync(pacienteId, dto.Fecha, ct);
        dia.ConsumoCeroDeclarado = false;
        var registro = new RegistroHidratacionPaciente
        {
            Id = Guid.NewGuid(), PacienteId = pacienteId, Fecha = dto.Fecha, ClaveIdempotencia = dto.ClaveIdempotencia,
            MililitrosIniciales = dto.Mililitros, Mililitros = dto.Mililitros, FechaCreacionUtc = ahora
        };
        context.RegistrosHidratacionPacientes.Add(registro);
        await context.SaveChangesAsync(ct);
        return Exito(MapearAgua(registro));
    }, token);

    public Task<ResultadoRegistroDiario<RegistroHidratacionDto>> CorregirConsumoAsync(int pacienteId, Guid id,
        CorregirConsumoAguaDto dto, CancellationToken token) => EscribirAsync(pacienteId, async ct =>
    {
        if (!CantidadValida(dto.Mililitros))
        {
            return Error<RegistroHidratacionDto>("Indicá entre 1 y 10000 mililitros.");
        }

        var registro = await context.RegistrosHidratacionPacientes.SingleOrDefaultAsync(r => r.Id == id
            && r.PacienteId == pacienteId && r.FechaEliminacionUtc == null, ct);
        if (registro is null)
        {
            return Error<RegistroHidratacionDto>("Consumo no encontrado.", TipoErrorRegistroDiario.NoEncontrado);
        }

        if (registro.Mililitros != dto.Mililitros)
        {
            registro.Mililitros = dto.Mililitros;
            registro.FechaActualizacionUtc = AhoraUtc();
            await context.SaveChangesAsync(ct);
        }
        return Exito(MapearAgua(registro));
    }, token);

    public Task<ResultadoRegistroDiario<bool>> EliminarConsumoAsync(int pacienteId, Guid id,
        CancellationToken token) => EscribirAsync(pacienteId, async ct =>
    {
        var registro = await context.RegistrosHidratacionPacientes.SingleOrDefaultAsync(r => r.Id == id && r.PacienteId == pacienteId, ct);
        if (registro is null)
        {
            return Error<bool>("Consumo no encontrado.", TipoErrorRegistroDiario.NoEncontrado);
        }

        if (registro.FechaEliminacionUtc is null)
        {
            registro.FechaEliminacionUtc = AhoraUtc();
            await context.SaveChangesAsync(ct);
        }
        return Exito(true);
    }, token);

    public Task<ResultadoRegistroDiario<HidratacionDiaDto>> DeclararConsumoCeroAsync(int pacienteId, DeclararConsumoCeroDto dto,
        CancellationToken token) => EscribirAsync(pacienteId, async ct =>
    {
        if (!FechaValida(dto.Fecha, reloj.GetUtcNow().UtcDateTime))
        {
            return Error<HidratacionDiaDto>("Indicá una fecha válida que no sea futura.");
        }

        if (dto.ConsumoCero && await context.RegistrosHidratacionPacientes.AnyAsync(r => r.PacienteId == pacienteId
            && r.Fecha == dto.Fecha && r.FechaEliminacionUtc == null, ct))
        {
            return Error<HidratacionDiaDto>("Ya hay consumos registrados para ese día.", TipoErrorRegistroDiario.Conflicto);
        }

        var dia = dto.ConsumoCero ? await FijarHidratacionAsync(pacienteId, dto.Fecha, ct)
            : await context.ComplementosDiasPacientes.FindAsync([pacienteId, dto.Fecha], ct);
        if (dia is not null)
        {
            dia.ConsumoCeroDeclarado = dto.ConsumoCero;
            await context.SaveChangesAsync(ct);
        }

        var periodo = await LecturaComplementosSeguimiento.LeerAsync(context, pacienteId, dto.Fecha, dto.Fecha, ct, incluirTomas: false);
        return Exito(periodo.Hidratacion[0]);
    }, token);

    public Task<ResultadoRegistroDiario<TomaSuplementoDto>> GuardarTomaAsync(int pacienteId, GuardarTomaSuplementoDto dto,
        CancellationToken token) => EscribirAsync(pacienteId, async ct =>
    {
        var ahora = AhoraUtc();
        DateTime? ejecucion = dto.FechaEjecucionUtc is { } hora ? PrecisionPostgres(hora.UtcDateTime) : null;
        if (!FechaValida(dto.Fecha, ahora) || !Enum.TryParse<EstadoTomaSuplemento>(dto.Estado, true, out var estado)
            || !string.Equals(Enum.GetName(estado), dto.Estado, StringComparison.OrdinalIgnoreCase)
            || estado != EstadoTomaSuplemento.SinInformar && dto.Prevista == false
            || ejecucion is DateTime instante && (estado != EstadoTomaSuplemento.Realizada || instante > ahora || FechaLocal(instante) != dto.Fecha))
        {
            return Error<TomaSuplementoDto>("Revisá la fecha, el estado y la hora de ejecución de la toma.");
        }

        var dia = await context.ComplementosDiasPacientes.FindAsync([pacienteId, dto.Fecha], ct);
        var vigencia = dia?.VigenciaSuplementacionId is long fija
            ? await context.VigenciasComplementosPacientes.AsNoTracking().SingleAsync(v => v.PacienteId == pacienteId && v.Id == fija, ct)
            : await VigenciasComplementos.LeerAlDiaAsync(context, pacienteId, dto.Fecha, ct);
        var indicacion = VigenciasComplementos.Aplica(vigencia, dto.Fecha) && vigencia!.DietaId == dto.DietaId
            ? VigenciasComplementos.LeerIndicaciones(vigencia).SingleOrDefault(i => i.ItemSuplementacionId == dto.ItemSuplementacionId) : null;
        if (indicacion is null)
        {
            return Error<TomaSuplementoDto>("Indicación no encontrada para la fecha.", TipoErrorRegistroDiario.NoEncontrado);
        }

        var registro = await context.RegistrosTomasSuplementosPacientes.FindAsync([pacienteId, dto.Fecha, dto.ItemSuplementacionId], ct);
        var prevista = estado != EstadoTomaSuplemento.SinInformar || (dto.Prevista ?? (registro is not null));
        if (!prevista)
        {
            if (registro is not null)
            {
                context.RegistrosTomasSuplementosPacientes.Remove(registro);
                await context.SaveChangesAsync(ct);
            }
            return Exito(LecturaComplementosSeguimiento.MapearToma(indicacion, null));
        }

        dia ??= AgregarDia(pacienteId, dto.Fecha);
        dia.VigenciaSuplementacionId ??= vigencia!.Id;
        var fechaEjecucion = estado == EstadoTomaSuplemento.Realizada
            ? ejecucion ?? registro?.FechaEjecucionUtc ?? (dto.Fecha == FechaLocal(ahora) ? ahora : null) : null;
        if (registro is null)
        {
            registro = new RegistroTomaSuplementoPaciente
            {
                PacienteId = pacienteId, Fecha = dto.Fecha, ItemSuplementacionId = dto.ItemSuplementacionId,
                Estado = estado, FechaEjecucionUtc = fechaEjecucion, FechaCreacionUtc = ahora
            };
            context.RegistrosTomasSuplementosPacientes.Add(registro);
        }
        else if (registro.Estado != estado || registro.FechaEjecucionUtc != fechaEjecucion)
        {
            registro.Estado = estado;
            registro.FechaEjecucionUtc = fechaEjecucion;
            registro.FechaActualizacionUtc = ahora;
        }

        await context.SaveChangesAsync(ct);
        return Exito(LecturaComplementosSeguimiento.MapearToma(indicacion, registro));
    }, token);

    public Task<ResultadoRegistroDiario<IReadOnlyList<HidratacionDiaDto>>> ObtenerHidratacionAsync(int pacienteId, int? nutricionistaId,
        DateOnly? fecha, DateOnly? desde, DateOnly? hasta, CancellationToken token) => LeerAsync(pacienteId, nutricionistaId, fecha, desde, hasta,
        async (inicio, fin) => (await LecturaComplementosSeguimiento.LeerAsync(context, pacienteId, inicio, fin, token, incluirTomas: false)).Hidratacion, token);

    public Task<ResultadoRegistroDiario<IReadOnlyList<SuplementacionDiaDto>>> ObtenerSuplementacionAsync(int pacienteId, int? nutricionistaId,
        DateOnly? fecha, DateOnly? desde, DateOnly? hasta, CancellationToken token) => LeerAsync(pacienteId, nutricionistaId, fecha, desde, hasta,
        async (inicio, fin) => (await LecturaComplementosSeguimiento.LeerAsync(context, pacienteId, inicio, fin, token, incluirAgua: false)).Suplementacion, token);

    private async Task<ResultadoRegistroDiario<T>> LeerAsync<T>(int pacienteId, int? nutricionistaId, DateOnly? fecha,
        DateOnly? desde, DateOnly? hasta, Func<DateOnly, DateOnly, Task<T>> leer, CancellationToken token)
    {
        var hoy = FechaLocal(reloj.GetUtcNow().UtcDateTime);
        var rango = desde.HasValue || hasta.HasValue;
        var inicio = rango ? desde : fecha ?? hoy;
        var fin = rango ? hasta : fecha ?? hoy;
        if (rango && fecha.HasValue || inicio is not { } primerDia || fin is not { } ultimoDia || primerDia == default
            || primerDia > ultimoDia || ultimoDia > hoy || ultimoDia.DayNumber - primerDia.DayNumber >= MaxDiasConsulta)
        {
            return Error<T>("Indicá una fecha o un rango inclusivo de hasta 31 días, sin fechas futuras.");
        }

        return await ConcurrenciaDietaPaciente.LeerInstantaneaAsync(context, async () =>
            await ExistePacienteAsync(pacienteId, nutricionistaId, token) ? Exito(await leer(primerDia, ultimoDia))
                : Error<T>("Paciente no encontrado.", TipoErrorRegistroDiario.NoEncontrado), token);
    }

    private Task<ResultadoRegistroDiario<T>> EscribirAsync<T>(int pacienteId, Func<CancellationToken, Task<ResultadoRegistroDiario<T>>> escribir,
        CancellationToken token) => context.Database.CreateExecutionStrategy().ExecuteAsync(async ct =>
    {
        context.ChangeTracker.Clear();
        if (!await ExistePacienteAsync(pacienteId, null, ct))
        {
            return Error<T>("Paciente no encontrado.", TipoErrorRegistroDiario.NoEncontrado);
        }

        await using var transaccion = await ConcurrenciaDietaPaciente.IniciarTransaccionPacienteAsync(context, pacienteId, ct);
        var resultado = await escribir(ct);
        if (resultado.Exitoso && transaccion is not null)
        {
            await transaccion.CommitAsync(ct);
        }
        return resultado;
    }, token);

    private async Task<ComplementosDiaPaciente> FijarHidratacionAsync(int pacienteId, DateOnly fecha, CancellationToken token)
    {
        var dia = await context.ComplementosDiasPacientes.FindAsync([pacienteId, fecha], token) ?? AgregarDia(pacienteId, fecha);
        if (!dia.HidratacionFijada)
        {
            var vigente = await VigenciasComplementos.LeerAlDiaAsync(context, pacienteId, fecha, token);
            if (VigenciasComplementos.Aplica(vigente, fecha))
            {
                dia.ObjetivoMililitros = vigente!.ObjetivoMililitros;
                dia.ObjetivoVasos = vigente.ObjetivoVasos;
            }
            dia.HidratacionFijada = true;
        }
        return dia;
    }

    private ComplementosDiaPaciente AgregarDia(int pacienteId, DateOnly fecha) =>
        context.ComplementosDiasPacientes.Add(new ComplementosDiaPaciente { PacienteId = pacienteId, Fecha = fecha }).Entity;

    private Task<bool> ExistePacienteAsync(int pacienteId, int? nutricionistaId, CancellationToken token) => context.Pacientes.AsNoTracking()
        .AnyAsync(p => p.Id == pacienteId && (!nutricionistaId.HasValue || p.NutricionistaId == nutricionistaId), token);

    private static bool FechaValida(DateOnly fecha, DateTime ahora) => fecha != default && fecha <= FechaLocal(ahora);
    private static bool CantidadValida(int cantidad) => cantidad is > 0 and <= MaxMililitrosPorRegistro;
    private DateTime AhoraUtc() => PrecisionPostgres(reloj.GetUtcNow().UtcDateTime);
    private static DateTime PrecisionPostgres(DateTime utc) => utc.AddTicks(-(utc.Ticks % TimeSpan.TicksPerMicrosecond));

    private static RegistroHidratacionDto MapearAgua(RegistroHidratacionPaciente r) =>
        new(r.Id, r.Fecha, r.Mililitros, r.FechaCreacionUtc, r.FechaActualizacionUtc);

    private static ResultadoRegistroDiario<T> Exito<T>(T datos) => new() { Exitoso = true, Datos = datos };
    private static ResultadoRegistroDiario<T> Error<T>(string mensaje, TipoErrorRegistroDiario tipo = TipoErrorRegistroDiario.Validacion) =>
        new() { Error = mensaje, TipoError = tipo };
}
