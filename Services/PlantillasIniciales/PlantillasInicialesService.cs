using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NutriApi.DTOs.PlantillasDietas;
using NutriApi.Services.CatalogoInicial;
using NutriApp.Data;
using NutriApp.Enums;
using NutriApp.Models.Alimentos;
using NutriApp.Models.PlantillasDietas;

namespace NutriApi.Services.PlantillasIniciales;

public sealed class PlantillasInicialesService
    : IPlantillasInicialesService
{
    private readonly NutriAppDbContext _context;

    private readonly PlantillasInicialesProvider _provider;

    private readonly CatalogoInicialProvider _catalogoProvider;

    private const int EspacioBloqueosCatalogo = 603214;

    private static readonly JsonSerializerOptions JsonOptions =
        new(JsonSerializerDefaults.Web);

    public PlantillasInicialesService(
        NutriAppDbContext context,
        PlantillasInicialesProvider provider,
        CatalogoInicialProvider catalogoProvider
    )
    {
        _context = context;
        _provider = provider;
        _catalogoProvider = catalogoProvider;
    }

    // ==========================================
    // INICIALIZAR PLANTILLAS
    // ==========================================

    public async Task<ResultadoCargaPlantillas> InicializarAsync(
        int nutricionistaId,
        CancellationToken cancellationToken = default
    )
    {
        if (nutricionistaId <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(nutricionistaId)
            );
        }

        var versionRegistrada = await ObtenerVersionAsync(
            nutricionistaId,
            cancellationToken
        );

        if (versionRegistrada is not null)
        {
            return new ResultadoCargaPlantillas(
                EstadoCargaPlantillas.YaInicializadas,
                versionRegistrada,
                0
            );
        }

        var estrategia =
            _context.Database.CreateExecutionStrategy();

        return await estrategia.ExecuteAsync(
            async token =>
            {
                _context.ChangeTracker.Clear();

                await using var transaccion = _context.Database.IsRelational()
                    ? await _context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token)
                    : null;
                if (transaccion is not null)
                {
                    await _context.Database.ExecuteSqlInterpolatedAsync(
                        $"SELECT pg_advisory_xact_lock({EspacioBloqueosCatalogo}, {nutricionistaId})",
                        token
                    );
                }

                var versionActual = await ObtenerVersionAsync(
                    nutricionistaId,
                    token
                );

                if (versionActual is not null)
                {
                    return new ResultadoCargaPlantillas(
                        EstadoCargaPlantillas.YaInicializadas,
                        versionActual,
                        0
                    );
                }

                var existeNutricionista = await _context
                    .Nutricionistas.AsNoTracking()
                    .AnyAsync(
                        n => n.Id == nutricionistaId,
                        token
                    );

                if (!existeNutricionista)
                {
                    return new ResultadoCargaPlantillas(
                        EstadoCargaPlantillas.NutricionistaNoEncontrado,
                        PlantillasInicialesProvider.Version,
                        0,
                        "Nutricionista no encontrado."
                    );
                }

                var plantillas = _provider.Obtener();

                var alimentosResueltos =
                    await ResolverAlimentosAsync(
                        nutricionistaId,
                        plantillas,
                        token
                    );

                if (alimentosResueltos is null)
                {
                    return new ResultadoCargaPlantillas(
                        EstadoCargaPlantillas.CatalogoNoCompatible,
                        PlantillasInicialesProvider.Version,
                        0,
                        "El catálogo no contiene todos los alimentos compatibles con las plantillas iniciales."
                    );
                }

                var ahora = DateTime.UtcNow;

                var entidades = plantillas.Select(plantilla =>
                {
                    var contenido = MapearContenido(
                        plantilla.Contenido,
                        alimentosResueltos
                    );

                    return new PlantillaDieta
                    {
                        NutricionistaId = nutricionistaId,

                        Nombre = plantilla.Nombre.Trim(),

                        Descripcion = plantilla.Descripcion?.Trim(),

                        ContenidoJson = JsonSerializer.Serialize(
                            contenido,
                            JsonOptions
                        ),

                        FechaCreacion = ahora,

                        FechaActualizacion = null
                    };
                }).ToList();

                _context.PlantillasDietas.AddRange(entidades);

                _context.PlantillasDietasInicializadas.Add(
                    new PlantillasDietaInicializacion
                    {
                        NutricionistaId = nutricionistaId,

                        VersionPlantillas =
                            PlantillasInicialesProvider.Version,

                        FechaInicializacion = ahora
                    }
                );

                await _context.SaveChangesAsync(token);

                if (transaccion is not null)
                {
                    await transaccion.CommitAsync(token);
                }

                return new ResultadoCargaPlantillas(
                    EstadoCargaPlantillas.Importadas,
                    PlantillasInicialesProvider.Version,
                    entidades.Count
                );
            },
            cancellationToken
        );
    }

    // ==========================================
    // CONSULTAR INICIALIZACIÓN
    // ==========================================

    private Task<string?> ObtenerVersionAsync(
        int nutricionistaId,
        CancellationToken cancellationToken
    )
    {
        return _context.PlantillasDietasInicializadas
            .AsNoTracking()
            .Where(p => p.NutricionistaId == nutricionistaId)
            .Select(p => p.VersionPlantillas)
            .SingleOrDefaultAsync(cancellationToken);
    }

    // ==========================================
    // RESOLVER ALIMENTOS
    // ==========================================

    private async Task<Dictionary<string, Alimento>?>
        ResolverAlimentosAsync(
            int nutricionistaId,
            IReadOnlyList<PlantillaInicialDto> plantillas,
            CancellationToken cancellationToken
        )
    {
        var catalogoMaestro = _catalogoProvider.Obtener();

        var alimentosMaestros = catalogoMaestro.Alimentos
            .ToDictionary(
                a => a.Codigo,
                StringComparer.OrdinalIgnoreCase
            );

        var codigosNecesarios = plantillas
            .SelectMany(p => p.Contenido.Comidas)
            .SelectMany(c => c.Secciones)
            .SelectMany(s => s.Opciones)
            .SelectMany(o => o.Items)
            .Select(i => i.AlimentoCodigo)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var alimentosPropios = await _context.Alimentos
            .AsNoTracking()
            .Where(a =>
                a.NutricionistaId == nutricionistaId
                && a.Activo
            )
            .ToListAsync(cancellationToken);

        var alimentosPorNombre = alimentosPropios
            .ToLookup(
                a => a.Nombre.Trim(),
                StringComparer.OrdinalIgnoreCase
            );

        var resultado = new Dictionary<string, Alimento>(
            StringComparer.OrdinalIgnoreCase
        );

        foreach (var codigo in codigosNecesarios)
        {
            if (!alimentosMaestros.TryGetValue(
                codigo,
                out var maestro
            ))
            {
                return null;
            }

            var candidatos = alimentosPorNombre[
                maestro.Nombre.Trim()
            ].ToList();

            if (candidatos.Count != 1)
            {
                return null;
            }

            var alimento = candidatos[0];

            if (!Enum.TryParse<UnidadMedida>(
                maestro.UnidadBase,
                out var unidad
            ))
            {
                return null;
            }

            if (alimento.UnidadBase != unidad
                || alimento.CantidadBase != maestro.CantidadBase
                || alimento.Calorias != maestro.Calorias
                || alimento.Proteinas != maestro.Proteinas
                || alimento.Carbohidratos != maestro.Carbohidratos
                || alimento.Grasas != maestro.Grasas)
            {
                return null;
            }

            resultado.Add(codigo, alimento);
        }

        return resultado;
    }

    // ==========================================
    // CONVERTIR CONTENIDO
    // ==========================================

    private static PlantillaDietaContenidoDto MapearContenido(
        PlantillaInicialContenidoDto contenido,
        IReadOnlyDictionary<string, Alimento> alimentos
    )
    {
        return new PlantillaDietaContenidoDto
        {
            ObjetivoCalorias = contenido.ObjetivoCalorias,

            ObservacionesGenerales =
                contenido.ObservacionesGenerales,

            Comidas = contenido.Comidas
                .OrderBy(c => c.Orden)
                .Select(c => new PlantillaComidaDto
                {
                    Nombre = c.Nombre,

                    Tipo = c.Tipo,

                    Orden = c.Orden,

                    ObjetivoCalorias = c.ObjetivoCalorias,

                    Secciones = c.Secciones
                        .OrderBy(s => s.Orden)
                        .Select(s => new PlantillaSeccionDto
                        {
                            Nombre = s.Nombre,

                            Tipo = s.Tipo,

                            Orden = s.Orden,

                            Opciones = s.Opciones
                                .OrderBy(o => o.Orden)
                                .Select(o => new PlantillaOpcionDto
                                {
                                    Nombre = o.Nombre,

                                    Orden = o.Orden,

                                    EsPredeterminada =
                                        o.EsPredeterminada,

                                    Items = o.Items
                                        .OrderBy(i => i.Orden)
                                        .Select(i =>
                                            new PlantillaItemDto
                                            {
                                                AlimentoId =
                                                    alimentos[
                                                        i.AlimentoCodigo
                                                    ].Id,

                                                Cantidad = i.Cantidad,

                                                UnidadMedida =
                                                    i.UnidadMedida,

                                                Orden = i.Orden,

                                                Alternativas = new()
                                            })
                                        .ToList()
                                })
                                .ToList()
                        })
                        .ToList()
                })
                .ToList()
        };
    }
}
