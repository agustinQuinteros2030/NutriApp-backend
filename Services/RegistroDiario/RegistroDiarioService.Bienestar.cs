using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using NutriApi.DTOs.RegistroDiario;
using static NutriApi.Utilidades.CalendarioSeguimiento;

namespace NutriApi.Services.RegistroDiario;

public partial class RegistroDiarioService
{
    private static readonly Expression<Func<RegistroDiarioPaciente, BienestarDiarioDto>> ProyectarBienestar = r =>
        new BienestarDiarioDto(r.Fecha, r.HorasSueno, r.CalidadSueno, r.Energia, r.Estres,
            r.RecuperacionFisica, r.RendimientoDeportivo, r.ObservacionesBienestar);

    private static readonly Func<RegistroDiarioPaciente, BienestarDiarioDto> MapearBienestar = ProyectarBienestar.Compile();

    public Task<ResultadoRegistroDiario<BienestarDiarioDto>> GuardarBienestarAsync(
        int pacienteId, GuardarBienestarDiarioDto dto, CancellationToken token
    ) => EjecutarEscrituraDiariaAsync(pacienteId, null, async ct =>
    {
        var ahora = _reloj.GetUtcNow().UtcDateTime;
        if (dto.Fecha == default || dto.Fecha > FechaLocal(ahora))
        {
            return FechaRegistroInvalida<BienestarDiarioDto>();
        }

        var bienestar = new BienestarDiarioDto(dto.Fecha, dto.HorasSueno, dto.CalidadSueno, dto.Energia,
            dto.Estres, dto.RecuperacionFisica, dto.RendimientoDeportivo, Limpiar(dto.Observaciones));
        var registro = await BuscarRegistroDiarioAsync(pacienteId, dto.Fecha, ct);
        var anterior = registro is null
            ? new BienestarDiarioDto(dto.Fecha, null, null, null, null, null, null, null)
            : MapearBienestar(registro);

        if (anterior != bienestar)
        {
            await GuardarCamposRegistroDiarioAsync(pacienteId, dto.Fecha, registro, r =>
            {
                r.HorasSueno = bienestar.HorasSueno;
                r.CalidadSueno = bienestar.CalidadSueno;
                r.Energia = bienestar.Energia;
                r.Estres = bienestar.Estres;
                r.RecuperacionFisica = bienestar.RecuperacionFisica;
                r.RendimientoDeportivo = bienestar.RendimientoDeportivo;
                r.ObservacionesBienestar = bienestar.Observaciones;
            }, ahora, ct);
        }

        return ExitoSeguimiento(bienestar);
    }, token);

    public Task<ResultadoRegistroDiario<ResumenBienestarDiarioDto>> ObtenerBienestarAsync(
        int pacienteId, int? nutricionistaId, DateOnly? desde, DateOnly? hasta, CancellationToken token
    ) => ObtenerHistorialAsync(pacienteId, nutricionistaId, desde, hasta, LeerResumenBienestarAsync, token);

    public async Task<ResultadoRegistroDiario<ResumenBienestarDiarioDto>> ObtenerResumenSemanalBienestarAsync(
        int pacienteId, int? nutricionistaId, DateOnly? fecha, CancellationToken token
    )
    {
        var hoy = HoySeguimiento();
        var referencia = fecha ?? hoy;
        if (referencia == default || referencia > hoy)
        {
            return FechaRegistroInvalida<ResumenBienestarDiarioDto>();
        }

        if (!await ExistePacienteAsync(pacienteId, nutricionistaId, token))
        {
            return PacienteNoEncontrado<ResumenBienestarDiarioDto>();
        }

        var (lunes, domingo) = LimitesSemanaSeguimiento(referencia);
        var hastaDisponible = domingo > hoy ? hoy : domingo;
        var resumen = await LeerResumenBienestarAsync(pacienteId, lunes, hastaDisponible, token);
        return ExitoSeguimiento(resumen with { Hasta = domingo });
    }

    private async Task<ResumenBienestarDiarioDto> LeerResumenBienestarAsync(
        int pacienteId, DateOnly desde, DateOnly hasta, CancellationToken token
    )
    {
        var registros = await _context.RegistrosDiariosPacientes.AsNoTracking()
            .Where(r => r.PacienteId == pacienteId && r.Fecha >= desde && r.Fecha <= hasta
                && (r.HorasSueno != null || r.CalidadSueno != null || r.Energia != null || r.Estres != null
                    || r.RecuperacionFisica != null || r.RendimientoDeportivo != null || r.ObservacionesBienestar != null))
            .OrderBy(r => r.Fecha)
            .Select(ProyectarBienestar)
            .ToListAsync(token);

        var promedios = new PromediosBienestarDiarioDto(
            RedondearPromedioBienestar(registros.Average(r => r.HorasSueno)),
            RedondearPromedioBienestar(registros.Average(r => (decimal?)r.CalidadSueno)),
            RedondearPromedioBienestar(registros.Average(r => (decimal?)r.Energia)),
            RedondearPromedioBienestar(registros.Average(r => (decimal?)r.Estres)),
            RedondearPromedioBienestar(registros.Average(r => (decimal?)r.RecuperacionFisica)),
            RedondearPromedioBienestar(registros.Average(r => (decimal?)r.RendimientoDeportivo))
        );
        return new ResumenBienestarDiarioDto(desde, hasta, registros, registros.Count, promedios);
    }

    private static decimal? RedondearPromedioBienestar(decimal? promedio) =>
        promedio.HasValue ? Math.Round(promedio.Value, 2) : null;
}
