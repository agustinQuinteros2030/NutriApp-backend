using Microsoft.EntityFrameworkCore;
using NutriApi.Calculos;
using NutriApi.DTOs.Dietas;
using NutriApi.DTOs.InteligenciaArtificial;
using NutriApi.Services.Dietas;
using NutriApi.Services.PlantillasDietas;
using NutriApp.Data;
using NutriApp.Enums;
using NutriApp.Models.Dietas;

namespace NutriApi.Services.InteligenciaArtificial;

public static class EvaluadorNutricionalIA
{
    // ==========================================
    // EVALUAR PROPUESTA NUTRICIONAL
    // ==========================================

    public static async Task<EvaluacionNutricionalIADto?>
        EvaluarAsync(
            NutriAppDbContext context,

            int nutricionistaId,

            CrearDietaDesdeContenidoDto dieta,

            ContextoNutricionalIA contexto,

            CancellationToken cancellationToken = default
        )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var contenido = dieta.Contenido;

        if (contenido is null
            || !ValidadorPlantillaDieta.EstructuraValida(contenido)
            || contenido.Comidas.Count == 0)
        {
            return null;
        }

        // ======================================
        // OBTENER ITEMS DE TODOS LOS MENUS
        // ======================================

        var items = contenido.Comidas
            .SelectMany(c => c.Secciones)
            .SelectMany(s => s.Opciones)
            .SelectMany(o => o.Items)
            .ToList();

        if (items.Count == 0)
        {
            return null;
        }

        var alimentosIds = items
            .Select(i => i.AlimentoId)
            .Distinct()
            .ToArray();

        var instantanea = contexto.Alimentos
            .ToDictionary(a => a.AlimentoId);

        // ======================================
        // RECONSULTAR CATALOGO REAL
        // ======================================

        var alimentos = await context.Alimentos
            .AsNoTracking()
            .Where(a =>
                alimentosIds.Contains(a.Id)

                && a.NutricionistaId == nutricionistaId

                && a.Activo

                && a.Categoria.NutricionistaId
                    == nutricionistaId

                && a.Categoria.Activa
            )
            .ToDictionaryAsync(
                a => a.Id,

                cancellationToken
            );

        if (alimentos.Count != alimentosIds.Length)
        {
            return null;
        }

        // ======================================
        // COMPROBAR CAMBIOS EN EL CATALOGO
        // ======================================

        foreach (var alimento in alimentos.Values)
        {
            if (!instantanea.TryGetValue(
                alimento.Id,

                out var original))
            {
                return null;
            }

            if (alimento.CantidadBase <= 0

                || alimento.CantidadBase
                    != original.CantidadBase

                || alimento.UnidadBase
                    != original.UnidadBase

                || alimento.CategoriaAlimentoId
                    != original.CategoriaId

                || alimento.Nombre.Trim()
                    != original.Nombre

                || alimento.Calorias
                    != original.Calorias

                || alimento.Proteinas
                    != original.Proteinas

                || alimento.Carbohidratos
                    != original.Carbohidratos

                || alimento.Grasas
                    != original.Grasas

                || original.Calorias < 0

                || original.Proteinas < 0

                || original.Carbohidratos < 0

                || original.Grasas < 0)
            {
                // El alimento cambió desde que
                // construimos el contexto para la IA.

                return null;
            }
        }

        // ======================================
        // PREPARAR RESULTADOS
        // ======================================

        var evaluacionesMenus =
            new List<EvaluacionMenuIADto>();

        var itemsPredeterminados =
            new List<ItemOpcionComida>();

        var totalesPorSeccion =
            new List<List<TotalesNutricionalesDto>>();

        // ======================================
        // EVALUAR COMIDAS Y SECCIONES
        // ======================================

        foreach (var comida in contenido.Comidas
            .OrderBy(c => c.Orden))
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (comida.Secciones.Count == 0)
            {
                return null;
            }

            foreach (var seccion in comida.Secciones
                .OrderBy(s => s.Orden))
            {
                if (seccion.Opciones.Count == 0

                    || seccion.Opciones.Count(
                        o => o.EsPredeterminada) != 1)
                {
                    return null;
                }

                var totalesSeccion =
                    new List<TotalesNutricionalesDto>();

                // ==============================
                // EVALUAR CADA MENU
                // ==============================

                foreach (var opcion in seccion.Opciones
                    .OrderBy(o => o.Orden))
                {
                    if (opcion.Items.Count == 0)
                    {
                        return null;
                    }

                    var itemsMenu =
                        new List<ItemOpcionComida>();

                    foreach (var itemDto in opcion.Items)
                    {
                        if (!alimentos.TryGetValue(
                            itemDto.AlimentoId,

                            out var alimento))
                        {
                            return null;
                        }

                        if (itemDto.Cantidad <= 0

                            || (UnidadMedida)itemDto.UnidadMedida
                                != alimento.UnidadBase)
                        {
                            return null;
                        }

                        // Entidad temporal.
                        // No se registra en EF Core.

                        itemsMenu.Add(
                            new ItemOpcionComida
                            {
                                AlimentoId =
                                    alimento.Id,

                                Alimento =
                                    alimento,

                                Cantidad =
                                    itemDto.Cantidad,

                                UnidadMedida =
                                    (UnidadMedida)
                                    itemDto.UnidadMedida,

                                Orden =
                                    itemDto.Orden
                            }
                        );
                    }

                    var resultadoMenu =
                        CalculadoraTotalesNutricionales
                            .CalcularOpcion(itemsMenu);

                    if (!resultadoMenu.EsCompleto)
                    {
                        return null;
                    }

                    var totales =
                        MapeadorTotalesNutricionales.Mapear(
                            resultadoMenu
                        );

                    totalesSeccion.Add(totales);

                    evaluacionesMenus.Add(
                        new EvaluacionMenuIADto(
                            comida.Orden,

                            seccion.Orden,

                            opcion.Orden,

                            opcion.EsPredeterminada,

                            totales
                        )
                    );

                    // Solo cuenta el menú predeterminado
                    // para los totales principales.

                    if (opcion.EsPredeterminada)
                    {
                        itemsPredeterminados.AddRange(
                            itemsMenu
                        );
                    }
                }

                totalesPorSeccion.Add(
                    totalesSeccion
                );
            }
        }

        // ======================================
        // CALCULAR TOTAL PREDETERMINADO
        // ======================================

        var resultadoTotal =
            CalculadoraTotalesNutricionales
                .CalcularOpcion(itemsPredeterminados);

        if (!resultadoTotal.EsCompleto
            || resultadoTotal.CantidadItems == 0)
        {
            return null;
        }

        var totalesPredeterminados =
            MapeadorTotalesNutricionales.Mapear(
                resultadoTotal
            );

        // ======================================
        // REUTILIZAR CALCULADORA DE BALANCE
        // ======================================

        var balance =
            CalculadoraBalanceNutricional.Calcular(
                new DietaDetalleDto
                {
                    Nombre = dieta.Nombre,

                    CantidadComidas =
                        contenido.Comidas.Count,

                    ObjetivoCalorias =
                        contenido.ObjetivoCalorias,

                    ObjetivoProteinas =
                        contenido.ObjetivoProteinas,

                    ObjetivoCarbohidratos =
                        contenido.ObjetivoCarbohidratos,

                    ObjetivoGrasas =
                        contenido.ObjetivoGrasas,

                    Totales =
                        totalesPredeterminados
                }
            );

        // ======================================
        // CALCULAR RANGOS DIARIOS
        // ======================================

        var rangos =
            new RangosNutricionalesIADto(
                CalcularRango(
                    totalesPorSeccion,

                    t => t.Calorias!.Value,

                    balance.Calorias
                ),

                CalcularRango(
                    totalesPorSeccion,

                    t => t.Proteinas!.Value,

                    balance.Proteinas
                ),

                CalcularRango(
                    totalesPorSeccion,

                    t => t.Carbohidratos!.Value,

                    balance.Carbohidratos
                ),

                CalcularRango(
                    totalesPorSeccion,

                    t => t.Grasas!.Value,

                    balance.Grasas
                )
            );

        // ======================================
        // OBJETIVOS CONFIGURADOS
        // ======================================

        var objetivos = new[]
        {
            balance.Calorias,

            balance.Proteinas,

            balance.Carbohidratos,

            balance.Grasas
        }
        .Where(b => b.Objetivo.HasValue)
        .ToArray();

        var cumpleObjetivos =
            objetivos.Length > 0

            && objetivos.All(b =>
                b.Estado == "DentroDeRango"
            );

        var rangosConfigurados = new[]
        {
            rangos.Calorias,

            rangos.Proteinas,

            rangos.Carbohidratos,

            rangos.Grasas
        }
        .Where(r =>
            r.TodasLasCombinacionesDentroDeRango
                .HasValue
        )
        .ToArray();

        var cumpleTodasLasCombinaciones =
            rangosConfigurados.Length > 0

            && rangosConfigurados.All(r =>
                r.TodasLasCombinacionesDentroDeRango
                    == true
            );

        // ======================================
        // ADVERTENCIAS
        // ======================================

        var advertencias =
            new List<string>(balance.Advertencias);

        AgregarAdvertenciaRango(
            advertencias,

            "Calorías",

            rangos.Calorias
        );

        AgregarAdvertenciaRango(
            advertencias,

            "Proteínas",

            rangos.Proteinas
        );

        AgregarAdvertenciaRango(
            advertencias,

            "Carbohidratos",

            rangos.Carbohidratos
        );

        AgregarAdvertenciaRango(
            advertencias,

            "Grasas",

            rangos.Grasas
        );

        advertencias.Add(
            "La propuesta requiere revisión "
            + "y aprobación del nutricionista."
        );

        cancellationToken.ThrowIfCancellationRequested();

        return new EvaluacionNutricionalIADto(
            totalesPredeterminados,

            balance,

            evaluacionesMenus.AsReadOnly(),

            rangos,

            cumpleObjetivos,

            cumpleTodasLasCombinaciones,

            advertencias.AsReadOnly()
        );
    }

    // ==========================================
    // CALCULAR RANGO DIARIO DE UN NUTRIENTE
    // ==========================================

    private static RangoNutrienteIADto CalcularRango(
        IEnumerable<List<TotalesNutricionalesDto>> secciones,

        Func<TotalesNutricionalesDto, decimal> selector,

        BalanceNutrienteDto balance
    )
    {
        decimal minimo = 0;

        decimal maximo = 0;

        foreach (var seccion in secciones)
        {
            minimo += seccion.Min(selector);

            maximo += seccion.Max(selector);
        }

        bool? dentroDeRango = null;

        if (balance.Objetivo.HasValue)
        {
            var limiteInferior =
                balance.Objetivo.Value
                - balance.Tolerancia;

            var limiteSuperior =
                balance.Objetivo.Value
                + balance.Tolerancia;

            dentroDeRango =
                minimo >= limiteInferior

                && maximo <= limiteSuperior;
        }

        return new RangoNutrienteIADto(
            minimo,

            maximo,

            dentroDeRango
        );
    }

    // ==========================================
    // ADVERTENCIAS DE MENUS ALTERNATIVOS
    // ==========================================

    private static void AgregarAdvertenciaRango(
        List<string> advertencias,

        string nutriente,

        RangoNutrienteIADto rango
    )
    {
        if (rango.TodasLasCombinacionesDentroDeRango
            == false)
        {
            advertencias.Add(
                $"Existen combinaciones de menús "
                + $"que se apartan del objetivo de "
                + $"{nutriente.ToLowerInvariant()}."
            );
        }
    }
}