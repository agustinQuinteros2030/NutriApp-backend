using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.Options;
using NutriApi.Controllers;

namespace NutriApi.Configuracion;

internal sealed class NormalizarErroresApi(IOptions<JsonOptions> opciones, IModelMetadataProvider metadatos) : IAlwaysRunResultFilter
{
    public void OnResultExecuting(ResultExecutingContext context)
    {
        if (context.Controller is RegistrosDiariosController or SeguimientoDiarioController
            or ControlSeguimientoController or SeguimientosSemanalesController or SeguimientoIAController)
            return;

        if (context.Result is not ObjectResult { StatusCode: >= 400 and <= 599, Value: not null } resultado)
            return;

        var estado = resultado.StatusCode.Value;
        var (codigo, mensaje) = Resumen(estado);
        if (resultado.Value is ProblemDetails problema)
        {
            if (estado == 400 && problema is ValidationProblemDetails validacion && !context.ModelState.IsValid)
                MensajesValidacion.Traducir(validacion, context, metadatos);

            // Mantener application/problem+json y los errores de validación por campo.
            problema.Extensions.TryAdd("codigo", codigo);
            problema.Extensions.TryAdd("mensaje", mensaje);
            return;
        }

        if (resultado.Value is string || JsonSerializer.SerializeToNode(resultado.Value,
                resultado.Value.GetType(), opciones.Value.JsonSerializerOptions) is not JsonObject cuerpo)
            return;

        var primero = cuerpo["errores"] is JsonArray { Count: > 0 } errores ? errores[0] as JsonObject : null;
        cuerpo["codigo"] ??= Texto(primero?["codigo"]) ?? codigo;
        cuerpo["mensaje"] ??= Texto(cuerpo["error"]) ?? Texto(primero?["mensaje"]) ?? mensaje;
        resultado.Value = cuerpo;
        resultado.DeclaredType = typeof(JsonObject);
    }

    private static string? Texto(JsonNode? nodo) =>
        nodo is JsonValue valor && valor.TryGetValue<string>(out var texto) && !string.IsNullOrWhiteSpace(texto)
            ? texto : null;

    private static (string Codigo, string Mensaje) Resumen(int estado) => estado switch
    {
        400 => ("SolicitudInvalida", "Revisá los datos de la solicitud."),
        401 => ("NoAutenticado", "Iniciá sesión para continuar."),
        403 => ("AccesoDenegado", "No tenés permiso para realizar esta operación."),
        404 => ("NoEncontrado", "No se encontró el recurso solicitado."),
        409 => ("Conflicto", "La operación entra en conflicto con el estado actual."),
        412 => ("RevisionDesactualizada", "Actualizá los datos antes de guardar."),
        428 => ("RevisionRequerida", "Se requiere la revisión actual para guardar."),
        429 => ("LimiteAlcanzado", "Se alcanzó el límite de solicitudes."),
        503 => ("ServicioNoDisponible", "El servicio no está disponible en este momento."),
        >= 500 => ("ErrorInterno", "Ocurrió un error interno."),
        _ => ($"HTTP{estado}", "No se pudo procesar la solicitud.")
    };

    public void OnResultExecuted(ResultExecutedContext context) { }
}
