using Microsoft.EntityFrameworkCore;
using NutriApi.Utilidades;
using NutriApp.Data;
using NutriApp.Enums;
using NutriApp.Enums.Alimentos;
using NutriApp.Models.Alimentos;
using NutriApp.Models.Catalogo;

namespace NutriApi.Services.CatalogoInicial;

public sealed class CatalogoInicialService(NutriAppDbContext context, CatalogoInicialProvider provider)
    : ICatalogoInicialService
{
    public async Task<ResultadoCargaCatalogo> InicializarAsync(
        int nutricionistaId,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(nutricionistaId);

        try
        {
            return await ImportarAsync(nutricionistaId, cancellationToken);
        }
        catch (DbUpdateException error) when (UnicidadNombreCatalogo.EsDuplicado(error))
        {
            // La transacción ya se revirtió. Comprobar si se adelantó un alta manual.
            context.ChangeTracker.Clear();
            if (!await TieneCatalogoAsync(nutricionistaId, cancellationToken))
                throw;

            return new ResultadoCargaCatalogo(EstadoCargaCatalogo.CatalogoExistente, provider.Obtener().Version, 0, 0);
        }
    }

    private Task<ResultadoCargaCatalogo> ImportarAsync(int nutricionistaId, CancellationToken cancellationToken)
    {
        return ConcurrenciaCatalogo.EjecutarAsync(context, nutricionistaId, async token =>
        {
            var existe = await context.Nutricionistas.AnyAsync(n => n.Id == nutricionistaId, token);
            if (!existe)
            {
                throw new InvalidOperationException("Nutricionista no encontrado.");
            }

            var gruposNutricionales = await AsegurarGruposNutricionalesAsync(nutricionistaId, token);
            var versionRegistrada = await context.CatalogosInicializados.AsNoTracking()
                .Where(c => c.NutricionistaId == nutricionistaId)
                .Select(c => c.VersionCatalogo)
                .SingleOrDefaultAsync(token);

            if (versionRegistrada is not null)
            {
                await GuardarGruposPendientesAsync(token);
                return new ResultadoCargaCatalogo(EstadoCargaCatalogo.YaInicializado, versionRegistrada, 0, 0);
            }

            var catalogo = provider.Obtener();
            if (await TieneCatalogoAsync(nutricionistaId, token))
            {
                await GuardarGruposPendientesAsync(token);
                return new ResultadoCargaCatalogo(EstadoCargaCatalogo.CatalogoExistente, catalogo.Version, 0, 0);
            }

            var ahora = DateTime.UtcNow;
            var categorias = catalogo.Categorias.ToDictionary(
                c => c.Codigo,
                c => new CategoriaAlimento
                {
                    NutricionistaId = nutricionistaId,
                    Nombre = c.Nombre.Trim(),
                    Activa = true,
                    FechaCreacion = ahora
                },
                StringComparer.OrdinalIgnoreCase
            );
            context.CategoriasAlimentos.AddRange(categorias.Values);

            var alimentos = catalogo.Alimentos.ToDictionary(
                a => a.Codigo,
                a => new Alimento
                {
                    NutricionistaId = nutricionistaId,
                    Categoria = categorias[a.CategoriaCodigo],
                    GrupoNutricional = ObtenerGrupoInicial(a, gruposNutricionales),
                    Nombre = a.Nombre.Trim(),
                    CantidadBase = a.CantidadBase,
                    UnidadBase = Enum.Parse<UnidadMedida>(a.UnidadBase),
                    Calorias = a.Calorias,
                    Proteinas = a.Proteinas,
                    Carbohidratos = a.Carbohidratos,
                    Grasas = a.Grasas,
                    Activo = true,
                    FechaCreacion = ahora
                },
                StringComparer.OrdinalIgnoreCase
            );
            context.Alimentos.AddRange(alimentos.Values);

            if (catalogo.ImportarEquivalencias)
            {
                foreach (var grupoDatos in catalogo.Grupos)
                {
                    var grupo = new GrupoEquivalencia
                    {
                        NutricionistaId = nutricionistaId,
                        Nombre = grupoDatos.Nombre.Trim(),
                        Descripcion = "Grupo del catálogo nutricional inicial.",
                        Criterio = Enum.Parse<CriterioEquivalencia>(grupoDatos.Criterio),
                        Activo = true,
                        FechaCreacion = ahora
                    };

                    foreach (var codigoAlimento in grupoDatos.AlimentosCodigos)
                    {
                        grupo.Equivalencias.Add(new EquivalenciaAlimento
                        {
                            Alimento = alimentos[codigoAlimento],
                            Activa = true
                        });
                    }

                    context.GruposEquivalencias.Add(grupo);
                }
            }

            context.CatalogosInicializados.Add(new CatalogoInicializacion
            {
                NutricionistaId = nutricionistaId,
                VersionCatalogo = catalogo.Version,
                FechaInicializacion = ahora
            });

            await context.SaveChangesAsync(token);
            return new ResultadoCargaCatalogo(EstadoCargaCatalogo.Importado, catalogo.Version, categorias.Count, alimentos.Count);
        }, cancellationToken);
    }

    private async Task<Dictionary<string, GrupoNutricional>> AsegurarGruposNutricionalesAsync(
        int nutricionistaId, CancellationToken cancellationToken
    )
    {
        var grupos = await context.GruposNutricionales
            .Where(g => g.NutricionistaId == nutricionistaId)
            .ToListAsync(cancellationToken);
        var porCodigo = grupos.Where(g => g.CodigoInicial is not null).ToDictionary(g => g.CodigoInicial!);
        var porNombre = grupos.ToDictionary(g => g.NombreNormalizado);

        foreach (var (codigo, nombre) in GruposNutricionalesIniciales.Definiciones)
        {
            if (porCodigo.ContainsKey(codigo))
            {
                continue;
            }

            var nombreCandidato = nombre;
            var sufijo = 1;
            while (porNombre.TryGetValue(nombreCandidato.ToUpperInvariant(), out var existente)
                && existente.CodigoInicial is not null)
            {
                nombreCandidato = $"{nombre} ({++sufijo})";
            }

            var normalizado = nombreCandidato.ToUpperInvariant();
            if (!porNombre.TryGetValue(normalizado, out var grupo))
            {
                grupo = new GrupoNutricional
                {
                    NutricionistaId = nutricionistaId,
                    Nombre = nombreCandidato,
                    NombreNormalizado = normalizado
                };
                context.GruposNutricionales.Add(grupo);
                porNombre.Add(normalizado, grupo);
            }

            grupo.CodigoInicial = codigo;
            porCodigo.Add(codigo, grupo);
        }

        return porCodigo;
    }

    private static GrupoNutricional? ObtenerGrupoInicial(
        CatalogoInicialProvider.AlimentoInicial alimento,
        IReadOnlyDictionary<string, GrupoNutricional> gruposNutricionales
    )
    {
        var codigo = GruposNutricionalesIniciales.Clasificar(alimento);
        return codigo is not null && gruposNutricionales.TryGetValue(codigo, out var grupo) && grupo.Activo
            ? grupo
            : null;
    }

    private async Task GuardarGruposPendientesAsync(CancellationToken cancellationToken)
    {
        if (context.ChangeTracker.HasChanges())
        {
            await context.SaveChangesAsync(cancellationToken);
        }
    }

    private async Task<bool> TieneCatalogoAsync(int nutricionistaId, CancellationToken cancellationToken) =>
        await context.CategoriasAlimentos.AnyAsync(c => c.NutricionistaId == nutricionistaId, cancellationToken)
        || await context.Alimentos.AnyAsync(a => a.NutricionistaId == nutricionistaId, cancellationToken)
        || await context.GruposEquivalencias.AnyAsync(g => g.NutricionistaId == nutricionistaId, cancellationToken);
}
