using System.Text.Json;
using NutriApp.Enums;
using NutriApp.Enums.Alimentos;

namespace NutriApi.Services.CatalogoInicial;

public sealed class CatalogoInicialProvider
{
    private readonly Lazy<CatalogoDatos> _catalogo;

    private static readonly JsonSerializerOptions OpcionesJson = new(JsonSerializerDefaults.Web);

    public CatalogoInicialProvider(IHostEnvironment environment)
    {
        _catalogo = new Lazy<CatalogoDatos>(() => CargarCatalogo(environment.ContentRootPath));
    }

    public CatalogoDatos Obtener()
    {
        return _catalogo.Value;
    }

    // ==========================================
    // CARGAR CATÁLOGO
    // ==========================================

    private static CatalogoDatos CargarCatalogo(string contentRoot)
    {
        var ruta = Path.Combine(contentRoot, "DatosIniciales", "CatalogoV1");

        var categorias = LeerJson<List<CategoriaInicial>>(Path.Combine(ruta, "categorias.json"));

        var alimentos = LeerJson<List<AlimentoInicial>>(Path.Combine(ruta, "alimentos.json"));

        var equivalencias = LeerJson<ArchivoEquivalencias>(
            Path.Combine(ruta, "equivalencias.json")
        );

        ValidarCategorias(categorias);

        ValidarAlimentos(alimentos, categorias);

        ValidarEquivalencias(equivalencias, alimentos);

        var grupos = equivalencias
            .Grupos.Select(g =>
                g with
                {
                    AlimentosCodigos = Array.AsReadOnly(g.AlimentosCodigos.ToArray()),
                }
            )
            .ToArray();

        return new CatalogoDatos(
            equivalencias.Version,
            Array.AsReadOnly(categorias.ToArray()),
            Array.AsReadOnly(alimentos.ToArray()),
            Array.AsReadOnly(grupos),
            equivalencias.ImportarAutomaticamente
        );
    }

    // ==========================================
    // LEER JSON
    // ==========================================

    private static T LeerJson<T>(string ruta)
        where T : class
    {
        if (!File.Exists(ruta))
        {
            throw new FileNotFoundException(
                "No se encontró un archivo del catálogo inicial.",
                ruta
            );
        }

        return JsonSerializer.Deserialize<T>(File.ReadAllText(ruta), OpcionesJson)
            ?? throw new InvalidOperationException(
                $"El archivo {Path.GetFileName(ruta)} está vacío."
            );
    }

    // ==========================================
    // VALIDAR CATEGORÍAS
    // ==========================================

    private static void ValidarCategorias(List<CategoriaInicial> categorias)
    {
        if (categorias.Count == 0)
        {
            throw new InvalidOperationException("El catálogo no contiene categorías.");
        }

        var codigos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var nombres = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var c in categorias)
        {
            if (
                c is null
                || string.IsNullOrWhiteSpace(c.Codigo)
                || string.IsNullOrWhiteSpace(c.Nombre)
                || c.Nombre.Length > 100
                || !codigos.Add(c.Codigo)
                || !nombres.Add(c.Nombre.Trim())
            )
            {
                throw new InvalidOperationException("Categoría inválida o duplicada.");
            }
        }
    }

    // ==========================================
    // VALIDAR ALIMENTOS
    // ==========================================

    private static void ValidarAlimentos(
        List<AlimentoInicial> alimentos,
        List<CategoriaInicial> categorias
    )
    {
        if (alimentos.Count == 0)
        {
            throw new InvalidOperationException("El catálogo no contiene alimentos.");
        }

        var categoriasValidas = categorias
            .Select(c => c.Codigo)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var codigos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var nombres = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var a in alimentos)
        {
            if (
                a is null
                || string.IsNullOrWhiteSpace(a.Codigo)
                || string.IsNullOrWhiteSpace(a.Nombre)
                || a.Nombre.Length > 150
                || !codigos.Add(a.Codigo)
                || !nombres.Add(a.Nombre.Trim())
                || !categoriasValidas.Contains(a.CategoriaCodigo)
                || a.CantidadBase <= 0m
                || !ValorValido(a.CantidadBase)
                || !ValorValido(a.Calorias)
                || !ValorValido(a.Proteinas)
                || !ValorValido(a.Carbohidratos)
                || !ValorValido(a.Grasas)
                || !Enum.TryParse<UnidadMedida>(a.UnidadBase, out var unidad)
                || !Enum.IsDefined(unidad)
            )
            {
                throw new InvalidOperationException($"Alimento inválido: {a?.Nombre}");
            }
        }
    }

    // ==========================================
    // VALIDAR PRECISIÓN DECIMAL
    // ==========================================

    private static bool ValorValido(decimal? valor)
    {
        return valor.HasValue
            && valor.Value >= 0m
            && valor.Value <= 99999999.99m
            && decimal.Round(valor.Value, 2) == valor.Value;
    }

    // ==========================================
    // VALIDAR EQUIVALENCIAS
    // ==========================================

    private static void ValidarEquivalencias(
        ArchivoEquivalencias archivo,
        List<AlimentoInicial> alimentos
    )
    {
        if (
            string.IsNullOrWhiteSpace(archivo.Version)
            || archivo.Version.Length > 40
            || archivo.Grupos is null
            || archivo.Grupos.Count == 0
        )
        {
            throw new InvalidOperationException("Archivo de equivalencias inválido.");
        }

        var alimentosPorCodigo = alimentos.ToDictionary(
            a => a.Codigo,
            StringComparer.OrdinalIgnoreCase
        );

        var codigos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var nombres = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var grupo in archivo.Grupos)
        {
            if (
                grupo is null
                || string.IsNullOrWhiteSpace(grupo.Codigo)
                || string.IsNullOrWhiteSpace(grupo.Nombre)
                || grupo.Nombre.Length > 150
                || !codigos.Add(grupo.Codigo)
                || !nombres.Add(grupo.Nombre.Trim())
                || grupo.AlimentosCodigos is null
                || grupo.AlimentosCodigos.Count < 2
                || !Enum.TryParse<CriterioEquivalencia>(grupo.Criterio, out var criterio)
                || !Enum.IsDefined(criterio)
            )
            {
                throw new InvalidOperationException($"Grupo inválido: {grupo?.Nombre}");
            }

            var miembros = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var codigo in grupo.AlimentosCodigos)
            {
                if (
                    string.IsNullOrWhiteSpace(codigo)
                    || !miembros.Add(codigo)
                    || !alimentosPorCodigo.TryGetValue(codigo, out var alimento)
                )
                {
                    throw new InvalidOperationException(
                        $"Referencia inválida en {grupo.Nombre}: {codigo}"
                    );
                }

                var nutriente = criterio switch
                {
                    CriterioEquivalencia.Calorias => alimento.Calorias,

                    CriterioEquivalencia.Proteinas => alimento.Proteinas,

                    CriterioEquivalencia.Carbohidratos => alimento.Carbohidratos,

                    CriterioEquivalencia.Grasas => alimento.Grasas,

                    _ => null,
                };

                if (!nutriente.HasValue || nutriente.Value <= 0m)
                {
                    throw new InvalidOperationException(
                        $"Criterio nutricional inválido: {alimento.Nombre}"
                    );
                }
            }
        }
    }

    // ==========================================
    // MODELOS DEL CATÁLOGO
    // ==========================================

    public sealed record CategoriaInicial(string Codigo, string Nombre);

    public sealed record AlimentoInicial(
        string Codigo,
        string Nombre,
        string CategoriaCodigo,
        decimal CantidadBase,
        string UnidadBase,
        decimal? Calorias,
        decimal? Proteinas,
        decimal? Carbohidratos,
        decimal? Grasas
    );

    public sealed record GrupoInicial(
        string Codigo,
        string Nombre,
        string Criterio,
        IReadOnlyList<string> AlimentosCodigos
    );

    public sealed record ArchivoEquivalencias(
        string Version,
        bool ImportarAutomaticamente,
        List<GrupoInicial> Grupos
    );

    public sealed record CatalogoDatos(
        string Version,
        IReadOnlyList<CategoriaInicial> Categorias,
        IReadOnlyList<AlimentoInicial> Alimentos,
        IReadOnlyList<GrupoInicial> Grupos,
        bool ImportarEquivalencias
    );
}
