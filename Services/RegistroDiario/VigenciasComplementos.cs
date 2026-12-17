using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NutriApi.DTOs.RegistroDiario;
using NutriApi.Utilidades;
using NutriApp.Data;
using NutriApp.Enums;
using NutriApp.Models.Seguimiento;

namespace NutriApi.Services.RegistroDiario;

internal static class VigenciasComplementos
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    // Invocar después de guardar la dieta, antes de confirmar su transacción y bajo su bloqueo de paciente.
    internal static async Task RegistrarPlanActualAsync(NutriAppDbContext context, int pacienteId, TimeProvider reloj,
        CancellationToken token = default)
    {
        var ahora = reloj.GetUtcNow().UtcDateTime;
        var plan = await context.Dietas.AsNoTracking().Where(d => d.PacienteId == pacienteId && d.Estado == EstadoDieta.Activa)
            .OrderByDescending(d => d.Version).ThenByDescending(d => d.Id)
            .Select(d => new
            {
                d.Id, d.Version, d.FechaInicio, d.FechaFin,
                Mililitros = d.Hidratacion == null ? null : d.Hidratacion.MililitrosDiarios,
                Vasos = d.Hidratacion == null ? null : d.Hidratacion.VasosDiarios
            }).FirstOrDefaultAsync(token);
        var ultima = await context.VigenciasComplementosPacientes.AsNoTracking().Where(v => v.PacienteId == pacienteId)
            .OrderByDescending(v => v.FechaDesde).ThenByDescending(v => v.Id).FirstOrDefaultAsync(token);
        if (plan is null && ultima?.DietaId is null)
        {
            return;
        }

        var items = plan is null ? [] : await context.ItemsSuplementacion.AsNoTracking()
            .Where(i => i.SuplementacionDieta.DietaId == plan.Id)
            .OrderBy(i => i.Orden).ThenBy(i => i.Id)
            .Select(i => new IndicacionSuplementoDto(i.Id, i.Nombre, i.Cantidad, i.Unidad, i.Momento, i.Indicaciones, i.Orden))
            .ToArrayAsync(token);
        var objetivoMl = plan?.Mililitros is > 0 ? plan.Mililitros : null;
        var objetivoVasos = plan?.Vasos is > 0 ? plan.Vasos : null;
        if (ultima is not null && ultima.DietaId == plan?.Id && ultima.VersionDieta == plan?.Version
            && ultima.InicioPlan == plan?.FechaInicio && ultima.FinPlan == plan?.FechaFin
            && ultima.ObjetivoMililitros == objetivoMl && ultima.ObjetivoVasos == objetivoVasos
            && LeerIndicaciones(ultima).SequenceEqual(items))
        {
            return;
        }

        var desde = CalendarioSeguimiento.FechaLocal(ahora);
        if (ultima is not null && ultima.FechaDesde > desde)
        {
            // Un servidor atrasado no puede reescribir el pasado de una vigencia más reciente.
            desde = ultima.FechaDesde;
        }

        context.VigenciasComplementosPacientes.Add(new VigenciaComplementosPaciente
        {
            PacienteId = pacienteId, FechaDesde = desde, FechaCreacionUtc = ahora, DietaId = plan?.Id,
            VersionDieta = plan?.Version, InicioPlan = plan?.FechaInicio, FinPlan = plan?.FechaFin,
            ObjetivoMililitros = objetivoMl, ObjetivoVasos = objetivoVasos, IndicacionesJson = JsonSerializer.Serialize(items, Json)
        });
        await context.SaveChangesAsync(token);
    }

    internal static Task<VigenciaComplementosPaciente?> LeerAlDiaAsync(NutriAppDbContext context, int pacienteId,
        DateOnly fecha, CancellationToken token) => context.VigenciasComplementosPacientes.AsNoTracking()
        .Where(v => v.PacienteId == pacienteId && v.FechaDesde <= fecha)
        .OrderByDescending(v => v.FechaDesde).ThenByDescending(v => v.Id).FirstOrDefaultAsync(token);

    internal static bool Aplica(VigenciaComplementosPaciente? vigencia, DateOnly fecha) => vigencia?.DietaId is not null
        && vigencia.InicioPlan <= fecha && (vigencia.FinPlan is null || vigencia.FinPlan >= fecha);

    internal static IndicacionSuplementoDto[] LeerIndicaciones(VigenciaComplementosPaciente vigencia) =>
        JsonSerializer.Deserialize<IndicacionSuplementoDto[]>(vigencia.IndicacionesJson, Json) ?? [];
}
