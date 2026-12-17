using Microsoft.EntityFrameworkCore;
using NutriApi.DTOs.RegistroDiario;
using NutriApp.Data;
using NutriApp.Models.Seguimiento;

namespace NutriApi.Services.RegistroDiario;

internal sealed record ComplementosPeriodo(
    IReadOnlyList<HidratacionDiaDto> Hidratacion, IReadOnlyList<SuplementacionDiaDto> Suplementacion);

internal static class LecturaComplementosSeguimiento
{
    internal static async Task<ComplementosPeriodo> LeerAsync(NutriAppDbContext context, int pacienteId, DateOnly desde,
        DateOnly hasta, CancellationToken token, bool incluirAgua = true, bool incluirTomas = true)
    {
        var diasGuardados = await context.ComplementosDiasPacientes.AsNoTracking()
            .Where(d => d.PacienteId == pacienteId && d.Fecha >= desde && d.Fecha <= hasta)
            .ToDictionaryAsync(d => d.Fecha, token);
        var fijas = incluirTomas ? diasGuardados.Values.Where(d => d.VigenciaSuplementacionId.HasValue)
            .Select(d => d.VigenciaSuplementacionId!.Value).Distinct().ToArray() : [];
        var historial = context.VigenciasComplementosPacientes.AsNoTracking().Where(v => v.PacienteId == pacienteId);
        var anterior = historial.Where(v => v.FechaDesde < desde).OrderByDescending(v => v.FechaDesde).ThenByDescending(v => v.Id).Take(1);
        var vigencias = await historial.Where(v => v.FechaDesde >= desde && v.FechaDesde <= hasta || fijas.Contains(v.Id))
            .Concat(anterior).OrderBy(v => v.FechaDesde).ThenBy(v => v.Id).ToListAsync(token);
        var porId = vigencias.DistinctBy(v => v.Id).ToDictionary(v => v.Id);
        var agua = incluirAgua ? await context.RegistrosHidratacionPacientes.AsNoTracking()
            .Where(r => r.PacienteId == pacienteId && r.Fecha >= desde && r.Fecha <= hasta && r.FechaEliminacionUtc == null)
            .OrderBy(r => r.FechaCreacionUtc).ThenBy(r => r.Id)
            .Select(r => new RegistroHidratacionDto(r.Id, r.Fecha, r.Mililitros, r.FechaCreacionUtc, r.FechaActualizacionUtc))
            .ToListAsync(token) : [];
        var tomas = incluirTomas ? await context.RegistrosTomasSuplementosPacientes.AsNoTracking()
            .Where(r => r.PacienteId == pacienteId && r.Fecha >= desde && r.Fecha <= hasta)
            .ToListAsync(token) : [];
        var aguaPorDia = agua.ToLookup(r => r.Fecha);
        var tomasPorDia = tomas.ToLookup(r => r.Fecha);

        var hidratacion = new List<HidratacionDiaDto>();
        var suplementacion = new List<SuplementacionDiaDto>();
        var indicacionesPorVigencia = new Dictionary<long, IndicacionSuplementoDto[]>();
        var indice = 0;
        VigenciaComplementosPaciente? vigente = null;
        for (var dia = desde.DayNumber; dia <= hasta.DayNumber; dia++)
        {
            var fecha = DateOnly.FromDayNumber(dia);
            while (indice < vigencias.Count && vigencias[indice].FechaDesde <= fecha)
            {
                vigente = vigencias[indice++];
            }

            diasGuardados.TryGetValue(fecha, out var fijado);
            if (incluirAgua)
            {
                hidratacion.Add(MapearHidratacion(fecha, vigente, fijado, aguaPorDia[fecha].ToArray()));
            }

            if (incluirTomas)
            {
                var paraTomas = fijado?.VigenciaSuplementacionId is long id ? porId[id] : vigente;
                var aplica = VigenciasComplementos.Aplica(paraTomas, fecha);
                IndicacionSuplementoDto[] indicaciones = [];
                if (aplica && !indicacionesPorVigencia.TryGetValue(paraTomas!.Id, out indicaciones!))
                {
                    indicaciones = VigenciasComplementos.LeerIndicaciones(paraTomas);
                    indicacionesPorVigencia.Add(paraTomas.Id, indicaciones);
                }

                var registros = tomasPorDia[fecha].ToDictionary(t => t.ItemSuplementacionId);
                suplementacion.Add(new SuplementacionDiaDto(fecha, paraTomas is not null, aplica ? paraTomas!.DietaId : null,
                    aplica ? paraTomas!.VersionDieta : null,
                    indicaciones.Select(i => MapearToma(i, registros.GetValueOrDefault(i.ItemSuplementacionId))).ToArray()));
            }
        }

        return new ComplementosPeriodo(hidratacion, suplementacion);
    }

    internal static HidratacionDiaDto MapearHidratacion(DateOnly fecha, VigenciaComplementosPaciente? vigente,
        ComplementosDiaPaciente? fijado, IReadOnlyList<RegistroHidratacionDto> registros)
    {
        var aplica = VigenciasComplementos.Aplica(vigente, fecha);
        var objetivo = fijado?.HidratacionFijada == true ? fijado.ObjetivoMililitros : aplica ? vigente!.ObjetivoMililitros : null;
        var vasos = fijado?.HidratacionFijada == true ? fijado.ObjetivoVasos : aplica ? vigente!.ObjetivoVasos : null;
        var cero = fijado?.ConsumoCeroDeclarado == true;
        long? total = registros.Count > 0 ? registros.Sum(r => (long)r.Mililitros) : cero ? 0L : null;
        var evaluable = objetivo is > 0 && total.HasValue;
        return new HidratacionDiaDto(fecha, total, objetivo, vasos,
            evaluable ? Math.Round(100m * total!.Value / objetivo!.Value, 2) : null,
            evaluable ? Math.Max(0L, objetivo!.Value - total!.Value) : null,
            evaluable ? total >= objetivo : null, registros.Count, cero, registros);
    }

    internal static TomaSuplementoDto MapearToma(IndicacionSuplementoDto indicacion, RegistroTomaSuplementoPaciente? registro) =>
        new(indicacion, registro is not null, (registro?.Estado ?? EstadoTomaSuplemento.SinInformar).ToString(),
            registro?.Estado == EstadoTomaSuplemento.Realizada ? registro.Fecha : null, registro?.FechaEjecucionUtc);

    internal static HidratacionEfectivaDto ResumirHidratacion(IEnumerable<HidratacionDiaDto> dias)
    {
        var registrados = dias.Where(d => d.TotalMililitros.HasValue).ToArray();
        var evaluables = registrados.Count(d => d.ObjetivoAlcanzado.HasValue);
        var alcanzados = registrados.Count(d => d.ObjetivoAlcanzado == true);
        var total = registrados.Sum(d => d.TotalMililitros!.Value);
        return new(registrados.Length == 0 ? null : total, registrados.Length == 0 ? null : Math.Round((decimal)total / registrados.Length, 2),
            registrados.Length, evaluables, alcanzados, Porcentaje(alcanzados, evaluables));
    }

    internal static SuplementacionEfectivaDto ResumirSuplementacion(IEnumerable<SuplementacionDiaDto> dias)
    {
        var previstas = dias.SelectMany(d => d.Tomas).Where(t => t.Prevista).ToArray();
        var realizadas = previstas.Count(t => t.Estado == nameof(EstadoTomaSuplemento.Realizada));
        var omitidas = previstas.Count(t => t.Estado == nameof(EstadoTomaSuplemento.Omitida));
        var evaluables = realizadas + omitidas;
        return new(previstas.Length, realizadas, omitidas, previstas.Length - evaluables, evaluables,
            Porcentaje(realizadas, evaluables), Porcentaje(evaluables, previstas.Length));
    }

    private static decimal? Porcentaje(int numerador, int denominador) =>
        denominador == 0 ? null : Math.Round(100m * numerador / denominador, 2);
}
