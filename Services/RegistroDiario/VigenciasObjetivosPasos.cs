using Microsoft.EntityFrameworkCore;
using NutriApi.DTOs.RegistroDiario;
using NutriApp.Data;
using NutriApp.Models.Seguimiento;

namespace NutriApi.Services.RegistroDiario;

internal static class VigenciasObjetivosPasos
{
    internal static Task<List<HistorialObjetivoPasos>> LeerAsync(NutriAppDbContext context, int pacienteId,
        DateOnly? desde, DateOnly hasta, bool incluirSiguiente, CancellationToken token)
    {
        var historial = context.HistorialObjetivosPasos.AsNoTracking().Where(h => h.PacienteId == pacienteId);
        var vigencias = historial.Where(h => h.FechaDesde <= hasta);
        if (desde is { } inicio)
        {
            var vigenteAlInicio = historial.Where(h => h.FechaDesde <= inicio).OrderByDescending(h => h.FechaDesde).Take(1);
            vigencias = vigencias.Where(h => h.FechaDesde > inicio).Concat(vigenteAlInicio);
        }
        if (incluirSiguiente)
        {
            vigencias = vigencias.Concat(historial.Where(h => h.FechaDesde > hasta).OrderBy(h => h.FechaDesde).Take(1));
        }

        return vigencias.OrderBy(h => h.FechaDesde).ToListAsync(token);
    }

    internal static (long? Total, decimal? Promedio, CumplimientoPasosDto Cumplimiento) Resumir(
        DateOnly desde, DateOnly hasta, IReadOnlyDictionary<DateOnly, int> pasos, IReadOnlyList<HistorialObjetivoPasos> vigencias)
    {
        var dias = new List<CumplimientoDiarioPasosDto>();
        var indice = 0;
        HistorialObjetivoPasos? vigente = null;
        for (var numeroDia = desde.DayNumber; numeroDia <= hasta.DayNumber; numeroDia++)
        {
            var fecha = DateOnly.FromDayNumber(numeroDia);
            while (indice < vigencias.Count && vigencias[indice].FechaDesde <= fecha)
            {
                vigente = vigencias[indice++];
            }

            int? registrados = pasos.TryGetValue(fecha, out var cantidad) ? cantidad : null;
            var objetivo = vigente?.ObjetivoPasos;
            var habilitado = vigente?.SeguimientoHabilitado;
            bool? cumplio = habilitado == true && objetivo.HasValue && registrados.HasValue ? registrados >= objetivo : null;
            dias.Add(new CumplimientoDiarioPasosDto(fecha, registrados, objetivo, habilitado, cumplio));
        }

        var diasRegistrados = dias.Count(d => d.PasosRegistrados.HasValue);
        var evaluables = dias.Count(d => d.CumplioObjetivo.HasValue);
        var cumplidos = dias.Count(d => d.CumplioObjetivo == true);
        var cumplimiento = new CumplimientoPasosDto(dias, diasRegistrados,
            dias.Count(d => d.SeguimientoHabilitado == true && d.ObjetivoPasos.HasValue), evaluables, cumplidos,
            evaluables == 0 ? null : Math.Round(100m * cumplidos / evaluables, 2), dias.Count - diasRegistrados,
            dias.Count(d => d.ObjetivoPasos is null), dias.Count(d => d.SeguimientoHabilitado is null));

        var total = dias.Sum(d => (long)d.PasosRegistrados.GetValueOrDefault());
        return diasRegistrados == 0 ? (null, null, cumplimiento) : (total, (decimal)total / diasRegistrados, cumplimiento);
    }
}
