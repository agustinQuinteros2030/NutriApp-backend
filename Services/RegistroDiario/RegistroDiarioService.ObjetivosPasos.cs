using Microsoft.EntityFrameworkCore;
using NutriApi.DTOs.RegistroDiario;
using NutriApp.Models.Seguimiento;
using static NutriApi.Utilidades.CalendarioSeguimiento;

namespace NutriApi.Services.RegistroDiario;

public partial class RegistroDiarioService
{
    public async Task<ResultadoRegistroDiario<IReadOnlyList<VigenciaObjetivoPasosDto>>> ObtenerObjetivosPasosAsync(
        int pacienteId, int? nutricionistaId, DateOnly? desde, DateOnly? hasta, CancellationToken token)
    {
        var hoy = HoySeguimiento();
        var fin = hasta ?? hoy;
        if (desde == DateOnly.MinValue || fin == DateOnly.MinValue || desde > fin || fin > hoy)
        {
            return Error<IReadOnlyList<VigenciaObjetivoPasosDto>>(
                "Indicá fechas válidas para el rango, sin fechas futuras.", TipoErrorRegistroDiario.Validacion);
        }

        if (!await ExistePacienteAsync(pacienteId, nutricionistaId, token))
        {
            return PacienteNoEncontrado<IReadOnlyList<VigenciaObjetivoPasosDto>>();
        }

        var filas = await VigenciasObjetivosPasos.LeerAsync(_context, pacienteId, desde, fin, incluirSiguiente: true, token);
        var vigencias = new List<VigenciaObjetivoPasosDto>();
        for (var i = 0; i < filas.Count && filas[i].FechaDesde <= fin; i++)
        {
            var fila = filas[i];
            var fechaHasta = i + 1 < filas.Count ? filas[i + 1].FechaDesde.AddDays(-1) : (DateOnly?)null;
            vigencias.Add(new VigenciaObjetivoPasosDto(fila.FechaDesde, fechaHasta, fila.ObjetivoPasos,
                fila.SeguimientoHabilitado, fila.FechaCreacionUtc));
        }

        return ExitoSeguimiento<IReadOnlyList<VigenciaObjetivoPasosDto>>(vigencias);
    }

    // Se ejecuta con el bloqueo por paciente y en la misma unidad de escritura que la configuración.
    private async Task<bool> ActualizarVigenciaPasosAsync(int pacienteId, ConfiguracionSeguimientoDiarioDto dto, CancellationToken token)
    {
        var ahoraUtc = _reloj.GetUtcNow().UtcDateTime;
        var hoy = FechaLocal(ahoraUtc);
        var ultima = await _context.HistorialObjetivosPasos.Where(h => h.PacienteId == pacienteId)
            .OrderByDescending(h => h.FechaDesde).FirstOrDefaultAsync(token);

        if (ultima?.FechaDesde > hoy)
        {
            return false;
        }

        if (ultima is not null && ultima.ObjetivoPasos == dto.ObjetivoDiarioPasos
            && ultima.SeguimientoHabilitado == dto.SeguimientoPasosHabilitado)
        {
            return true;
        }

        if (ultima?.FechaDesde != hoy)
        {
            ultima = new HistorialObjetivoPasos { PacienteId = pacienteId, FechaDesde = hoy, FechaCreacionUtc = ahoraUtc };
            _context.HistorialObjetivosPasos.Add(ultima);
        }

        ultima.ObjetivoPasos = dto.ObjetivoDiarioPasos;
        ultima.SeguimientoHabilitado = dto.SeguimientoPasosHabilitado;
        return true;
    }
}
