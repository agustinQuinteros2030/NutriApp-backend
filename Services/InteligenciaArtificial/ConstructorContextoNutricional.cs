using Microsoft.EntityFrameworkCore;
using NutriApp.Data;
using NutriApp.Enums;

namespace NutriApi.Services.InteligenciaArtificial;

public sealed class ConstructorContextoNutricional
{
    public const int MaxAlimentos = 60;

    private const int MaxCandidatos = 1000;

    private readonly NutriAppDbContext _context;

    public ConstructorContextoNutricional(
        NutriAppDbContext context
    )
    {
        _context = context;
    }

    public async Task<ResultadoContextoNutricionalIA> ConstruirAsync(
        int nutricionistaId,
        int[]? alimentosPermitidosIds = null,
        int[]? alimentosObligatoriosIds = null,
        int[]? alimentosExcluidosIds = null,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (nutricionistaId <= 0)
        {
            return Error("El nutricionista no es válido.");
        }

        var permitidos = alimentosPermitidosIds;

        var obligatorios =
            alimentosObligatoriosIds ?? [];

        var excluidos =
            alimentosExcluidosIds ?? [];

        if ((permitidos is not null && !IdsValidos(permitidos))
            || !IdsValidos(obligatorios)
            || !IdsValidos(excluidos))
        {
            return Error(
                "Las referencias alimentarias son inválidas "
                + "o superan el límite permitido."
            );
        }

        if (permitidos is { Length: 0 })
        {
            return Error(
                "La selección de alimentos permitidos está vacía."
            );
        }

        if (obligatorios.Intersect(excluidos).Any())
        {
            return Error(
                "Un alimento no puede ser obligatorio y excluido."
            );
        }

        if (permitidos is not null
            && obligatorios.Except(permitidos).Any())
        {
            return Error(
                "Los alimentos obligatorios deben formar parte "
                + "de los alimentos permitidos."
            );
        }

        if (permitidos is not null
            && permitidos.Intersect(excluidos).Any())
        {
            return Error(
                "Un alimento no puede estar permitido y excluido."
            );
        }

        var existeNutricionista = await _context.Nutricionistas
            .AsNoTracking()
            .AnyAsync(
                n => n.Id == nutricionistaId,
                cancellationToken
            );

        if (!existeNutricionista)
        {
            return Error("El nutricionista no existe.");
        }

        // Validar también la pertenencia de las exclusiones.

        if (excluidos.Length > 0)
        {
            var cantidadExcluidos = await _context.Alimentos
                .AsNoTracking()
                .CountAsync(
                    a => a.NutricionistaId == nutricionistaId
                        && excluidos.Contains(a.Id),
                    cancellationToken
                );

            if (cantidadExcluidos != excluidos.Length)
            {
                return Error(
                    "Uno o más alimentos excluidos "
                    + "no están disponibles."
                );
            }
        }

        // Obtener únicamente alimentos propios y utilizables.

        var query = _context.Alimentos
            .AsNoTracking()
            .Where(a =>
                a.NutricionistaId == nutricionistaId
                && a.Activo
                && a.Categoria.NutricionistaId == nutricionistaId
                && a.Categoria.Activa
                && a.CantidadBase > 0
                && a.Calorias.HasValue
                && a.Calorias.Value >= 0
                && a.Proteinas.HasValue
                && a.Proteinas.Value >= 0
                && a.Carbohidratos.HasValue
                && a.Carbohidratos.Value >= 0
                && a.Grasas.HasValue
                && a.Grasas.Value >= 0
                && (
                    a.UnidadBase == UnidadMedida.Gramos
                    || a.UnidadBase == UnidadMedida.Mililitros
                    || a.UnidadBase == UnidadMedida.Unidad
                    || a.UnidadBase == UnidadMedida.Porcion
                )
            );

        if (permitidos is not null)
        {
            query = query.Where(a =>
                permitidos.Contains(a.Id)
            );
        }

        if (excluidos.Length > 0)
        {
            query = query.Where(a =>
                !excluidos.Contains(a.Id)
            );
        }

        var candidatos = await query
            .OrderBy(a => a.Id)
            .Take(MaxCandidatos + 1)
            .Select(a => new AlimentoContextoIA(
                string.Empty,
                a.Id,
                a.CategoriaAlimentoId,
                a.Nombre,
                a.CantidadBase,
                a.UnidadBase,
                a.Calorias!.Value,
                a.Proteinas!.Value,
                a.Carbohidratos!.Value,
                a.Grasas!.Value,
                false
            ))
            .ToListAsync(cancellationToken);

        if (candidatos.Count > MaxCandidatos)
        {
            return Error(
                "El catálogo es demasiado amplio. "
                + "Seleccioná los alimentos permitidos."
            );
        }

        candidatos = candidatos
            .Where(a =>
                !string.IsNullOrWhiteSpace(a.Nombre)
                && a.Nombre.Length <= 150
                && !a.Nombre.Any(char.IsControl)
            )
            .ToList();

        var candidatosIds = candidatos
            .Select(a => a.AlimentoId)
            .ToHashSet();

        if (obligatorios.Any(id =>
            !candidatosIds.Contains(id)))
        {
            return Error(
                "Uno o más alimentos obligatorios "
                + "no están disponibles o no son compatibles."
            );
        }

        if (permitidos is not null
            && permitidos.Any(id =>
                !candidatosIds.Contains(id)))
        {
            return Error(
                "Uno o más alimentos permitidos "
                + "no están disponibles o no son compatibles."
            );
        }

        if (candidatos.Count == 0)
        {
            return Error(
                "No hay alimentos compatibles para generar el plan."
            );
        }

        var obligatoriosSet = obligatorios.ToHashSet();

        // Los alimentos obligatorios tienen prioridad.

        var seleccionados = candidatos
            .Where(a =>
                obligatoriosSet.Contains(a.AlimentoId))
            .OrderBy(a => a.AlimentoId)
            .ToList();

        // Distribución determinista entre categorías.
        // Evita seleccionar únicamente los primeros alimentos
        // de una misma categoría.

        var restantes = candidatos
            .Where(a =>
                !obligatoriosSet.Contains(a.AlimentoId))
            .GroupBy(a => a.CategoriaId)
            .SelectMany(grupo =>
                grupo
                    .OrderBy(a => a.AlimentoId)
                    .Select((alimento, posicion) => new
                    {
                        Alimento = alimento,
                        Posicion = posicion
                    })
            )
            .OrderBy(x => x.Posicion)
            .ThenBy(x => x.Alimento.CategoriaId)
            .ThenBy(x => x.Alimento.AlimentoId)
            .Take(MaxAlimentos - seleccionados.Count)
            .Select(x => x.Alimento);

        seleccionados.AddRange(restantes);

        cancellationToken.ThrowIfCancellationRequested();

        var alimentosContexto = seleccionados
            .Select((alimento, indice) => alimento with
            {
                Referencia = $"A{indice + 1:D3}",

                Nombre = alimento.Nombre.Trim(),

                EsObligatorio = obligatoriosSet.Contains(
                    alimento.AlimentoId
                )
            })
            .ToList()
            .AsReadOnly();

        return new ResultadoContextoNutricionalIA(
            new ContextoNutricionalIA(alimentosContexto)
        );
    }

    private static bool IdsValidos(int[] ids)
    {
        return ids.Length <= MaxAlimentos
            && ids.All(id => id > 0)
            && ids.Distinct().Count() == ids.Length;
    }

    private static ResultadoContextoNutricionalIA Error(
        string mensaje
    )
    {
        return new ResultadoContextoNutricionalIA(
            null,
            mensaje
        );
    }
}