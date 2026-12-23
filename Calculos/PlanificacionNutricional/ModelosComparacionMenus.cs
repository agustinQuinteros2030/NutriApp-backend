using NutriApp.Models.Dietas;

namespace NutriApi.Calculos.PlanificacionNutricional;

internal enum NutrienteMenu { Calorias, Proteinas, Carbohidratos, Grasas }
internal enum EstadoDatosMenu { Completo, Parcial, Incompleto }
internal enum ContextoMenu { ComidaCompleta, OtrasSeccionesPredeterminadas, SoloSeccion }
internal enum FuenteCaloriasObjetivoMenu { Asignadas, DerivadasDeMacros, Guardadas }

internal enum CodigoDiagnosticoMenu
{
    SinComidas, ClaveComidaAusente, ClaveComidaDuplicada, ClaveMenuAusente, ClaveMenuDuplicada,
    ClavePlanificacionDuplicada, ReferenciaPlanificacionObsoleta, PlanificacionInvalida, SinObjetivoVinculado,
    ComidaSinSecciones, SeccionSinMenus, ContextoSinPredeterminadasUnicas, MenuSinAlimentos,
    AlimentoSinCalculo, ReemplazoSinVerificar, ReemplazoNoAplicable, DesbordamientoDecimal
}

internal sealed record DiagnosticoMenu(CodigoDiagnosticoMenu Codigo, string? Clave = null);

// Las claves de borrador pertenecen al llamador y deben sobrevivir a reordenamientos.
internal sealed record ComidaParaCompararMenus(Comida Comida, string? Clave = null,
    IReadOnlyDictionary<OpcionSeccionComida, string>? ClavesMenus = null);

internal sealed record EntradaComparacionMenus(IReadOnlyList<ComidaParaCompararMenus> Comidas,
    ResultadoDistribucionMacros? Planificacion = null,
    IReadOnlySet<(int GrupoEquivalenciaId, int AlimentoId)>? MembresiasEquivalenciasActivas = null,
    ObjetivosDiariosDistribucionMacros? ObjetivosGuardados = null)
{
    internal static EntradaComparacionMenus DesdeDieta(Dieta dieta, ResultadoDistribucionMacros? planificacion = null,
        IReadOnlySet<(int GrupoEquivalenciaId, int AlimentoId)>? membresias = null) =>
        new(dieta.Comidas.Select(c => new ComidaParaCompararMenus(c)).ToArray(), planificacion, membresias,
            new(dieta.ObjetivoCalorias, dieta.ObjetivoProteinas, dieta.ObjetivoCarbohidratos, dieta.ObjetivoGrasas));
}

internal sealed record IndicadoresMenu<T>(T Calorias, T Proteinas, T Carbohidratos, T Grasas)
{
    internal static IndicadoresMenu<T> Crear(Func<NutrienteMenu, T> crear) =>
        new(crear(NutrienteMenu.Calorias), crear(NutrienteMenu.Proteinas), crear(NutrienteMenu.Carbohidratos), crear(NutrienteMenu.Grasas));

    internal T this[NutrienteMenu nutriente] => nutriente switch
    {
        NutrienteMenu.Calorias => Calorias,
        NutrienteMenu.Proteinas => Proteinas,
        NutrienteMenu.Carbohidratos => Carbohidratos,
        NutrienteMenu.Grasas => Grasas,
        _ => throw new ArgumentOutOfRangeException(nameof(nutriente))
    };
}

internal sealed record ComparacionNutrienteMenu(decimal? Valor, decimal? Objetivo, decimal? Diferencia,
    decimal? DiferenciaPorcentual, decimal? CoberturaPorcentual, bool DiferenciaReal, bool PorcentajeNoRepresentable);

internal sealed record EvaluacionNutricionalMenu(IndicadoresMenu<ComparacionNutrienteMenu> Nutrientes,
    EstadoDatosMenu Estado, IReadOnlyList<NutrienteMenu> DatosFaltantes,
    IReadOnlyList<NutrienteMenu> ObjetivosFaltantes);

internal sealed record ComparacionReemplazoMenu(int? AlternativaId, int? ItemId, int AlimentoId, decimal? Cantidad,
    string? UnidadMedida, EvaluacionNutricionalMenu Evaluacion, IReadOnlyList<DiagnosticoMenu> Diagnosticos);

internal sealed record ComparacionOpcionMenu(string? Clave, string? ClaveComida, int? MenuId, int? SeccionId, string? Nombre,
    bool EsPredeterminada, ContextoMenu Contexto, IndicadoresMenu<decimal?> AporteSeccion,
    EvaluacionNutricionalMenu Evaluacion, IReadOnlyList<ComparacionReemplazoMenu> Reemplazos,
    IReadOnlyList<DiagnosticoMenu> Diagnosticos);

internal sealed record RangoNutrienteMenu(ComparacionNutrienteMenu Minimo, ComparacionNutrienteMenu Maximo,
    decimal? PromedioMenusBase, int CantidadConDatos, int CantidadEvaluada);

internal sealed record ComparacionComidaMenus(string? Clave, int? ComidaId, string Nombre, int Orden,
    IndicadoresMenu<decimal?> Objetivos, FuenteCaloriasObjetivoMenu? FuenteCalorias,
    IReadOnlyList<ComparacionOpcionMenu> Menus, int CantidadAlternativas, int CantidadCompletas, int CantidadIncompletas,
    long? CantidadCombinacionesDeOpciones, IndicadoresMenu<RangoNutrienteMenu> Rango, IReadOnlyList<DiagnosticoMenu> Diagnosticos);

internal sealed record ResultadoComparacionMenus(IReadOnlyList<ComparacionComidaMenus> Comidas,
    IndicadoresMenu<RangoNutrienteMenu> RangoDiario, IReadOnlyList<DiagnosticoMenu> Diagnosticos);
