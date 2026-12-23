namespace NutriApi.DTOs.Dietas;

public sealed record NutrientesPlanificacionDto<T>(T Calorias, T Proteinas, T Carbohidratos, T Grasas);
public sealed record MacrosPlanificacionDto(decimal? Proteinas = null, decimal? Carbohidratos = null, decimal? Grasas = null);
public sealed record ObjetivosPlanificacionDto(decimal? Calorias = null, decimal? Proteinas = null,
    decimal? Carbohidratos = null, decimal? Grasas = null);
public sealed record DiagnosticoPlanificacionDto(string Codigo, string Campo, string Gravedad, string Mensaje,
    string Disponibilidad, string? ClaveComida = null, string? ClaveMenu = null);

public sealed record MedicionPlanificacionDto(decimal Valor, DateOnly? Fecha, string Origen);
public sealed record MetodoEnergeticoPlanificacionDto(string Id, string Version, string Nombre, string Tipo,
    IReadOnlyList<string> DatosRequeridos, IReadOnlyList<string> DatosAdicionalesParaGastoDiario);
public sealed record ModalidadesPlanificacionDto(IReadOnlyList<string> ObjetivoCalorico,
    IReadOnlyList<string> Macronutrientes, IReadOnlyList<string> Distribucion, IReadOnlyList<string> SexoEcuacion);
public sealed record LimitesPlanificacionDto(int Comidas, int MenusPorComida, int AlimentosPorMenu,
    int AlimentosPorDieta, int LongitudClave);
public sealed record ContextoPlanificacionNutricionalDto(DateOnly FechaLocal, MedicionPlanificacionDto? PesoActual,
    MedicionPlanificacionDto? PesoInicial, decimal? AlturaCm, int? EdadAnios, string? Sexo,
    MedicionPlanificacionDto? GrasaCorporal, decimal? PesoObjetivoKg, decimal? FactorActividad,
    ObjetivosPlanificacionDto? ObjetivosVigentes, IReadOnlyList<MetodoEnergeticoPlanificacionDto> MetodosEnergeticos,
    ModalidadesPlanificacionDto Modalidades, LimitesPlanificacionDto Limites);

public sealed record AntropometriaPlanificacionDto(decimal? PesoKg = null, decimal? AlturaCm = null,
    int? EdadAnios = null, string? Sexo = null, decimal? PorcentajeGrasa = null, decimal? FactorActividad = null,
    decimal? KcalPorKgPeso = null, decimal? KcalPorKgMasaLibreGrasa = null);
public sealed record ObjetivoCaloricoPlanificacionDto(string? Modalidad, string? MetodoEnergeticoId = null,
    decimal? GastoDiarioKcal = null, decimal? AjusteKcal = null, decimal? AjustePorcentual = null, decimal? ObjetivoManualKcal = null);
public sealed record IndicacionMacroPlanificacionDto(string? Modalidad, decimal? Valor = null);
public sealed record EntradaMacrosPlanificacionDto(IndicacionMacroPlanificacionDto? Proteinas = null,
    IndicacionMacroPlanificacionDto? Carbohidratos = null, IndicacionMacroPlanificacionDto? Grasas = null,
    decimal? PesoKg = null, decimal? ObjetivoCaloricoKcal = null);
public sealed record ComidaDistribucionPlanificacionDto(string? Clave, decimal? PorcentajeGeneral = null,
    MacrosPlanificacionDto? Porcentajes = null, MacrosPlanificacionDto? Gramos = null, bool EsRestante = false);
public sealed record EntradaDistribucionPlanificacionDto(string? Modalidad, IReadOnlyList<ComidaDistribucionPlanificacionDto?>? Comidas,
    ObjetivosPlanificacionDto? Objetivos = null, bool DeclaradaCompleta = false);
public sealed record SolicitudPlanificacionNutricionalDto(AntropometriaPlanificacionDto? Antropometria = null,
    ObjetivoCaloricoPlanificacionDto? ObjetivoCalorico = null, EntradaMacrosPlanificacionDto? Macronutrientes = null,
    EntradaDistribucionPlanificacionDto? Distribucion = null);

public sealed record EstimacionEnergeticaPlanificacionDto(string Id, string Version, string Nombre, string Tipo,
    string Estado, decimal? GastoBaseKcalPorDia, decimal? EstimacionDiariaKcal, decimal? FactorActividadAplicado,
    decimal? CoeficienteKcalPorKgAplicado, IReadOnlyList<DiagnosticoPlanificacionDto> Diagnosticos);
public sealed record ResultadoEnergeticoPlanificacionDto(decimal? MasaLibreGrasaKg,
    IReadOnlyList<EstimacionEnergeticaPlanificacionDto> Metodos, IReadOnlyList<DiagnosticoPlanificacionDto> Diagnosticos);
public sealed record ResultadoObjetivoCaloricoPlanificacionDto(string Modalidad, string Estado, string? MetodoEnergeticoId,
    string? VersionMetodoEnergetico, decimal? GastoDiarioReferenciaKcal, decimal? AjusteAbsolutoEfectivoKcal,
    decimal? AjustePorcentualEfectivo, decimal? ObjetivoKcal, IReadOnlyList<DiagnosticoPlanificacionDto> Diagnosticos);
public sealed record ResultadoMacroPlanificacionDto(string? Modalidad, decimal? ValorOriginal, decimal? GramosDiarios,
    decimal? GramosPorKg, decimal? EnergiaKcal, decimal? PorcentajeSobreEnergiaMacros,
    decimal? PorcentajeSobreObjetivoCalorico, bool EsCalculoAutomatico);
public sealed record ResultadoMacrosPlanificacionDto(ResultadoMacroPlanificacionDto Proteinas,
    ResultadoMacroPlanificacionDto Carbohidratos, ResultadoMacroPlanificacionDto Grasas, string Estado,
    decimal? PesoReferenciaKg, decimal? ObjetivoCaloricoKcal, decimal? TotalEnergeticoKcal, decimal? SubtotalEnergeticoKcal,
    decimal? DiferenciaKcal, decimal? DiferenciaPorcentual, decimal? EnergiaPendienteKcal, decimal? EnergiaExcedenteKcal,
    IReadOnlyList<DiagnosticoPlanificacionDto> Diagnosticos);
public sealed record BalanceNutrientePlanificacionDto(decimal? Objetivo, decimal? TotalDistribuido, decimal? SubtotalParcial,
    decimal? Diferencia, decimal? Pendiente, decimal? Excedente, decimal? PorcentajeDistribuido, decimal? DiferenciaPorcentual,
    decimal? DiferenciaDePresentacion, bool TieneDiferenciaReal);
public sealed record AvancePorcentualPlanificacionDto(decimal? PorcentajeInformado, decimal? PorcentajePendiente, decimal? PorcentajeExcedido);
public sealed record ComidaCalculadaPlanificacionDto(string? Clave, int Orden, string Modalidad, string Estado, decimal? PorcentajeGeneral,
    MacrosPlanificacionDto Porcentajes, decimal? ObjetivoCaloricoKcal, decimal? CaloriasDerivadasKcal, decimal? SubtotalCaloriasDerivadasKcal,
    MacrosPlanificacionDto Gramos, decimal? DiferenciaCaloricaKcal, bool EsCalculoAutomatico,
    IReadOnlyList<DiagnosticoPlanificacionDto> Diagnosticos);
public sealed record ResultadoDistribucionPlanificacionDto(string Estado, ObjetivosPlanificacionDto ObjetivosDiariosOriginales,
    decimal? EnergiaDiariaDeMacrosKcal, decimal? DiferenciaEnergiaDiariaKcal, BalanceNutrientePlanificacionDto CaloriasDerivadas,
    NutrientesPlanificacionDto<BalanceNutrientePlanificacionDto> Balance,
    AvancePorcentualPlanificacionDto? PorcentajeGeneral, MacrosAvancePlanificacionDto AvanceMacros,
    IReadOnlyList<ComidaCalculadaPlanificacionDto> Comidas, IReadOnlyList<DiagnosticoPlanificacionDto> Diagnosticos);
public sealed record MacrosAvancePlanificacionDto(AvancePorcentualPlanificacionDto? Proteinas,
    AvancePorcentualPlanificacionDto? Carbohidratos, AvancePorcentualPlanificacionDto? Grasas);

public sealed record ComparacionNutrientePlanificacionDto(decimal? Valor, decimal? Objetivo, decimal? Diferencia,
    decimal? DiferenciaPorcentual, decimal? CoberturaPorcentual, bool DiferenciaReal, bool PorcentajeNoRepresentable);
public sealed record RangoNutrientePlanificacionDto(ComparacionNutrientePlanificacionDto Minimo,
    ComparacionNutrientePlanificacionDto Maximo, decimal? PromedioMenusBase, int CantidadConDatos, int CantidadEvaluada);
public sealed record EvaluacionMenuPlanificacionDto(string Estado, NutrientesPlanificacionDto<ComparacionNutrientePlanificacionDto> Nutrientes,
    IReadOnlyList<string> DatosFaltantes, IReadOnlyList<string> ObjetivosFaltantes);
public sealed record ComparacionReemplazoPlanificacionDto(int? AlternativaId, int? ItemId, int AlimentoId, decimal? Cantidad,
    string? UnidadMedida, EvaluacionMenuPlanificacionDto Evaluacion, IReadOnlyList<DiagnosticoPlanificacionDto> Diagnosticos);
public sealed record ComparacionMenuPlanificacionDto(string? ClaveMenu, int? MenuId, int? SeccionId, string? Nombre,
    bool EsPredeterminada, string Contexto, ObjetivosPlanificacionDto AporteSeccion, EvaluacionMenuPlanificacionDto Evaluacion,
    IReadOnlyList<ComparacionReemplazoPlanificacionDto> Reemplazos, IReadOnlyList<DiagnosticoPlanificacionDto> Diagnosticos);
public sealed record ComparacionComidaPlanificacionDto(string? ClaveComida, int? ComidaId, string Nombre, int Orden,
    ObjetivosPlanificacionDto Objetivos, string? FuenteCalorias, int CantidadAlternativas, int CantidadCompletas,
    int CantidadIncompletas, long? CantidadCombinacionesDeOpciones, NutrientesPlanificacionDto<RangoNutrientePlanificacionDto> Rango,
    IReadOnlyList<ComparacionMenuPlanificacionDto> Menus, IReadOnlyList<DiagnosticoPlanificacionDto> Diagnosticos);
public sealed record ComparacionMenusPlanificacionDto(IReadOnlyList<ComparacionComidaPlanificacionDto> Comidas,
    NutrientesPlanificacionDto<RangoNutrientePlanificacionDto> RangoDiario, IReadOnlyList<DiagnosticoPlanificacionDto> Diagnosticos);
public sealed record ResultadoPlanificacionNutricionalDto(
    AntropometriaPlanificacionDto? Antropometria, ResultadoEnergeticoPlanificacionDto? Energia,
    ResultadoObjetivoCaloricoPlanificacionDto? ObjetivoCalorico, ResultadoMacrosPlanificacionDto? Macronutrientes,
    ResultadoDistribucionPlanificacionDto? Distribucion, ComparacionMenusPlanificacionDto? ComparacionMenus = null);

public sealed record ErrorPlanificacionNutricionalDto(IReadOnlyList<DiagnosticoPlanificacionDto> Errores);

public sealed record ReferenciaPesoPlanificacionDto(DateOnly Fecha, string? Origen, decimal PesoKg);
public sealed record ObjetivoComidaGuardadoPlanificacionDto(int ComidaId, string Clave, ObjetivosPlanificacionDto ObjetivosAplicados);
public sealed record ParametrosEfectivosPlanificacionDto(decimal? GastoDiarioReferenciaKcal, decimal? ObjetivoCaloricoKcal,
    decimal? ObjetivoCaloricoParaMacrosKcal, MacrosPlanificacionDto? GramosDiarios);
public sealed record PlanificacionNutricionalGuardadaDto(int VersionEsquema, Guid Revision, DateTime FechaCreacionUtc,
    DateTime FechaActualizacionUtc, string Estado, SolicitudPlanificacionNutricionalDto? Configuracion,
    ResultadoPlanificacionNutricionalDto? Resultados, MedicionPlanificacionDto? PesoUtilizado,
    MedicionPlanificacionDto? PesoUtilizadoParaMacros, ParametrosEfectivosPlanificacionDto? ParametrosEfectivos,
    ObjetivosPlanificacionDto? ObjetivosAplicados,
    IReadOnlyList<ObjetivoComidaGuardadoPlanificacionDto> Comidas);
