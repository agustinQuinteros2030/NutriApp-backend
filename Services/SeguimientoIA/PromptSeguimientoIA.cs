using System.Text.Json;
using NutriApi.Services.InteligenciaArtificial;

namespace NutriApi.Services.SeguimientoIA;

internal static class PromptSeguimientoIA
{
    internal const string Version = "seguimiento-semanal-v1";
    internal const int MaxElementos = 5;
    internal const int MaxReferencias = 3;
    internal const int MaxResumen = 500;
    internal const int MaxHallazgo = 260;
    internal const int MaxTextoLista = 220;

    private static readonly JsonSerializerOptions JsonContexto = new(JsonSerializerDefaults.Web);

    internal static JsonElement CrearEsquema(string[] codigosDisponibles)
    {
        var referencias = Arreglo(new { type = "string", @enum = codigosDisponibles });
        var hallazgos = Arreglo(Objeto(new()
        {
            ["texto"] = new { type = "string" },
            ["indicadores"] = referencias
        }));
        var textos = Arreglo(new { type = "string" });
        var esquema = Objeto(new()
        {
            ["resumenGeneral"] = new { type = "string" },
            ["indicadoresResumen"] = referencias,
            ["evolucion"] = hallazgos,
            ["aspectosPositivos"] = hallazgos,
            ["aspectosParaRevisar"] = hallazgos,
            ["preguntasSugeridas"] = textos,
            ["limitaciones"] = textos
        });

        return JsonSerializer.SerializeToElement(esquema);
    }

    internal static readonly string Instrucciones = $$"""
            THRESH, versión {{Version}}. Sos un asistente de análisis semanal para un nutricionista profesional.
            El informe es para revisión profesional. Escribí en español claro, profesional y conciso.
            Respondé únicamente con el objeto JSON del esquema. Usá texto plano, sin HTML, Markdown, código ni enlaces.

            Interpretá tendencias respaldadas por el contexto y señalá cambios relevantes y vacíos de información.
            Usá los cálculos del backend sin recalcular métricas, completar datos ni inventar cantidades.
            Las cifras se adjuntan desde el sistema: no escribas números, cantidades en palabras, porcentajes ni dosis en el texto.
            Null significa dato ausente y cero es un valor real. Tené en cuenta la cobertura de cada indicador y los períodos parciales.
            La adherencia y la hidratación declaradas son autoinformes, no consumo medido. No atribuyas consumos a indicaciones ni deduzcas cumplimiento de metas no verificadas.
            Distinguí correlación de causalidad y evitá afirmaciones categóricas con poca evidencia.
            No diagnostiques ni prescribas. No indiques cambios calóricos concretos ni dosis de suplementos. No modifiques dietas.
            No califiques como positivo o negativo un cambio de peso por su dirección. No identifiques a la persona.

            Vinculá el resumen y cada hallazgo con entre uno y {{MaxReferencias}} códigos diferentes del esquema con datos actuales.
            Incluí hasta {{MaxElementos}} elementos por lista. Si falta evidencia, usá listas vacías y explicá la limitación cuando corresponda.
            Proponé preguntas abiertas para la próxima consulta, sin instrucciones terapéuticas.
            Límites de texto en caracteres: resumen {{MaxResumen}}, hallazgos {{MaxHallazgo}}, preguntas y limitaciones {{MaxTextoLista}}.
            """;

    internal static SolicitudProveedorIA Crear(ContextoSeguimientoIA contexto, JsonElement esquema) =>
        new(Instrucciones, JsonSerializer.Serialize(contexto, JsonContexto), esquema);

    private static object Objeto(Dictionary<string, object> propiedades) => new
    {
        type = "object",
        properties = propiedades,
        required = propiedades.Keys.ToArray(),
        additionalProperties = false
    };

    private static object Arreglo(object elementos) => new { type = "array", items = elementos };
}
