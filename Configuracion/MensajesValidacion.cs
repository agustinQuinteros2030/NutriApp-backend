using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace NutriApi.Configuracion;

internal static class MensajesValidacion
{
    internal static void Traducir(ValidationProblemDetails problema, ResultExecutingContext contexto,
        IModelMetadataProvider proveedor)
    {
        problema.Title = "Revisá los datos de la solicitud.";
        var parametros = contexto.ActionDescriptor.Parameters
            .Select(p => (p.Name, Modelo: proveedor.GetMetadataForType(p.ParameterType))).ToArray();

        foreach (var (clave, mensajes) in problema.Errors)
        {
            var ruta = clave.TrimStart('$', '.').Split('.', StringSplitOptions.RemoveEmptyEntries);
            ModelMetadata? campo = null;
            foreach (var (nombre, modelo) in parametros)
            {
                campo = modelo;
                for (var i = 0; i < ruta.Length && campo != null; i++)
                {
                    var segmento = ruta[i].Split('[', 2);
                    if (i != 0 || !nombre.Equals(segmento[0], StringComparison.OrdinalIgnoreCase))
                        campo = campo.Properties.FirstOrDefault(p =>
                            string.Equals(p.PropertyName, segmento[0], StringComparison.OrdinalIgnoreCase));
                    if (segmento.Length == 2) campo = campo?.ElementMetadata;
                }
                if (campo != null) break;
            }

            for (var i = 0; i < mensajes.Length; i++)
                mensajes[i] = Mensaje(clave, campo, mensajes[i]);
        }
    }

    private static string Mensaje(string clave, ModelMetadata? campo, string original)
    {
        if (clave is "" or "$") return "Enviá los datos en un formato JSON válido.";
        if (campo == null) return "Revisá el formato del dato enviado.";

        // Comparar con el mensaje generado por el atributo, sin analizar frases en inglés.
        if (!clave.StartsWith('$'))
        {
            foreach (var regla in campo.ValidatorMetadata.OfType<ValidationAttribute>())
            {
                if (regla.FormatErrorMessage(campo.GetDisplayName()) != original) continue;
                // EmailAddressAttribute inicializa ErrorMessage incluso sin personalizarlo.
                if (regla is EmailAddressAttribute &&
                    original == new EmailAddressAttribute().FormatErrorMessage(campo.GetDisplayName()))
                    return "Ingresá un correo electrónico válido.";
                if (regla.ErrorMessage != null || regla.ErrorMessageResourceName != null) return original;
                return regla switch
                {
                    RequiredAttribute => "Completá este campo obligatorio.",
                    MaxLengthAttribute max => $"Usá hasta {max.Length} caracteres.",
                    MinLengthAttribute min => $"Ingresá al menos {min.Length} caracteres.",
                    StringLengthAttribute texto when texto.MinimumLength == 0 => $"Usá hasta {texto.MaximumLength} caracteres.",
                    StringLengthAttribute texto => $"Ingresá entre {texto.MinimumLength} y {texto.MaximumLength} caracteres.",
                    RangeAttribute when campo.PropertyName?.EndsWith("Id", StringComparison.Ordinal) == true =>
                        "Seleccioná una opción válida.",
                    RangeAttribute rango => $"Ingresá un valor entre {rango.Minimum} y {rango.Maximum}.",
                    CompareAttribute => "Los valores ingresados deben coincidir.",
                    _ => "Revisá el valor de este campo."
                };
            }
        }

        var tipo = campo.UnderlyingOrModelType;
        if (tipo == typeof(DateOnly)) return "Ingresá una fecha válida en formato AAAA-MM-DD.";
        if (tipo == typeof(DateTimeOffset) || tipo == typeof(DateTime)) return "Ingresá una fecha y hora válidas.";
        if (tipo == typeof(bool)) return "Elegí verdadero o falso.";
        if (tipo.IsEnum) return "Seleccioná una opción válida.";
        if (tipo == typeof(int) || tipo == typeof(long)) return "Ingresá un número entero válido.";
        if (tipo == typeof(decimal) || tipo == typeof(double)) return "Ingresá un número válido.";
        return campo.IsComplexType ? "Revisá los datos enviados." : "Revisá el formato de este campo.";
    }
}
