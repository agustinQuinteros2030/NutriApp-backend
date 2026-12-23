using System.Globalization;
using NutriApp.Models.Dietas;
using static NutriApi.Calculos.PlanificacionNutricional.CalculadoraOpcionesPlanificadas;
using static NutriApi.Calculos.PlanificacionNutricional.PrecisionPlanificacion;
using Valores = NutriApi.Calculos.PlanificacionNutricional.IndicadoresMenu<decimal?>;
using Rango = NutriApi.Calculos.PlanificacionNutricional.IndicadoresMenu<NutriApi.Calculos.PlanificacionNutricional.RangoNutrienteMenu>;

namespace NutriApi.Calculos.PlanificacionNutricional;

internal static class CalculadoraComparacionMenus
{
    internal static string? ClavePersistidaComida(int id) => ClavePersistida("comida", id);

    internal static ResultadoComparacionMenus Calcular(EntradaComparacionMenus entrada)
    {
        ArgumentNullException.ThrowIfNull(entrada);
        var diagnosticos = new List<DiagnosticoMenu>();
        var comidas = entrada.Comidas.Select(c => (Entrada: c, Clave: c.Clave ?? ClavePersistidaComida(c.Comida.Id)))
            .OrderBy(c => c.Entrada.Comida.Orden).ThenBy(c => c.Entrada.Comida.Id).ToArray();
        var gruposComidas = AgruparPorClave(comidas, c => c.Clave);
        var plan = entrada.Planificacion;
        var gruposPlan = AgruparPorClave(plan?.Comidas ?? [], c => c.Clave);
        foreach (var (clave, grupo) in gruposPlan)
        {
            if (grupo.Length > 1) diagnosticos.Add(new(CodigoDiagnosticoMenu.ClavePlanificacionDuplicada, clave));
            if (!gruposComidas.ContainsKey(clave)) diagnosticos.Add(new(CodigoDiagnosticoMenu.ReferenciaPlanificacionObsoleta, clave));
        }
        if (plan?.Estado == EstadoDistribucionMacros.Invalida) diagnosticos.Add(new(CodigoDiagnosticoMenu.PlanificacionInvalida));
        if (comidas.Length == 0) diagnosticos.Add(new(CodigoDiagnosticoMenu.SinComidas));

        var resultados = comidas.Select(c => CompararComida(c.Entrada, c.Clave,
            c.Clave is not null && gruposComidas.TryGetValue(c.Clave, out var grupo) && grupo.Length > 1,
            plan, gruposPlan, entrada.MembresiasEquivalenciasActivas)).ToArray();
        var objetivosDiarios = plan?.ObjetivosDiariosOriginales ?? entrada.ObjetivosGuardados;
        var rangoDiario = CrearRango(resultados.Select(c => Valores.Crear(n => c.Rango[n].Minimo.Valor)).ToArray(),
            resultados.Select(c => Valores.Crear(n => c.Rango[n].Maximo.Valor)).ToArray(),
            new Valores(objetivosDiarios?.CaloriasKcal, objetivosDiarios?.ProteinasG, objetivosDiarios?.CarbohidratosG, objetivosDiarios?.GrasasG),
            null, diagnosticos);
        return new(Array.AsReadOnly(resultados), rangoDiario, SoloLectura(diagnosticos));
    }

    private static ComparacionComidaMenus CompararComida(ComidaParaCompararMenus entrada, string? clave, bool duplicada,
        ResultadoDistribucionMacros? plan, Dictionary<string, ResultadoDistribucionComida[]> planPorClave,
        IReadOnlySet<(int, int)>? membresias)
    {
        var comida = entrada.Comida;
        var diagnosticos = new List<DiagnosticoMenu>();
        if (string.IsNullOrWhiteSpace(clave)) diagnosticos.Add(new(CodigoDiagnosticoMenu.ClaveComidaAusente));
        if (duplicada) diagnosticos.Add(new(CodigoDiagnosticoMenu.ClaveComidaDuplicada, clave));
        var (objetivos, fuente) = ResolverObjetivos(comida, clave, duplicada, plan, planPorClave, diagnosticos);
        var secciones = comida.Secciones.OrderBy(s => s.Orden).ThenBy(s => s.Id).Select(s => new SeccionEvaluada(s.Id,
            s.Opciones.OrderBy(o => o.Orden).ThenBy(o => o.Id).Select(o => new OpcionEvaluada(o, ClaveMenu(o, entrada.ClavesMenus),
                CalculadoraOpcionesPlanificadas.Calcular(o, membresias))).ToArray())).ToArray();
        if (secciones.Length == 0) diagnosticos.Add(new(CodigoDiagnosticoMenu.ComidaSinSecciones));
        if (secciones.Any(s => s.Opciones.Length == 0)) diagnosticos.Add(new(CodigoDiagnosticoMenu.SeccionSinMenus));

        var opciones = secciones.SelectMany(s => s.Opciones).ToArray();
        var gruposMenus = AgruparPorClave(opciones, o => o.Clave);
        var predeterminadas = secciones.Select(s => s.Opciones.Where(o => o.Opcion.EsPredeterminada).ToArray()).ToArray();
        var contextoPorSeccion = SumarExcepto(predeterminadas.Select(p => p.Length == 1 ? p[0].Aporte.Total : SinDatos).ToArray(), diagnosticos);
        var sinPredeterminadaUnica = predeterminadas.Count(p => p.Length != 1);
        var resultados = new List<ComparacionOpcionMenu>();
        for (var i = 0; i < secciones.Length; i++)
        {
            var contexto = secciones.Length == 1 ? ContextoMenu.ComidaCompleta
                : sinPredeterminadaUnica == (predeterminadas[i].Length == 1 ? 0 : 1)
                    ? ContextoMenu.OtrasSeccionesPredeterminadas : ContextoMenu.SoloSeccion;
            foreach (var opcion in secciones[i].Opciones)
            {
                resultados.Add(CompararOpcion(opcion, secciones[i].Id, clave, objetivos, contextoPorSeccion[i], contexto, gruposMenus));
            }
        }

        // Se elige una opción de cada sección. Las secciones y las comidas son independientes en el modelo actual.
        var minimosSecciones = secciones.Select(s => Extremos(s.Opciones.Select(o => o.Aporte.Minimos).ToArray(), minimo: true)).ToArray();
        var maximosSecciones = secciones.Select(s => Extremos(s.Opciones.Select(o => o.Aporte.Maximos).ToArray(), minimo: false)).ToArray();
        var promedios = secciones.Length == 1 ? opciones.Select(o => o.Aporte.Total).ToArray() : null;
        var extremosComida = CrearRango(minimosSecciones, maximosSecciones, objetivos, promedios, diagnosticos);
        var rango = Rango.Crear(n => extremosComida[n] with
        {
            CantidadConDatos = opciones.Count(o => o.Aporte.Minimos[n].HasValue && o.Aporte.Maximos[n].HasValue),
            CantidadEvaluada = opciones.Length
        });
        var completas = resultados.Count(o => o.Evaluacion.Estado == EstadoDatosMenu.Completo);
        return new(clave, IdPersistido(comida.Id), comida.Nombre, comida.Orden, Publicar(objetivos), fuente, resultados.AsReadOnly(),
            resultados.Count, completas, resultados.Count - completas, ContarCombinaciones(secciones), rango, SoloLectura(diagnosticos));
    }

    private static ComparacionOpcionMenu CompararOpcion(OpcionEvaluada opcion, int seccionId, string? claveComida, Valores objetivos,
        Valores otrasSecciones, ContextoMenu contexto, Dictionary<string, OpcionEvaluada[]> gruposMenus)
    {
        var diagnosticos = opcion.Aporte.Diagnosticos.ToList();
        if (string.IsNullOrWhiteSpace(opcion.Clave)) diagnosticos.Add(new(CodigoDiagnosticoMenu.ClaveMenuAusente));
        else if (gruposMenus[opcion.Clave].Length > 1) diagnosticos.Add(new(CodigoDiagnosticoMenu.ClaveMenuDuplicada, opcion.Clave));
        if (contexto == ContextoMenu.SoloSeccion) diagnosticos.Add(new(CodigoDiagnosticoMenu.ContextoSinPredeterminadasUnicas));
        var total = Sumar(otrasSecciones, opcion.Aporte.Total, diagnosticos);
        var reemplazos = opcion.Aporte.Reemplazos.Select(r =>
        {
            var advertencias = r.Diagnostico is null ? new List<DiagnosticoMenu>() : [r.Diagnostico];
            var aporteConReemplazo = Sumar(otrasSecciones, r.Aporte, advertencias);
            return new ComparacionReemplazoMenu(IdPersistido(r.Alternativa.Id), IdPersistido(r.ItemId), r.Alternativa.AlimentoId,
                r.Cantidad, r.Unidad, Evaluar(aporteConReemplazo, objetivos), SoloLectura(advertencias));
        }).ToArray();
        return new(opcion.Clave, claveComida, IdPersistido(opcion.Opcion.Id), IdPersistido(seccionId), opcion.Opcion.Nombre,
            opcion.Opcion.EsPredeterminada, contexto, Publicar(opcion.Aporte.Total), Evaluar(total, objetivos),
            Array.AsReadOnly(reemplazos), SoloLectura(diagnosticos));
    }

    private static (Valores Valores, FuenteCaloriasObjetivoMenu? Fuente) ResolverObjetivos(Comida comida, string? clave, bool duplicada,
        ResultadoDistribucionMacros? plan, Dictionary<string, ResultadoDistribucionComida[]> porClave, List<DiagnosticoMenu> diagnosticos)
    {
        if (plan is null)
        {
            var guardados = new Valores(comida.ObjetivoCalorias, comida.ObjetivoProteinas, comida.ObjetivoCarbohidratos, comida.ObjetivoGrasas);
            return (Valores.Crear(n => guardados[n] >= 0m ? guardados[n] : null),
                comida.ObjetivoCalorias >= 0m ? FuenteCaloriasObjetivoMenu.Guardadas : null);
        }
        if (clave is null || duplicada || !porClave.TryGetValue(clave, out var coincidencias) || coincidencias.Length != 1)
        {
            diagnosticos.Add(new(CodigoDiagnosticoMenu.SinObjetivoVinculado, clave));
            return (SinDatos, null);
        }

        var objetivo = coincidencias[0];
        var afectados = plan.Errores.Where(e => e.Codigo is CodigoErrorDistribucionMacros.PorcentajesExcedidos
            or CodigoErrorDistribucionMacros.PorcentajesNoSuman100 or CodigoErrorDistribucionMacros.ResiduoNoRepresentable).Select(e => e.Campo).ToHashSet();
        if (afectados.Contains(CampoDistribucionMacros.PorcentajeGeneral))
        {
            diagnosticos.Add(new(CodigoDiagnosticoMenu.SinObjetivoVinculado, clave));
            return (SinDatos, null);
        }
        var proteinas = afectados.Contains(CampoDistribucionMacros.Proteinas) ? null : objetivo.Gramos.Proteinas;
        var carbohidratos = afectados.Contains(CampoDistribucionMacros.Carbohidratos) ? null : objetivo.Gramos.Carbohidratos;
        var grasas = afectados.Contains(CampoDistribucionMacros.Grasas) ? null : objetivo.Gramos.Grasas;
        var asignadas = afectados.Contains(CampoDistribucionMacros.Calorias) ? null : objetivo.ObjetivoCaloricoKcal;
        var derivadas = proteinas.HasValue && carbohidratos.HasValue && grasas.HasValue ? objetivo.CaloriasDerivadasKcal : null;
        var calorias = asignadas ?? derivadas;
        if (calorias is null && proteinas is null && carbohidratos is null && grasas is null)
        {
            diagnosticos.Add(new(CodigoDiagnosticoMenu.SinObjetivoVinculado, clave));
        }
        return (new Valores(calorias, proteinas, carbohidratos, grasas), asignadas.HasValue ? FuenteCaloriasObjetivoMenu.Asignadas
            : derivadas.HasValue ? FuenteCaloriasObjetivoMenu.DerivadasDeMacros : null);
    }

    private static EvaluacionNutricionalMenu Evaluar(Valores reales, Valores objetivos)
    {
        var nutrientes = IndicadoresMenu<ComparacionNutrienteMenu>.Crear(n => Comparar(reales[n], objetivos[n]));
        var faltantes = Enum.GetValues<NutrienteMenu>().Where(n => reales[n] is null).ToArray();
        var estado = faltantes.Length switch
        {
            0 => EstadoDatosMenu.Completo,
            4 => EstadoDatosMenu.Incompleto,
            _ => EstadoDatosMenu.Parcial
        };
        return new(nutrientes, estado, Array.AsReadOnly(faltantes),
            Array.AsReadOnly(Enum.GetValues<NutrienteMenu>().Where(n => objetivos[n] is null).ToArray()));
    }

    private static ComparacionNutrienteMenu Comparar(decimal? valor, decimal? objetivo)
    {
        if (objetivo < 0m) objetivo = null;
        var diferencia = valor - objetivo;
        var calcularPorcentaje = diferencia.HasValue && objetivo is > 0m;
        var porcentaje = calcularPorcentaje ? Porcentaje(diferencia!.Value, objetivo!.Value) : null;
        var cobertura = calcularPorcentaje ? Porcentaje(valor!.Value, objetivo!.Value) : null;
        return new(Redondear(valor), Redondear(objetivo), Redondear(diferencia), Redondear(porcentaje), Redondear(cobertura),
            diferencia is not (null or 0m), calcularPorcentaje && (!porcentaje.HasValue || !cobertura.HasValue));
    }

    private static Rango CrearRango(Valores[] minimos, Valores[] maximos, Valores objetivos, Valores[]? menusBase,
        List<DiagnosticoMenu> diagnosticos)
    {
        var min = minimos.Length == 0 ? SinDatos : Sumar(minimos, diagnosticos);
        var max = maximos.Length == 0 ? SinDatos : Sumar(maximos, diagnosticos);
        return Rango.Crear(n => new(Comparar(min[n], objetivos[n]), Comparar(max[n], objetivos[n]),
            Promedio(menusBase, n), Enumerable.Range(0, minimos.Length).Count(i => minimos[i][n].HasValue && maximos[i][n].HasValue), minimos.Length));
    }

    private static decimal? Promedio(Valores[]? menu, NutrienteMenu nutriente)
    {
        if (menu is not { Length: > 0 } || menu.Any(m => m[nutriente] is null)) return null;
        var promedio = Indicador(() => menu.Sum(m => m[nutriente]!.Value) / menu.Length);
        if (promedio.HasValue) return Redondear(promedio);

        var minimo = menu.Min(m => m[nutriente]!.Value);
        return Redondear(Indicador(() => minimo + menu.Sum(m => (m[nutriente]!.Value - minimo) / menu.Length)));
    }

    private static long? ContarCombinaciones(SeccionEvaluada[] secciones)
    {
        if (secciones.Length == 0 || secciones.Any(s => s.Opciones.Length == 0)) return 0;
        long combinaciones = 1;
        foreach (var seccion in secciones)
        {
            if (combinaciones > long.MaxValue / seccion.Opciones.Length) return null;
            combinaciones *= seccion.Opciones.Length;
        }
        return combinaciones;
    }

    private static Valores Publicar(Valores valores) => Valores.Crear(n => valores[n] >= 0m ? Redondear(valores[n]) : null);

    private static string? ClaveMenu(OpcionSeccionComida opcion, IReadOnlyDictionary<OpcionSeccionComida, string>? claves) =>
        claves is not null && claves.TryGetValue(opcion, out var clave) ? clave : ClavePersistida("menu", opcion.Id);

    private static int? IdPersistido(int id) => id > 0 ? id : null;

    private static string? ClavePersistida(string tipo, int id) =>
        id > 0 ? $"{tipo}:{id.ToString(CultureInfo.InvariantCulture)}" : null;

    private static Dictionary<string, T[]> AgruparPorClave<T>(IEnumerable<T> valores, Func<T, string?> clave) =>
        valores.GroupBy(clave, StringComparer.Ordinal).Where(g => !string.IsNullOrWhiteSpace(g.Key))
            .ToDictionary(g => g.Key!, g => g.ToArray(), StringComparer.Ordinal);

    private static IReadOnlyList<DiagnosticoMenu> SoloLectura(IEnumerable<DiagnosticoMenu> diagnosticos) =>
        Array.AsReadOnly(diagnosticos.Distinct().ToArray());

    private sealed record SeccionEvaluada(int Id, OpcionEvaluada[] Opciones);
    private sealed record OpcionEvaluada(OpcionSeccionComida Opcion, string? Clave, AporteOpcion Aporte);
}
