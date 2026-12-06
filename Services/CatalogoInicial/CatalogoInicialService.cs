using System.Data;
using Microsoft.EntityFrameworkCore;
using NutriApp.Data;
using NutriApp.Enums;
using NutriApp.Enums.Alimentos;
using NutriApp.Models.Alimentos;
using NutriApp.Models.Catalogo;

namespace NutriApi.Services.CatalogoInicial;

public sealed class CatalogoInicialService : ICatalogoInicialService
{
    private readonly NutriAppDbContext _context;

    private readonly CatalogoInicialProvider _provider;

    private const int EspacioBloqueosCatalogo = 603214;

    public CatalogoInicialService(NutriAppDbContext context, CatalogoInicialProvider provider)
    {
        _context = context;
        _provider = provider;
    }

    // ==========================================
    // INICIALIZAR CATÁLOGO
    // ==========================================

    public async Task<ResultadoCargaCatalogo> InicializarAsync(
        int nutricionistaId,
        CancellationToken cancellationToken = default
    )
    {
        if (nutricionistaId <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(nutricionistaId));
        }

        // ======================================
        // VERIFICACIÓN RÁPIDA
        // ======================================

        var estadoActual = await _context
            .Nutricionistas.AsNoTracking()
            .Where(n => n.Id == nutricionistaId)
            .Select(n => new
            {
                VersionRegistrada = _context
                    .Set<CatalogoInicializacion>()
                    .Where(c => c.NutricionistaId == n.Id)
                    .Select(c => c.VersionCatalogo)
                    .FirstOrDefault(),

                TieneCatalogo =
                    _context.CategoriasAlimentos.Any(c => c.NutricionistaId == n.Id)
                    || _context.Alimentos.Any(a => a.NutricionistaId == n.Id)
                    || _context.GruposEquivalencias.Any(g => g.NutricionistaId == n.Id),
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (estadoActual is null)
        {
            throw new InvalidOperationException("Nutricionista no encontrado.");
        }

        if (estadoActual.VersionRegistrada is not null)
        {
            return new ResultadoCargaCatalogo(
                EstadoCargaCatalogo.YaInicializado,
                estadoActual.VersionRegistrada,
                0,
                0
            );
        }

        // ======================================
        // OBTENER CATÁLOGO MAESTRO
        // ======================================

        var catalogo = _provider.Obtener();

        // ======================================
        // CONSERVAR CATÁLOGO EXISTENTE
        // ======================================

        if (estadoActual.TieneCatalogo)
        {
            return new ResultadoCargaCatalogo(
                EstadoCargaCatalogo.CatalogoExistente,
                catalogo.Version,
                0,
                0
            );
        }

        // ======================================
        // ESTRATEGIA DE EJECUCIÓN
        // ======================================

        var estrategia = _context.Database.CreateExecutionStrategy();

        return await estrategia.ExecuteAsync(async () =>
        {
            _context.ChangeTracker.Clear();

            await using var transaccion = await _context.Database.BeginTransactionAsync(
                IsolationLevel.ReadCommitted,
                cancellationToken
            );

            // ==================================
            // BLOQUEO POR NUTRICIONISTA
            // ==================================

            await _context.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT pg_advisory_xact_lock({EspacioBloqueosCatalogo}, {nutricionistaId})",
                cancellationToken
            );

            // ==================================
            // REVALIDAR INICIALIZACIÓN
            // ==================================

            var versionRegistrada = await ObtenerVersionAsync(nutricionistaId, cancellationToken);

            if (versionRegistrada is not null)
            {
                return new ResultadoCargaCatalogo(
                    EstadoCargaCatalogo.YaInicializado,
                    versionRegistrada,
                    0,
                    0
                );
            }

            // ==================================
            // VERIFICAR NUTRICIONISTA
            // ==================================

            var existeNutricionista = await _context
                .Nutricionistas.AsNoTracking()
                .AnyAsync(n => n.Id == nutricionistaId, cancellationToken);

            if (!existeNutricionista)
            {
                throw new InvalidOperationException("Nutricionista no encontrado.");
            }

            // ==================================
            // NO SOBRESCRIBIR CATÁLOGOS
            // ==================================

            var hayDatos = await TieneCatalogoAsync(nutricionistaId, cancellationToken);

            if (hayDatos)
            {
                return new ResultadoCargaCatalogo(
                    EstadoCargaCatalogo.CatalogoExistente,
                    catalogo.Version,
                    0,
                    0
                );
            }

            var ahora = DateTime.UtcNow;

            // ==================================
            // CREAR CATEGORÍAS
            // ==================================

            var categorias = catalogo.Categorias.ToDictionary(
                c => c.Codigo,
                c => new CategoriaAlimento
                {
                    NutricionistaId = nutricionistaId,

                    Nombre = c.Nombre.Trim(),

                    Activa = true,

                    FechaCreacion = ahora,
                },
                StringComparer.OrdinalIgnoreCase
            );

            _context.CategoriasAlimentos.AddRange(categorias.Values);

            // ==================================
            // CREAR ALIMENTOS
            // ==================================

            var alimentos = catalogo.Alimentos.ToDictionary(
                a => a.Codigo,
                a => new Alimento
                {
                    NutricionistaId = nutricionistaId,

                    Categoria = categorias[a.CategoriaCodigo],

                    Nombre = a.Nombre.Trim(),

                    CantidadBase = a.CantidadBase,

                    UnidadBase = Enum.Parse<UnidadMedida>(a.UnidadBase),

                    Calorias = a.Calorias,

                    Proteinas = a.Proteinas,

                    Carbohidratos = a.Carbohidratos,

                    Grasas = a.Grasas,

                    Activo = true,

                    FechaCreacion = ahora,
                },
                StringComparer.OrdinalIgnoreCase
            );

            _context.Alimentos.AddRange(alimentos.Values);

            // ==================================
            // CREAR GRUPOS Y EQUIVALENCIAS
            // ==================================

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

                        FechaCreacion = ahora,
                    };

                    foreach (var codigoAlimento in grupoDatos.AlimentosCodigos)
                    {
                        grupo.Equivalencias.Add(
                            new EquivalenciaAlimento
                            {
                                Alimento = alimentos[codigoAlimento],

                                Activa = true,
                            }
                        );
                    }

                    _context.GruposEquivalencias.Add(grupo);
                }
            }

            // ==================================
            // REGISTRAR INICIALIZACIÓN
            // ==================================

            _context
                .Set<CatalogoInicializacion>()
                .Add(
                    new CatalogoInicializacion
                    {
                        NutricionistaId = nutricionistaId,

                        VersionCatalogo = catalogo.Version,

                        FechaInicializacion = ahora,
                    }
                );

            // ==================================
            // PERSISTENCIA
            // ==================================

            await _context.SaveChangesAsync(cancellationToken);

            await transaccion.CommitAsync(cancellationToken);

            return new ResultadoCargaCatalogo(
                EstadoCargaCatalogo.Importado,
                catalogo.Version,
                categorias.Count,
                alimentos.Count
            );
        });
    }

    // ==========================================
    // CONSULTAR INICIALIZACIÓN
    // ==========================================

    private Task<string?> ObtenerVersionAsync(
        int nutricionistaId,
        CancellationToken cancellationToken
    )
    {
        return _context
            .Set<CatalogoInicializacion>()
            .AsNoTracking()
            .Where(c => c.NutricionistaId == nutricionistaId)
            .Select(c => c.VersionCatalogo)
            .SingleOrDefaultAsync(cancellationToken);
    }

    // ==========================================
    // VERIFICAR CATÁLOGO EXISTENTE
    // ==========================================

    private async Task<bool> TieneCatalogoAsync(
        int nutricionistaId,
        CancellationToken cancellationToken
    )
    {
        return await _context
                .CategoriasAlimentos.AsNoTracking()
                .AnyAsync(c => c.NutricionistaId == nutricionistaId, cancellationToken)
            || await _context
                .Alimentos.AsNoTracking()
                .AnyAsync(a => a.NutricionistaId == nutricionistaId, cancellationToken)
            || await _context
                .GruposEquivalencias.AsNoTracking()
                .AnyAsync(g => g.NutricionistaId == nutricionistaId, cancellationToken);
    }
}
