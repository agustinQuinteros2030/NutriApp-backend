using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using NutriApi.DTOs.SeguimientoSemanal;

namespace NutriApi.Services.SeguimientoIA;

internal sealed record NarrativaSeguimientoIA(
    string ResumenGeneral,
    IReadOnlyList<string> IndicadoresResumen,
    IReadOnlyList<HallazgoSeguimientoIADto> Evolucion,
    IReadOnlyList<HallazgoSeguimientoIADto> AspectosPositivos,
    IReadOnlyList<HallazgoSeguimientoIADto> AspectosParaRevisar,
    IReadOnlyList<string> PreguntasSugeridas,
    IReadOnlyList<string> Limitaciones
);

internal static partial class ValidadorInformeSeguimientoIA
{
    private static readonly JsonSerializerOptions OpcionesJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        AllowDuplicateProperties = false,
        MaxDepth = 8
    };

    internal static NarrativaSeguimientoIA? Leer(string? json, int maxBytes, IReadOnlySet<string> indicadoresDisponibles)
    {
        if (string.IsNullOrWhiteSpace(json) || Encoding.UTF8.GetByteCount(json) > maxBytes)
        {
            return null;
        }

        NarrativaSeguimientoIA? informe;
        try
        {
            informe = JsonSerializer.Deserialize<NarrativaSeguimientoIA>(json, OpcionesJson);
        }
        catch (JsonException)
        {
            return null;
        }

        return informe is not null
            && TextoValido(informe.ResumenGeneral, PromptSeguimientoIA.MaxResumen)
            && ReferenciasValidas(informe.IndicadoresResumen, indicadoresDisponibles)
            && HallazgosValidos(informe.Evolucion, indicadoresDisponibles)
            && HallazgosValidos(informe.AspectosPositivos, indicadoresDisponibles)
            && HallazgosValidos(informe.AspectosParaRevisar, indicadoresDisponibles)
            && TextosValidos(informe.PreguntasSugeridas)
            && TextosValidos(informe.Limitaciones)
            ? informe : null;
    }

    private static bool HallazgosValidos(IReadOnlyList<HallazgoSeguimientoIADto>? hallazgos, IReadOnlySet<string> permitidas) =>
        hallazgos is { Count: <= PromptSeguimientoIA.MaxElementos } && hallazgos.All(h => h is not null
            && TextoValido(h.Texto, PromptSeguimientoIA.MaxHallazgo) && ReferenciasValidas(h.Indicadores, permitidas));

    private static bool ReferenciasValidas(IReadOnlyList<string>? referencias, IReadOnlySet<string> permitidas) =>
        referencias is { Count: >= 1 and <= PromptSeguimientoIA.MaxReferencias }
        && referencias.All(r => r is not null && permitidas.Contains(r))
        && referencias.Distinct(StringComparer.Ordinal).Count() == referencias.Count;

    private static bool TextosValidos(IReadOnlyList<string>? textos) =>
        textos is { Count: <= PromptSeguimientoIA.MaxElementos } && textos.All(t => TextoValido(t, PromptSeguimientoIA.MaxTextoLista));

    private static bool TextoValido(string? texto, int maxCaracteres)
    {
        if (string.IsNullOrWhiteSpace(texto) || texto.Length > maxCaracteres)
        {
            return false;
        }

        var normalizado = WebUtility.HtmlDecode(texto).Normalize(NormalizationForm.FormKC);
        if (normalizado != WebUtility.HtmlDecode(normalizado) || MarcadoOEnlace().IsMatch(normalizado)
            || CantidadEnPalabras().IsMatch(normalizado))
        {
            return false;
        }

        foreach (var caracter in normalizado.EnumerateRunes())
        {
            if (Rune.IsNumber(caracter) || Rune.GetUnicodeCategory(caracter) is UnicodeCategory.Control or UnicodeCategory.Format)
            {
                return false;
            }
        }

        return true;
    }

    [GeneratedRegex("[<>`\\[\\]{}%]|https?\\s*:|\\b(?:javascript|vbscript|data|file)\\s*:|\\bwww\\.",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex MarcadoOEnlace();

    [GeneratedRegex(@"\b(?:cero|dos|tres|cuatro|cinco|seis|siete|ocho|nueve|diez|once|doce|trece|catorce|quince|dieci\p{L}+|veinte|veinti\p{L}+|treinta|cuarenta|cincuenta|sesenta|setenta|ochenta|noventa|cien(?:to[s]?)?|\p{L}+cientos|mil(?:es)?|mill[oó]n(?:es)?|mitad|doble|triple|par\s+de|por\s+ciento|kilos?|kilogramos?|kilocalor[ií]as?|miligramos?)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex CantidadEnPalabras();
}
