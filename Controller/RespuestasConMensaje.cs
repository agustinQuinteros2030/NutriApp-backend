using Microsoft.AspNetCore.Mvc;
using NutriApi.Services.Alimentos;
using NutriApi.Services.Dietas;

namespace NutriApi.Controllers;

internal static class RespuestasConMensaje
{
    internal static IActionResult ResponderConMensaje<T>(this ControllerBase controlador, ResultadoAlimento<T> resultado)
    {
        if (resultado.Exitoso) return controlador.Ok(resultado.Datos);

        return resultado.TipoError switch
        {
            TipoErrorAlimento.Validacion => controlador.BadRequest(new { mensaje = resultado.Error }),
            TipoErrorAlimento.NoEncontrado => controlador.NotFound(new { mensaje = resultado.Error }),
            _ => ErrorInterno(controlador)
        };
    }

    internal static IActionResult ResponderConMensaje<T>(this ControllerBase controlador, ResultadoDieta<T> resultado)
    {
        if (resultado.Exitoso) return controlador.Ok(resultado.Datos);

        return resultado.TipoError switch
        {
            TipoErrorDieta.Validacion => controlador.BadRequest(new { mensaje = resultado.Error }),
            TipoErrorDieta.NoEncontrado => controlador.NotFound(new { mensaje = resultado.Error }),
            _ => ErrorInterno(controlador)
        };
    }

    private static IActionResult ErrorInterno(ControllerBase controlador) =>
        controlador.StatusCode(StatusCodes.Status500InternalServerError, new { mensaje = "Ocurrió un error interno." });
}
