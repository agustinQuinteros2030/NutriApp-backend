using System.Text.Json;
using NutriApi.Calculos.PlanificacionNutricional;
using NutriApi.DTOs.Dietas;
using NutriApp.Models.Dietas;
using static NutriApi.Services.Dietas.MapeadorPlanificacionNutricional;

namespace NutriApi.Services.Dietas;

internal sealed record MedicionPesoPlanificacionV1(decimal PesoKg, DateOnly? Fecha, string Origen)
{
    internal MedicionPlanificacionDto Proyectar() => new(PesoKg, Fecha, Origen);
}

internal sealed record ConfiguracionDistribucionV1(ModalidadDistribucionMacros Modalidad,
    ObjetivosDiariosDistribucionMacros? ObjetivosExplicitos, bool DeclaradaCompleta);

internal sealed record PlanificacionNutricionalV1(string Estado, EntradaEnergetica? Antropometria,
    MedicionPesoPlanificacionV1? Peso, MedicionPesoPlanificacionV1? PesoParaMacros, ComparacionEnergetica? Energia,
    decimal? GastoDiarioReferenciaExacto, EntradaObjetivoCalorico? ConfiguracionObjetivo, ResultadoObjetivoCalorico? Objetivo,
    decimal? ObjetivoCaloricoExacto, EntradaMacronutrientes? ConfiguracionMacros, decimal? ObjetivoCaloricoParaMacros,
    ResultadoMacronutrientes? Macros, ValoresMacros? GramosMacrosExactos, ConfiguracionDistribucionV1? ConfiguracionDistribucion,
    ResultadoDistribucionMacros? Distribucion, ObjetivosDiariosDistribucionMacros ObjetivosAplicados);

internal sealed record PlanificacionComidaV1(ConfiguracionDistribucionComida Configuracion, ResultadoDistribucionComida Resultado,
    ObjetivosDiariosDistribucionMacros ObjetivosAplicados);

internal static class SnapshotPlanificacionNutricional
{
    internal const int Version = 1;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { MaxDepth = 24 };

    internal static string Serializar<T>(T datos) => JsonSerializer.Serialize(datos, Json);

    internal static PlanificacionNutricionalV1? Leer(PlanificacionNutricionalDieta p) =>
        p.VersionEsquema == Version ? Leer<PlanificacionNutricionalV1>(p.ContenidoJson) : null;

    internal static PlanificacionComidaV1? Leer(PlanificacionNutricionalComida p) =>
        Leer<PlanificacionComidaV1>(p.ContenidoJson);

    private static T? Leer<T>(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<T>(json, Json);
        }
        catch (JsonException)
        {
            return default;
        }
    }

    internal static PlanificacionNutricionalGuardadaDto? Proyectar(PlanificacionNutricionalDieta? p)
    {
        if (p is null) return null;
        var snapshot = Leer(p);
        var filas = p.Comidas.Select(f => (f.ComidaId, Datos: Leer(f))).ToArray();
        if (snapshot?.ObjetivosAplicados is null || filas.Any(f => f.Datos is not
            { Resultado: not null, Configuracion: not null, ObjetivosAplicados: not null }))
        {
            return new(p.VersionEsquema, p.Revision, p.FechaCreacionUtc, p.FechaActualizacionUtc, "noDisponible",
                null, null, null, null, null, null, []);
        }

        var comidas = filas.OrderBy(f => f.Datos!.Resultado.Orden).ThenBy(f => f.ComidaId).ToArray();
        var reparto = snapshot.Distribucion is null ? null : snapshot.Distribucion with
        {
            Comidas = comidas.Select(f => f.Datos!.Resultado with { Clave = Clave(f.ComidaId) }).ToArray()
        };
        var antropometria = snapshot.Antropometria is { } a ? new AntropometriaPlanificacionDto(a.PesoKg, a.AlturaCm, a.EdadAnios,
            a.Sexo is { } sexo ? Nombre(sexo) : null, a.PorcentajeGrasa, a.FactorActividad, a.KcalPorKgPeso, a.KcalPorKgMasaLibreGrasa) : null;
        var objetivo = snapshot.ConfiguracionObjetivo is { } o ? new ObjetivoCaloricoPlanificacionDto(Nombre(o.Modalidad),
            o.MetodoEnergeticoId, o.GastoDiarioKcal, o.AjusteKcal, o.AjustePorcentual, o.ObjetivoManualKcal) : null;
        var macros = snapshot.ConfiguracionMacros is { } m ? new EntradaMacrosPlanificacionDto(MapearIndicacion(m.Proteinas),
            MapearIndicacion(m.Carbohidratos), MapearIndicacion(m.Grasas), m.PesoKg, m.ObjetivoCaloricoKcal) : null;
        var distribucion = snapshot.ConfiguracionDistribucion is { } d ? new EntradaDistribucionPlanificacionDto(Nombre(d.Modalidad),
            comidas.Select(f => MapearComida(f.ComidaId, f.Datos!.Configuracion)).ToArray(),
            d.ObjetivosExplicitos is { } objetivos ? MapearObjetivos(objetivos) : null, d.DeclaradaCompleta) : null;
        return new(p.VersionEsquema, p.Revision, p.FechaCreacionUtc, p.FechaActualizacionUtc, snapshot.Estado,
            new(antropometria, objetivo, macros, distribucion),
            new(antropometria, snapshot.Energia is { } e ? Mapear(e) : null, snapshot.Objetivo is { } meta ? Mapear(meta) : null,
                snapshot.Macros is { } mr ? Mapear(mr, snapshot.PesoParaMacros?.PesoKg) : null, reparto is null ? null : Mapear(reparto)),
            snapshot.Peso?.Proyectar(), snapshot.PesoParaMacros?.Proyectar(),
            new(snapshot.GastoDiarioReferenciaExacto, snapshot.ObjetivoCaloricoExacto, snapshot.ObjetivoCaloricoParaMacros,
                MapearMacros(snapshot.GramosMacrosExactos)), MapearObjetivos(snapshot.ObjetivosAplicados),
            comidas.Select(f => new ObjetivoComidaGuardadoPlanificacionDto(f.ComidaId, Clave(f.ComidaId), MapearObjetivos(f.Datos!.ObjetivosAplicados))).ToArray());
    }

    private static string Clave(int id) => CalculadoraComparacionMenus.ClavePersistidaComida(id)!;
    private static IndicacionMacroPlanificacionDto? MapearIndicacion(IndicacionMacronutriente? i) =>
        i is null ? null : new(Nombre(i.Modalidad), i.Valor);
    private static MacrosPlanificacionDto? MapearMacros(ValoresMacros? v) =>
        v is null ? null : new(v.Proteinas, v.Carbohidratos, v.Grasas);
    private static ComidaDistribucionPlanificacionDto MapearComida(int id, ConfiguracionDistribucionComida c) =>
        new(Clave(id), c.PorcentajeGeneral, MapearMacros(c.Porcentajes), MapearMacros(c.Gramos), c.EsRestante);
    private static ObjetivosPlanificacionDto MapearObjetivos(ObjetivosDiariosDistribucionMacros o) =>
        new(o.CaloriasKcal, o.ProteinasG, o.CarbohidratosG, o.GrasasG);
}
