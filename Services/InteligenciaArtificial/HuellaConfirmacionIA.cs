using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using NutriApi.DTOs.Dietas;

namespace NutriApi.Services.InteligenciaArtificial;

public static class HuellaConfirmacionIA
{
    // ==========================================
    // HUELLA DE LA PROPUESTA
    // ==========================================

    public static string CalcularPropuesta(
        CrearDietaDesdeContenidoDto dieta
    )
    {
        ArgumentNullException.ThrowIfNull(dieta);

        return CalcularHash(
            new
            {
                version = 1,

                dieta
            }
        );
    }

    // ==========================================
    // OBTENER ALIMENTOS UTILIZADOS
    // ==========================================

    public static int[] ObtenerAlimentosIds(
        CrearDietaDesdeContenidoDto dieta
    )
    {
        if (dieta.Contenido is null)
        {
            return [];
        }

        return dieta.Contenido.Comidas
            .SelectMany(c => c.Secciones)
            .SelectMany(s => s.Opciones)
            .SelectMany(o => o.Items)
            .Select(i => i.AlimentoId)
            .Distinct()
            .OrderBy(id => id)
            .ToArray();
    }

    // ==========================================
    // HUELLA DEL CATALOGO
    // ==========================================

    public static string? CalcularCatalogo(
        CrearDietaDesdeContenidoDto dieta,

        ContextoNutricionalIA contexto
    )
    {
        var alimentosIds =
            ObtenerAlimentosIds(dieta);

        if (alimentosIds.Length == 0)
        {
            return null;
        }

        var ids = alimentosIds.ToHashSet();

        var alimentos = contexto.Alimentos
            .Where(a => ids.Contains(a.AlimentoId))
            .OrderBy(a => a.AlimentoId)
            .Select(a => new
            {
                a.AlimentoId,

                a.CategoriaId,

                a.Nombre,

                a.CantidadBase,

                UnidadBase = (int)a.UnidadBase,

                a.Calorias,

                a.Proteinas,

                a.Carbohidratos,

                a.Grasas
            })
            .ToArray();

        if (alimentos.Length != alimentosIds.Length)
        {
            return null;
        }

        return CalcularHash(
            new
            {
                version = 1,

                alimentos
            }
        );
    }

    // ==========================================
    // VALIDAR FORMATO
    // ==========================================

    public static bool EsValida(string? hash)
    {
        return hash is { Length: 64 }

            && hash.All(Uri.IsHexDigit);
    }

    // ==========================================
    // HASH SHA-256
    // ==========================================

    internal static string CalcularHash<T>(
        T contenido
    )
    {
        var elemento =
            JsonSerializer.SerializeToElement(
                contenido
            );

        using var memoria =
            new MemoryStream();

        using (var writer =
            new Utf8JsonWriter(memoria))
        {
            EscribirNormalizado(
                writer,

                elemento
            );

            writer.Flush();
        }

        var hash = SHA256.HashData(
            memoria.ToArray()
        );

        return Convert.ToHexString(hash);
    }

    // ==========================================
    // NORMALIZACION DEL JSON
    // ==========================================

    private static void EscribirNormalizado(
        Utf8JsonWriter writer,

        JsonElement elemento
    )
    {
        switch (elemento.ValueKind)
        {
            case JsonValueKind.Object:

                writer.WriteStartObject();

                foreach (var propiedad in elemento
                    .EnumerateObject()
                    .OrderBy(
                        p => p.Name,

                        StringComparer.Ordinal
                    ))
                {
                    writer.WritePropertyName(
                        propiedad.Name
                    );

                    EscribirNormalizado(
                        writer,

                        propiedad.Value
                    );
                }

                writer.WriteEndObject();

                break;

            case JsonValueKind.Array:

                writer.WriteStartArray();

                foreach (var item in
                    elemento.EnumerateArray())
                {
                    EscribirNormalizado(
                        writer,

                        item
                    );
                }

                writer.WriteEndArray();

                break;

            case JsonValueKind.Number:

                if (!elemento.TryGetDecimal(
                    out var numero))
                {
                    throw new InvalidOperationException(
                        "El valor numérico no es compatible."
                    );
                }

                var normalizado = numero == 0m

                    ? "0"

                    : numero.ToString(
                        "G29",

                        CultureInfo.InvariantCulture
                    );

                writer.WriteRawValue(
                    normalizado
                );

                break;

            default:

                elemento.WriteTo(writer);

                break;
        }
    }
}
