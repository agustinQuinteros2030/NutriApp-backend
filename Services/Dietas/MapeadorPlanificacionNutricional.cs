using System.Text.Json;
using NutriApi.Calculos.PlanificacionNutricional;
using NutriApi.DTOs.Dietas;

namespace NutriApi.Services.Dietas;

internal static class MapeadorPlanificacionNutricional
{
    internal static string Nombre<T>(T valor) where T : struct, Enum => JsonNamingPolicy.CamelCase.ConvertName(valor.ToString());

    internal static ErrorDietaEditorDto MapearErrorEditor(DiagnosticoPlanificacionDto d) => new(d.Codigo, d.Campo, d.Mensaje)
    {
        Gravedad = d.Gravedad, Disponibilidad = d.Disponibilidad, ClaveComida = d.ClaveComida, ClaveMenu = d.ClaveMenu
    };

    internal static ResultadoEnergeticoPlanificacionDto Mapear(ComparacionEnergetica resultado)
    {
        var masa = resultado.MasaLibreGrasa;
        return new(masa.MasaLibreGrasaKg, resultado.Metodos.Select(m =>
        {
            var campo = $"energia.metodos.{m.Id}";
            return new EstimacionEnergeticaPlanificacionDto(m.Id, m.VersionEcuacion, m.Nombre, Nombre(m.Tipo),
                m.EstimacionDiariaKcal.HasValue ? "completo" : m.Disponible ? "parcial" : "noDisponible",
                m.GastoBaseKcalPorDia, m.EstimacionDiariaKcal, m.FactorActividadAplicado, m.CoeficienteKcalPorKgAplicado,
                DiagnosticosEnergia(campo, m.DatosFaltantes, m.DatosInvalidos, m.MotivoSinEstimacionDiaria, m.Advertencias));
        }).ToArray(), DiagnosticosEnergia("energia.masaLibreGrasaKg", masa.DatosFaltantes, masa.DatosInvalidos,
            masa.MotivoIndisponibilidad, []));
    }

    private static DiagnosticoPlanificacionDto[] DiagnosticosEnergia(string campo, IEnumerable<DatoEnergetico> faltantes,
        IEnumerable<DatoEnergetico> invalidos, MotivoIndisponibilidadEnergetica? motivo,
        IEnumerable<AdvertenciaEnergetica> advertencias)
    {
        IEnumerable<DiagnosticoPlanificacionDto> motivoInformativo = motivo is MotivoIndisponibilidadEnergetica razon
            && razon is not (MotivoIndisponibilidadEnergetica.DatosFaltantes or MotivoIndisponibilidadEnergetica.DatosInvalidos)
                ? [Diagnostico(razon.ToString(), razon == MotivoIndisponibilidadEnergetica.FactorActividadNoInformado
                    ? "antropometria.factorActividad" : campo, razon == MotivoIndisponibilidadEnergetica.FactorActividadNoInformado ? "info" : "error")]
                : [];
        return faltantes.Select(f => Faltante($"antropometria.{Nombre(f)}"))
            .Concat(invalidos.Select(f => Diagnostico("DatoInvalido", $"antropometria.{Nombre(f)}", "error")))
            .Concat(motivoInformativo).Concat(advertencias.Select(a => Advertencia(a.ToString(), campo))).ToArray();
    }

    internal static ResultadoObjetivoCaloricoPlanificacionDto Mapear(ResultadoObjetivoCalorico objetivo) =>
        new(Nombre(objetivo.Modalidad), objetivo.Disponible ? "completo" : "noDisponible", objetivo.MetodoEnergeticoId,
            objetivo.VersionMetodoEnergetico, objetivo.GastoDiarioReferenciaKcal, objetivo.AjusteAbsolutoEfectivoKcal,
            objetivo.AjustePorcentualEfectivo, objetivo.ObjetivoCaloricoKcal,
            MapearDiagnosticos("objetivoCalorico", objetivo.DatosFaltantes, objetivo.Errores, objetivo.Advertencias));

    internal static ResultadoMacrosPlanificacionDto Mapear(ResultadoMacronutrientes macros, decimal? peso) =>
        new(Mapear(macros.Proteinas), Mapear(macros.Carbohidratos), Mapear(macros.Grasas), Nombre(macros.Estado),
            peso, macros.ObjetivoCaloricoKcal, macros.TotalEnergeticoKcal, macros.SubtotalEnergeticoKcal,
            macros.DiferenciaKcal, macros.DiferenciaPorcentual, macros.EnergiaPendienteKcal, macros.EnergiaExcedenteKcal,
            MapearDiagnosticos("macronutrientes", macros.DatosFaltantes, macros.Errores, macros.Advertencias));

    private static ResultadoMacroPlanificacionDto Mapear(ResultadoMacronutriente macro) => new(
        macro.Modalidad is { } m ? Nombre(m) : null, macro.ValorOriginal, macro.GramosDiarios, macro.GramosPorKg,
        macro.EnergiaKcal, macro.PorcentajeSobreEnergiaMacros, macro.PorcentajeSobreObjetivoCalorico, macro.EsCalculoAutomatico);

    private static DiagnosticoPlanificacionDto[] MapearDiagnosticos(string etapa, IEnumerable<CampoPlanificacion> faltantes,
        IEnumerable<ErrorPlanificacion> errores, IEnumerable<AdvertenciaPlanificacion> advertencias) =>
        faltantes.Select(f => Faltante(Campo(etapa, f)))
            .Concat(errores.Select(e => Diagnostico(e.Codigo.ToString(), Campo(etapa, e.Campo), "error")))
            .Concat(advertencias.Select(a => Advertencia(a.ToString(), etapa))).ToArray();

    private static string Campo(string etapa, CampoPlanificacion campo) =>
        $"{etapa}.{(campo == CampoPlanificacion.ModalidadObjetivo ? "modalidad" : Nombre(campo))}";

    internal static ResultadoDistribucionPlanificacionDto Mapear(ResultadoDistribucionMacros distribucion) => new(
        Nombre(distribucion.Estado), new(distribucion.ObjetivosDiariosOriginales.CaloriasKcal, distribucion.ObjetivosDiariosOriginales.ProteinasG,
            distribucion.ObjetivosDiariosOriginales.CarbohidratosG, distribucion.ObjetivosDiariosOriginales.GrasasG),
        distribucion.EnergiaDiariaDeMacrosKcal, distribucion.DiferenciaEnergiaDiariaKcal, Mapear(distribucion.CaloriasDerivadas),
        new(Mapear(distribucion.CaloriasAsignadas), Mapear(distribucion.Proteinas), Mapear(distribucion.Carbohidratos), Mapear(distribucion.Grasas)),
        Mapear(distribucion.PorcentajeGeneral), new(Mapear(distribucion.PorcentajeProteinas), Mapear(distribucion.PorcentajeCarbohidratos),
            Mapear(distribucion.PorcentajeGrasas)),
        distribucion.Comidas.Select(c => new ComidaCalculadaPlanificacionDto(c.Clave, c.Orden, Nombre(c.Modalidad), Nombre(c.Estado),
            c.PorcentajeGeneral, Mapear(c.Porcentajes), c.ObjetivoCaloricoKcal, c.CaloriasDerivadasKcal, c.SubtotalCaloriasDerivadasKcal,
            Mapear(c.Gramos), c.DiferenciaCaloricaKcal, c.EsCalculoAutomatico,
            MapearDiagnosticos("distribucion.comidas", c.DatosFaltantes, c.Errores, c.Advertencias, c.Clave))).ToArray(),
        MapearDiagnosticos("distribucion", distribucion.DatosFaltantes, distribucion.Errores, distribucion.Advertencias));

    private static MacrosPlanificacionDto Mapear(ValoresMacros v) => new(v.Proteinas, v.Carbohidratos, v.Grasas);
    private static AvancePorcentualPlanificacionDto? Mapear(AvanceDistribucionPorcentual? avance) =>
        avance is null ? null : new(avance.PorcentajeInformado, avance.PorcentajePendiente, avance.PorcentajeExcedido);
    private static BalanceNutrientePlanificacionDto Mapear(BalanceDistribucionMacros b) => new(b.Objetivo, b.TotalDistribuido,
        b.SubtotalParcial, b.Diferencia, b.Pendiente, b.Excedente, b.PorcentajeDistribuido, b.DiferenciaPorcentual,
        b.DiferenciaDePresentacion, b.TieneDiferenciaReal);

    private static DiagnosticoPlanificacionDto[] MapearDiagnosticos(string etapa, IEnumerable<CampoDistribucionMacros> faltantes,
        IEnumerable<ErrorDistribucionMacros> errores, IEnumerable<AdvertenciaDistribucionMacros> advertencias, string? clave = null) =>
        faltantes.Select(f => Faltante($"{etapa}.{Nombre(f)}", clave))
            .Concat(errores.Select(e => Diagnostico(e.Codigo.ToString(), $"{etapa}.{Nombre(e.Campo)}", "error", clave)))
            .Concat(advertencias.Select(a => Advertencia(a.ToString(), etapa, clave))).ToArray();

    internal static ComparacionMenusPlanificacionDto Mapear(ResultadoComparacionMenus comparacion) => new(
        comparacion.Comidas.Select(c => new ComparacionComidaPlanificacionDto(c.Clave, c.ComidaId, c.Nombre, c.Orden, Mapear(c.Objetivos),
            c.FuenteCalorias is { } fuente ? Nombre(fuente) : null, c.CantidadAlternativas, c.CantidadCompletas, c.CantidadIncompletas,
            c.CantidadCombinacionesDeOpciones, Mapear(c.Rango, Mapear),
            c.Menus.Select(m => Mapear(m, c.Clave)).ToArray(), MapearDiagnosticos(c.Diagnosticos, "comidas", c.Clave))).ToArray(),
        Mapear(comparacion.RangoDiario, Mapear), MapearDiagnosticos(comparacion.Diagnosticos, "comparacionMenus"));

    private static ComparacionMenuPlanificacionDto Mapear(ComparacionOpcionMenu m, string? claveComida) =>
        new(m.Clave, m.MenuId, m.SeccionId, m.Nombre, m.EsPredeterminada, Nombre(m.Contexto), Mapear(m.AporteSeccion), Mapear(m.Evaluacion),
            m.Reemplazos.Select(r => new ComparacionReemplazoPlanificacionDto(r.AlternativaId, r.ItemId, r.AlimentoId, r.Cantidad, r.UnidadMedida,
                Mapear(r.Evaluacion), MapearDiagnosticos(r.Diagnosticos, "comidas.menus.reemplazos", claveComida, m.Clave))).ToArray(),
            MapearDiagnosticos(m.Diagnosticos, "comidas.menus", claveComida, m.Clave));

    private static EvaluacionMenuPlanificacionDto Mapear(EvaluacionNutricionalMenu e) => new(Nombre(e.Estado), Mapear(e.Nutrientes, Mapear),
        e.DatosFaltantes.Select(Nombre).ToArray(), e.ObjetivosFaltantes.Select(Nombre).ToArray());
    private static ComparacionNutrientePlanificacionDto Mapear(ComparacionNutrienteMenu c) =>
        new(c.Valor, c.Objetivo, c.Diferencia, c.DiferenciaPorcentual, c.CoberturaPorcentual, c.DiferenciaReal, c.PorcentajeNoRepresentable);
    private static RangoNutrientePlanificacionDto Mapear(RangoNutrienteMenu r) =>
        new(Mapear(r.Minimo), Mapear(r.Maximo), r.PromedioMenusBase, r.CantidadConDatos, r.CantidadEvaluada);
    private static ObjetivosPlanificacionDto Mapear(IndicadoresMenu<decimal?> v) => new(v.Calorias, v.Proteinas, v.Carbohidratos, v.Grasas);
    private static NutrientesPlanificacionDto<R> Mapear<T, R>(IndicadoresMenu<T> i, Func<T, R> mapa) =>
        new(mapa(i.Calorias), mapa(i.Proteinas), mapa(i.Carbohidratos), mapa(i.Grasas));

    private static DiagnosticoPlanificacionDto[] MapearDiagnosticos(IEnumerable<DiagnosticoMenu> diagnosticos,
        string campo, string? claveComida = null, string? claveMenu = null) => diagnosticos.Select(d =>
        Diagnostico(d.Codigo.ToString(), campo, "advertencia", claveComida ?? (claveMenu is null ? d.Clave : null),
            claveMenu, d.Codigo is CodigoDiagnosticoMenu.ReemplazoNoAplicable ? "parcial" : "noDisponible")).ToArray();

    private static DiagnosticoPlanificacionDto Faltante(string campo, string? clave = null) =>
        Diagnostico("DatoFaltante", campo, "info", clave);
    private static DiagnosticoPlanificacionDto Advertencia(string codigo, string campo, string? clave = null) =>
        Diagnostico(codigo, campo, "advertencia", clave, disponibilidad: "disponible");

    internal static DiagnosticoPlanificacionDto Diagnostico(string codigo, string campo, string gravedad,
        string? claveComida = null, string? claveMenu = null, string disponibilidad = "noDisponible") =>
        new(codigo, campo, gravedad, codigo switch
        {
            "DatoFaltante" => "Falta informar un dato para completar este cálculo.",
            "DatoInvalido" or "ValorDebeSerPositivo" or "ValorNegativo" => "El valor informado está fuera del rango admitido.",
            "SolicitudVacia" => "Enviá al menos una etapa de planificación.",
            "ModalidadDesconocida" or "SexoDesconocido" => "El identificador informado no está admitido.",
            "ParametroIncompatible" => "La configuración incluye parámetros incompatibles para esta etapa.",
            "MetodoEnergeticoDesconocido" => "Elegí uno de los métodos energéticos disponibles.",
            "GastoDiarioNoDisponible" or "ReferenciaEnergeticaNoDisponible" => "Faltan datos para obtener el gasto diario de referencia.",
            "FactorActividadNoInformado" => "Informá el factor de actividad para calcular el gasto diario.",
            "LimiteDeComidas" => $"La planificación admite hasta {NutriApi.Utilidades.LimitesEditorDieta.Comidas} comidas.",
            "ClaveInvalida" => "Ingresá una clave válida para identificar el elemento.",
            "ClaveComidaDuplicada" or "ClaveMenuDuplicada" or "ClaveDuplicada" or "ClavePlanificacionDuplicada" => "La clave está repetida.",
            "ReferenciaPlanificacionObsoleta" => "La clave indicada no corresponde a una comida del candidato.",
            "ClaveComidaAusente" or "ClaveMenuAusente" => "Falta la clave de borrador para identificar el elemento.",
            "SinObjetivoVinculado" => "La comida todavía no tiene un objetivo de planificación asociado.",
            "PorcentajesExcedidos" or "PorcentajesNoSuman100" => "Un reparto porcentual completo debe sumar exactamente 100 %.",
            "PorcentajeFueraDeRango" or "DeficitDebeSerMenorA100" => "Revisá el porcentaje informado y el límite de la modalidad.",
            "MultiplesComidasRestantes" or "MasDeUnMacronutrienteRestante" => "Elegí un solo elemento para recibir el restante.",
            "EnergiaInsuficienteParaRestante" or "ObjetivoInsuficienteParaRestante" => "La cantidad ya asignada supera el objetivo disponible.",
            "DesbordamientoDecimal" or "IndicadorFueraDeRangoDecimal" => "El resultado supera la precisión numérica disponible.",
            "ObjetivoInferiorALaPrecision" or "ResultadoInferiorALaPrecision" or "ResiduoNoRepresentable" => "El valor queda fuera de la precisión de publicación.",
            "ResultadoNoPositivo" => "El cálculo requiere un resultado positivo.",
            "DiferenciaRespectoAlObjetivo" => "El valor calculado difiere del objetivo.",
            "AjusteDeRedondeo" or "DiferenciaDePresentacion" => "El redondeo de los valores visibles afecta la presentación del total.",
            "EdadNoInformada" => "La edad no se informó para este método.",
            "CoeficienteSegunCriterioProfesional" => "El cálculo usa el coeficiente informado por el profesional.",
            "FactorActividadNoAplica" => "El método directo ya calcula el gasto diario.",
            "MenuSinAlimentos" or "SeccionSinMenus" or "ComidaSinSecciones" or "SinComidas" => "Faltan componentes de la comida para calcular el total.",
            "AlimentoSinCalculo" => "Hay alimentos sin datos compatibles para el cálculo.",
            "ReemplazoNoAplicable" or "ReemplazoSinVerificar" => "El reemplazo no tiene una equivalencia vigente y verificable.",
            "ContextoSinPredeterminadasUnicas" => "Elegí una opción predeterminada en cada sección para obtener el total de la comida.",
            "PlanificacionInvalida" => "Revisá los diagnósticos de la distribución antes de utilizar las metas afectadas.",
            _ => "Revisá los datos de este cálculo."
        }, disponibilidad, claveComida, claveMenu);
}
