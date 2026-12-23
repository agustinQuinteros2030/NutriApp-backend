using Microsoft.EntityFrameworkCore;
using NutriApi.Calculos;
using NutriApi.DTOs.Dietas;
using NutriApi.DTOs.PlanPaciente;
using NutriApi.Services.Dietas;
using NutriApi.Utilidades;
using NutriApp.Data;
using NutriApp.Enums;
using NutriApp.Models.Alimentos;
using NutriApp.Models.Dietas;

namespace NutriApi.Services.PlanPaciente;

public class PlanPacienteService : IPlanPacienteService
{
    private readonly NutriAppDbContext _context;

    public PlanPacienteService(NutriAppDbContext context)
    {
        _context = context;
    }

    // ==========================================
    // MI PLAN ACTIVO
    // ==========================================

    public Task<MiPlanDto?> ObtenerMiPlanAsync(int pacienteId) =>
        ConcurrenciaDietaPaciente.LeerInstantaneaAsync(_context, () => ConsultarMiPlanAsync(pacienteId));

    internal sealed record PlanActivo(Dieta Dieta, int NutricionistaId);

    internal IQueryable<PlanActivo> ConsultarPlanActivo(int pacienteId)
    {
        return _context
            .Dietas.AsNoTracking()
            .Where(d =>
                d.PacienteId == pacienteId
                && d.Estado == EstadoDieta.Activa
            )
            .OrderByDescending(d => d.Version)
            .ThenByDescending(d => d.Id)

            // HIDRATACIÓN
            .Include(d => d.Hidratacion)

            // SUPLEMENTACIÓN
            .Include(d => d.Suplementacion)

            // ALIMENTOS
            .Include(d => d.Comidas)
                .ThenInclude(c => c.Secciones)
                    .ThenInclude(s => s.Opciones)
                        .ThenInclude(o => o.Items)
                            .ThenInclude(i => i.Alimento)

            // ALTERNATIVAS + ALIMENTO
            .Include(d => d.Comidas)
                .ThenInclude(c => c.Secciones)
                    .ThenInclude(s => s.Opciones)
                        .ThenInclude(o => o.Items)
                            .ThenInclude(i => i.Alternativas.Where(a => a.Activa))
                                .ThenInclude(a => a.Alimento)

            // ALTERNATIVAS + GRUPO
            .Include(d => d.Comidas)
                .ThenInclude(c => c.Secciones)
                    .ThenInclude(s => s.Opciones)
                        .ThenInclude(o => o.Items)
                            .ThenInclude(i => i.Alternativas.Where(a => a.Activa))
                                .ThenInclude(a => a.GrupoEquivalencia)

            .AsSingleQuery()
            .Select(d => new PlanActivo(d, d.Paciente.NutricionistaId));
    }

    private async Task<MiPlanDto?> ConsultarMiPlanAsync(int pacienteId)
    {
        var plan = await ConsultarPlanActivo(pacienteId).FirstOrDefaultAsync();

        if (plan is null)
        {
            return null;
        }

        var dieta = plan.Dieta;

        // ==========================================
        // VALIDAR AISLAMIENTO DE ALIMENTOS
        // ==========================================

        if (TieneAlimentosPrincipalesAjenos(
            dieta,
            plan.NutricionistaId
        ))
        {
            return null;
        }

        // ==========================================
        // SUPLEMENTACIÓN
        // ==========================================

        if (dieta.Suplementacion is not null)
        {
            var suplementacionId = dieta.Suplementacion.Id;

            dieta.Suplementacion.Items = await _context
                .Set<ItemSuplementacion>()
                .AsNoTracking()
                .Where(i =>
                    i.SuplementacionDietaId == suplementacionId
                    && i.SuplementacionDieta.Dieta.PacienteId
                        == pacienteId
                    && i.SuplementacionDieta.DietaId
                        == dieta.Id
                )
                .OrderBy(i => i.Orden)
                .ThenBy(i => i.Id)
                .ToListAsync();
        }

        // ==========================================
        // EQUIVALENCIAS ACTIVAS
        // ==========================================

        var equivalencias =
            await ObtenerEquivalenciasActivasAsync(dieta);

        return MapearPlan(dieta, equivalencias);
    }

    // ==========================================
    // MAPEAR PLAN COMPLETO
    // ==========================================

    private static MiPlanDto MapearPlan(
        Dieta dieta,
        List<EquivalenciaAlimento> equivalencias
    )
    {
        var equivalenciasActivas = equivalencias
            .Where(e => e.Activa)
            .Select(e => (e.GrupoEquivalenciaId, e.AlimentoId))
            .ToHashSet();

        var seccionesTotales = dieta.Comidas
            .SelectMany(c => c.Secciones)
            .ToList();

        var resultadoTotales =
            CalculadoraTotalesNutricionales.CalcularSecciones(
                seccionesTotales
            );

        return new MiPlanDto
        {
            Id = dieta.Id,

            Nombre = dieta.Nombre,

            Descripcion = dieta.Descripcion,

            Version = dieta.Version,

            Estado = dieta.Estado.ToString(),

            FechaInicio = dieta.FechaInicio,

            FechaFin = dieta.FechaFin,

            ObservacionesGenerales = dieta.ObservacionesGenerales,

            Objetivos = new(dieta.ObjetivoCalorias, dieta.ObjetivoProteinas, dieta.ObjetivoCarbohidratos, dieta.ObjetivoGrasas),

            Totales = MapearTotales(resultadoTotales),

            Comidas = dieta
                .Comidas.OrderBy(c => c.Orden)
                .ThenBy(c => c.Id)
                .Select(c => MapearComida(c, equivalenciasActivas))
                .ToList(),

            Hidratacion = dieta.Hidratacion is null
                ? null
                : new MiPlanHidratacionDto
                {
                    MililitrosDiarios = dieta.Hidratacion.MililitrosDiarios,

                    VasosDiarios = dieta.Hidratacion.VasosDiarios,

                    Observaciones = dieta.Hidratacion.Observaciones,
                },

            Suplementacion = dieta.Suplementacion is null
                ? null
                : MapearSuplementacion(dieta.Suplementacion),
        };
    }

    // ==========================================
    // COMIDA
    // ==========================================

    private static MiPlanComidaDto MapearComida(
        Comida comida,
        HashSet<(int GrupoEquivalenciaId, int AlimentoId)> equivalencias
    )
    {
        var resultadoTotales =
            CalculadoraTotalesNutricionales.CalcularSecciones(
                comida.Secciones
            );

        return new MiPlanComidaDto
        {
            Id = comida.Id,

            Nombre = comida.Nombre,

            Tipo = comida.Tipo.ToString(),

            Orden = comida.Orden,

            Observaciones = comida.Observaciones,

            Totales = MapearTotales(resultadoTotales),

            Objetivos = new(comida.ObjetivoCalorias, comida.ObjetivoProteinas, comida.ObjetivoCarbohidratos, comida.ObjetivoGrasas),

            Secciones = comida
                .Secciones.OrderBy(s => s.Orden)
                .ThenBy(s => s.Id)
                .Select(s => MapearSeccion(s, equivalencias))
                .ToList(),
        };
    }

    // ==========================================
    // SECCIÓN
    // ==========================================

    private static MiPlanSeccionDto MapearSeccion(
        SeccionComida seccion,
        HashSet<(int GrupoEquivalenciaId, int AlimentoId)> equivalencias
    )
    {
        return new MiPlanSeccionDto
        {
            Id = seccion.Id,

            Nombre = seccion.Nombre,

            Tipo = seccion.Tipo.ToString(),

            Orden = seccion.Orden,

            Observaciones = seccion.Observaciones,

            Opciones = seccion
                .Opciones.OrderBy(o => o.Orden)
                .ThenBy(o => o.Id)
                .Select(o => MapearOpcion(o, equivalencias))
                .ToList(),
        };
    }

    // ==========================================
    // OPCIÓN
    // ==========================================

    private static MiPlanOpcionDto MapearOpcion(
        OpcionSeccionComida opcion,
        HashSet<(int GrupoEquivalenciaId, int AlimentoId)> equivalencias
    )
    {
        var resultadoTotales =
            CalculadoraTotalesNutricionales.CalcularOpcion(
                opcion.Items
            );

        return new MiPlanOpcionDto
        {
            Id = opcion.Id,

            Nombre = PresentacionMenu.Nombre(opcion.Nombre, opcion.Orden),

            Orden = opcion.Orden,

            EsPredeterminada = opcion.EsPredeterminada,

            Observaciones = opcion.Observaciones,

            Totales = MapearTotales(resultadoTotales),

            Items = opcion
                .Items.OrderBy(i => i.Orden)
                .ThenBy(i => i.Id)
                .Select(i => MapearItem(i, equivalencias))
                .ToList(),
        };
    }

    // ==========================================
    // ITEM
    // ==========================================

    private static MiPlanItemDto MapearItem(
       ItemOpcionComida item,
       HashSet<(int GrupoEquivalenciaId, int AlimentoId)> equivalencias
   )
    {
        var alimento = item.Alimento;

        return new MiPlanItemDto
        {
            Id = item.Id,
            AlimentoId = item.AlimentoId,
            Alimento = alimento?.Nombre ?? string.Empty,
            Cantidad = item.Cantidad,
            UnidadMedida = item.UnidadMedida.ToString(),
            Indicaciones = item.Indicaciones,
            Orden = item.Orden,

            Nutricion = alimento is null
                ? null
                : CalcularNutricion(
                    item.Cantidad,
                    item.UnidadMedida,
                    alimento
                ),

            Alternativas = MapearAlternativas(item, equivalencias),
        };
    }
    // ==========================================
    // ALTERNATIVAS
    // ==========================================

    private static List<MiPlanAlternativaDto> MapearAlternativas(
     ItemOpcionComida item,
     HashSet<(int GrupoEquivalenciaId, int AlimentoId)> equivalencias
 )
    {
        var resultado = new List<MiPlanAlternativaDto>();

        var origen = item.Alimento;

        if (origen is null
            || !origen.Activo
            || item.Cantidad <= 0
            || origen.CantidadBase <= 0
            || item.UnidadMedida != origen.UnidadBase)
        {
            return resultado;
        }

        foreach (var alternativa in item.Alternativas.Where(a => a.Activa))
        {
            var destino = alternativa.Alimento;
            var grupo = alternativa.GrupoEquivalencia;

            if (destino is null
                || !destino.Activo
                || destino.CantidadBase <= 0
                || alternativa.AlimentoId == item.AlimentoId
                || destino.NutricionistaId != origen.NutricionistaId)
            {
                continue;
            }

            if (grupo is null
                || !grupo.Activo
                || grupo.NutricionistaId != origen.NutricionistaId
                || !Enum.IsDefined(grupo.Criterio))
            {
                continue;
            }

            var origenValido = equivalencias.Contains((
                alternativa.GrupoEquivalenciaId,
                item.AlimentoId
            ));

            var destinoValido = equivalencias.Contains((
                alternativa.GrupoEquivalenciaId,
                alternativa.AlimentoId
            ));

            if (!origenValido || !destinoValido)
            {
                continue;
            }

            var valorOrigen = CalculadoraEquivalencias
                .ObtenerValorCriterio(origen, grupo.Criterio);

            var valorDestino = CalculadoraEquivalencias
                .ObtenerValorCriterio(destino, grupo.Criterio);

            if (!valorOrigen.HasValue
                || valorOrigen.Value <= 0
                || !valorDestino.HasValue
                || valorDestino.Value <= 0)
            {
                continue;
            }

            var cantidadCalculada =
                CalculadoraEquivalencias.CalcularCantidadDestino(
                    item.Cantidad,
                    origen,
                    destino,
                    grupo.Criterio
                );

            if (cantidadCalculada <= 0)
            {
                continue;
            }

            var nutricion = CalcularNutricion(
                cantidadCalculada,
                destino.UnidadBase,
                destino
            );

            resultado.Add(new MiPlanAlternativaDto
            {
                Id = alternativa.Id,
                AlimentoId = alternativa.AlimentoId,
                Alimento = destino.Nombre,
                GrupoEquivalenciaId = alternativa.GrupoEquivalenciaId,
                GrupoEquivalencia = grupo.Nombre,
                CantidadCalculada = cantidadCalculada,
                UnidadMedida = destino.UnidadBase.ToString(),
                Nutricion = nutricion,
            });
        }

        return resultado
            .OrderBy(a => a.Alimento)
            .ToList();
    }

    // ==========================================
    // NUTRICIÓN
    // ==========================================

    private static PlanNutricionDto? CalcularNutricion(
     decimal cantidad,
     UnidadMedida unidad,
     Alimento alimento
 )
    {
        if (cantidad <= 0
            || alimento.CantidadBase <= 0
            || unidad != alimento.UnidadBase)
        {
            return null;
        }

        var resultado = CalculadoraNutricional.Calcular(
            cantidad,
            alimento.CantidadBase,
            alimento.Calorias,
            alimento.Proteinas,
            alimento.Carbohidratos,
            alimento.Grasas
        );

        return new PlanNutricionDto
        {
            Calorias = resultado.Calorias,
            Proteinas = resultado.Proteinas,
            Carbohidratos = resultado.Carbohidratos,
            Grasas = resultado.Grasas,
        };
    }
    // ==========================================
    // TOTALES
    // ==========================================

    private static PlanTotalesNutricionalesDto MapearTotales(
        ResultadoTotalesNutricionales resultado
    )
    {
        return new PlanTotalesNutricionalesDto
        {
            Calorias = resultado.Calorias,

            Proteinas = resultado.Proteinas,

            Carbohidratos = resultado.Carbohidratos,

            Grasas = resultado.Grasas,

            CantidadItems = resultado.CantidadItems,

            ItemsSinCalculo = resultado.ItemsSinCalculo,

            SeccionesSinOpcionPredeterminada =
                resultado.SeccionesSinOpcionPredeterminada,

            EsCompleto = resultado.EsCompleto,
        };
    }

    // ==========================================
    // SUPLEMENTACIÓN
    // ==========================================

    private static MiPlanSuplementacionDto MapearSuplementacion(
        SuplementacionDieta suplementacion
    )
    {
        return new MiPlanSuplementacionDto
        {
            ObservacionesGenerales =
                suplementacion.ObservacionesGenerales,

            Items = suplementacion
                .Items.OrderBy(i => i.Orden)
                .ThenBy(i => i.Id)
                .Select(i => new MiPlanSuplementoDto
                {
                    Id = i.Id,

                    Nombre = i.Nombre,

                    Cantidad = i.Cantidad,

                    Unidad = i.Unidad,

                    Momento = i.Momento,

                    Indicaciones = i.Indicaciones,

                    Orden = i.Orden,
                })
                .ToList(),
        };
    }

    // ==========================================
    // OBTENER PLAN POR DIETA
    // ==========================================

    public Task<MiPlanDto?> ObtenerPlanPorDietaAsync(int nutricionistaId, int pacienteId, int dietaId) =>
        ConcurrenciaDietaPaciente.LeerInstantaneaAsync(
            _context, () => ConsultarPlanPorDietaAsync(nutricionistaId, pacienteId, dietaId)
        );

    private async Task<MiPlanDto?> ConsultarPlanPorDietaAsync(
    int nutricionistaId,
    int pacienteId,
    int dietaId
)
    {
        var dieta = await _context
            .Dietas.AsNoTracking()
            .Where(d =>
                d.Id == dietaId
                && d.PacienteId == pacienteId
                && d.Paciente.NutricionistaId == nutricionistaId
            )

            // HIDRATACIÓN
            .Include(d => d.Hidratacion)

            // SUPLEMENTACIÓN
            .Include(d => d.Suplementacion)
                .ThenInclude(s => s!.Items)

            // ITEMS + ALIMENTOS
            .Include(d => d.Comidas)
                .ThenInclude(c => c.Secciones)
                    .ThenInclude(s => s.Opciones)
                        .ThenInclude(o => o.Items)
                            .ThenInclude(i => i.Alimento)

            // ALTERNATIVAS + ALIMENTO
            .Include(d => d.Comidas)
                .ThenInclude(c => c.Secciones)
                    .ThenInclude(s => s.Opciones)
                        .ThenInclude(o => o.Items)
                            .ThenInclude(i => i.Alternativas.Where(a => a.Activa))
                                .ThenInclude(a => a.Alimento)

            // ALTERNATIVAS + GRUPO
            .Include(d => d.Comidas)
                .ThenInclude(c => c.Secciones)
                    .ThenInclude(s => s.Opciones)
                        .ThenInclude(o => o.Items)
                            .ThenInclude(i => i.Alternativas.Where(a => a.Activa))
                                .ThenInclude(a => a.GrupoEquivalencia)

            .AsSplitQuery()
            .FirstOrDefaultAsync();

        if (dieta is null)
        {
            return null;
        }

        // ==========================================
        // VALIDAR AISLAMIENTO DE ALIMENTOS
        // ==========================================

        if (TieneAlimentosPrincipalesAjenos(
            dieta,
            nutricionistaId
        ))
        {
            return null;
        }

        // ==========================================
        // EQUIVALENCIAS ACTIVAS
        // ==========================================

        var equivalencias =
            await ObtenerEquivalenciasActivasAsync(dieta);

        return MapearPlan(dieta, equivalencias);
    }

    private static bool TieneAlimentosPrincipalesAjenos(
    Dieta dieta,
    int nutricionistaId
)
    {
        return dieta.Comidas
            .SelectMany(c => c.Secciones)
            .SelectMany(s => s.Opciones)
            .SelectMany(o => o.Items)
            .Any(i =>
                i.Alimento is not null
                && i.Alimento.NutricionistaId != nutricionistaId
            );
    }

    private async Task<MiPlanDto?> MapearPlanSeguroAsync(Dieta dieta)
    {
        if (dieta.Paciente is null)
        {
            return null;
        }

        var nutricionistaId = dieta.Paciente.NutricionistaId;

        var todosLosItems = dieta.Comidas
            .SelectMany(c => c.Secciones)
            .SelectMany(s => s.Opciones)
            .SelectMany(o => o.Items)
            .ToList();

        if (todosLosItems.Any(i =>
            i.Alimento is null
            || i.Alimento.NutricionistaId != nutricionistaId))
        {
            return null;
        }

        var alternativasValidas = todosLosItems
            .SelectMany(i => i.Alternativas)
            .Where(a =>
                a.Activa
                && a.Alimento is not null
                && a.Alimento.NutricionistaId == nutricionistaId
                && a.GrupoEquivalencia is not null
                && a.GrupoEquivalencia.NutricionistaId == nutricionistaId
            )
            .ToList();

        var gruposIds = alternativasValidas
            .Select(a => a.GrupoEquivalenciaId)
            .Distinct()
            .ToList();

        var alimentosIds = todosLosItems
            .Select(i => i.AlimentoId)
            .Concat(alternativasValidas.Select(a => a.AlimentoId))
            .Distinct()
            .ToList();

        var equivalencias = gruposIds.Count == 0
            ? new List<EquivalenciaAlimento>()
            : await _context
                .EquivalenciasAlimentos
                .AsNoTracking()
                .Where(e =>
                    gruposIds.Contains(e.GrupoEquivalenciaId)
                    && alimentosIds.Contains(e.AlimentoId)
                    && e.Activa
                    && e.Alimento.NutricionistaId == nutricionistaId
                    && e.GrupoEquivalencia.NutricionistaId == nutricionistaId
                )
                .ToListAsync();

        return MapearPlan(dieta, equivalencias);
    }

    private async Task<List<EquivalenciaAlimento>>
     ObtenerEquivalenciasActivasAsync(Dieta dieta)
    {
        var todosLosItems = dieta
            .Comidas.SelectMany(c => c.Secciones)
            .SelectMany(s => s.Opciones)
            .SelectMany(o => o.Items)
            .ToList();

        var alternativasActivas = todosLosItems
            .SelectMany(i => i.Alternativas)
            .Where(a => a.Activa)
            .ToList();

        var gruposIds = alternativasActivas
            .Select(a => a.GrupoEquivalenciaId)
            .Distinct()
            .ToList();

        if (gruposIds.Count == 0)
        {
            return new List<EquivalenciaAlimento>();
        }

        var alimentosIds = todosLosItems
            .Select(i => i.AlimentoId)
            .Concat(
                alternativasActivas.Select(a => a.AlimentoId)
            )
            .Distinct()
            .ToList();

        return await _context
            .EquivalenciasAlimentos.AsNoTracking()
            .Where(e =>
                gruposIds.Contains(e.GrupoEquivalenciaId)
                && alimentosIds.Contains(e.AlimentoId)
                && e.Activa
            )
            .ToListAsync();
    }
}
