using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using NutriApi.Controllers;
using NutriApi.Services.Alimentos;
using NutriApi.Services.Dietas;
using Xunit;

namespace NutriApi.Tests.Integracion;

public class RespuestasConMensajeTests
{
    private sealed class Controlador : ControllerBase { }

    [Theory]
    [InlineData(TipoErrorAlimento.Validacion, TipoErrorDieta.Validacion, 400)]
    [InlineData(TipoErrorAlimento.NoEncontrado, TipoErrorDieta.NoEncontrado, 404)]
    [InlineData(TipoErrorAlimento.ErrorInterno, TipoErrorDieta.ErrorInterno, 500)]
    public void MantieneEstadoYCuerpo(TipoErrorAlimento alimento, TipoErrorDieta dieta, int estado)
    {
        var controlador = new Controlador();
        const string detalle = "Detalle de prueba";
        var respuestas = new[]
        {
            controlador.ResponderConMensaje(new ResultadoAlimento<bool> { TipoError = alimento, Error = detalle }),
            controlador.ResponderConMensaje(new ResultadoDieta<bool> { TipoError = dieta, Error = detalle })
        };
        foreach (var respuesta in respuestas)
        {
            var objeto = Assert.IsAssignableFrom<ObjectResult>(respuesta);
            Assert.Equal(estado, objeto.StatusCode);
            var campo = Assert.Single(JsonSerializer.SerializeToElement(objeto.Value).EnumerateObject());
            Assert.Equal("mensaje", campo.Name);
            Assert.Equal(estado == 500 ? "Ocurrió un error interno." : detalle, campo.Value.GetString());
        }
    }

    [Fact]
    public void ExitoDevuelveDatosSinEnvolver()
    {
        var controlador = new Controlador();
        var datos = new object();
        var alimento = new ResultadoAlimento<object> { Exitoso = true, Datos = datos };
        var dieta = new ResultadoDieta<object> { Exitoso = true, Datos = datos };
        Assert.Same(datos, Assert.IsType<OkObjectResult>(controlador.ResponderConMensaje(alimento)).Value);
        Assert.Same(datos, Assert.IsType<OkObjectResult>(controlador.ResponderConMensaje(dieta)).Value);
    }
}
