using NutriApi.Calculos;
using NutriApp.Enums;
using NutriApp.Models.Alimentos;
using NutriApp.Models.Dietas;
using Xunit;

namespace NutriApi.Tests.Calculos;

public class CalculadoraTotalesNutricionalesTests
{
    // ==========================================
    // CALCULO DE OPCIONES
    // ==========================================

    [Fact]
    public void CalcularOpcion_MultiplesAlimentos_SumaNutrientesCorrectamente()
    {
        var items = new[]
        {
            CrearItem(150m),
            CrearItem(50m)
        };

        var resultado =
            CalculadoraTotalesNutricionales.CalcularOpcion(items);

        Assert.Equal<decimal?>(400m, resultado.Calorias);
        Assert.Equal<decimal?>(40m, resultado.Proteinas);
        Assert.Equal<decimal?>(60m, resultado.Carbohidratos);
        Assert.Equal<decimal?>(20m, resultado.Grasas);

        Assert.Equal(2, resultado.CantidadItems);
        Assert.Equal(0, resultado.ItemsSinCalculo);
        Assert.Equal(0, resultado.SeccionesSinOpcionPredeterminada);
        Assert.True(resultado.EsCompleto);
    }

    [Fact]
    public void CalcularOpcion_SinAlimentos_RetornaTotalesEnCero()
    {
        var resultado =
            CalculadoraTotalesNutricionales.CalcularOpcion(
                Array.Empty<ItemOpcionComida>()
            );

        Assert.Equal<decimal?>(0m, resultado.Calorias);
        Assert.Equal<decimal?>(0m, resultado.Proteinas);
        Assert.Equal<decimal?>(0m, resultado.Carbohidratos);
        Assert.Equal<decimal?>(0m, resultado.Grasas);

        Assert.Equal(0, resultado.CantidadItems);
        Assert.Equal(0, resultado.ItemsSinCalculo);
        Assert.True(resultado.EsCompleto);
    }

    // ==========================================
    // ITEMS INVALIDOS
    // ==========================================

    [Theory]
    [InlineData("AlimentoNulo")]
    [InlineData("UnidadIncompatible")]
    [InlineData("CantidadBaseCero")]
    [InlineData("CantidadBaseNegativa")]
    [InlineData("CantidadCero")]
    [InlineData("CantidadNegativa")]
    public void CalcularOpcion_ItemInvalido_RetornaTotalesIncompletos(
        string escenario)
    {
        var itemValido = CrearItem(100m);
        var itemInvalido = CrearItem(100m);

        switch (escenario)
        {
            case "AlimentoNulo":
                itemInvalido.Alimento = null!;
                break;

            case "UnidadIncompatible":
                itemInvalido.UnidadMedida = UnidadMedida.Mililitros;
                break;

            case "CantidadBaseCero":
                itemInvalido.Alimento.CantidadBase = 0m;
                break;

            case "CantidadBaseNegativa":
                itemInvalido.Alimento.CantidadBase = -100m;
                break;

            case "CantidadCero":
                itemInvalido.Cantidad = 0m;
                break;

            case "CantidadNegativa":
                itemInvalido.Cantidad = -100m;
                break;

            default:
                throw new ArgumentException(nameof(escenario));
        }

        var resultado =
            CalculadoraTotalesNutricionales.CalcularOpcion(
                new[] { itemValido, itemInvalido }
            );

        Assert.Null(resultado.Calorias);
        Assert.Null(resultado.Proteinas);
        Assert.Null(resultado.Carbohidratos);
        Assert.Null(resultado.Grasas);

        Assert.Equal(2, resultado.CantidadItems);
        Assert.Equal(1, resultado.ItemsSinCalculo);
        Assert.False(resultado.EsCompleto);
    }

    // ==========================================
    // NUTRIENTES DESCONOCIDOS
    // ==========================================

    [Fact]
    public void CalcularOpcion_NutrienteDesconocido_NoGeneraTotalEnganoso()
    {
        var primerItem = CrearItem(100m);
        var segundoItem = CrearItem(100m);

        segundoItem.Alimento.Proteinas = null;

        var resultado =
            CalculadoraTotalesNutricionales.CalcularOpcion(
                new[] { primerItem, segundoItem }
            );

        Assert.Equal<decimal?>(400m, resultado.Calorias);
        Assert.Null(resultado.Proteinas);
        Assert.Equal<decimal?>(60m, resultado.Carbohidratos);
        Assert.Equal<decimal?>(20m, resultado.Grasas);

        Assert.Equal(2, resultado.CantidadItems);
        Assert.Equal(0, resultado.ItemsSinCalculo);
        Assert.False(resultado.EsCompleto);
    }

    [Fact]
    public void CalcularOpcion_NutrientesEnCero_ConsideraCalculoCompleto()
    {
        var item = CrearItem(100m);

        item.Alimento.Calorias = 0m;
        item.Alimento.Proteinas = 0m;
        item.Alimento.Carbohidratos = 0m;
        item.Alimento.Grasas = 0m;

        var resultado =
            CalculadoraTotalesNutricionales.CalcularOpcion(
                new[] { item }
            );

        Assert.Equal<decimal?>(0m, resultado.Calorias);
        Assert.Equal<decimal?>(0m, resultado.Proteinas);
        Assert.Equal<decimal?>(0m, resultado.Carbohidratos);
        Assert.Equal<decimal?>(0m, resultado.Grasas);

        Assert.Equal(0, resultado.ItemsSinCalculo);
        Assert.True(resultado.EsCompleto);
    }

    // ==========================================
    // CALCULO DE SECCIONES
    // ==========================================

    [Fact]
    public void CalcularSecciones_SoloSumaOpcionesPredeterminadas()
    {
        var primeraSeccion = new SeccionComida
        {
            Opciones =
            {
                CrearOpcion(true, CrearItem(100m)),
                CrearOpcion(false, CrearItem(500m))
            }
        };

        var segundaSeccion = new SeccionComida
        {
            Opciones =
            {
                CrearOpcion(true, CrearItem(50m)),
                CrearOpcion(false, CrearItem(300m))
            }
        };

        var resultado =
            CalculadoraTotalesNutricionales.CalcularSecciones(
                new[] { primeraSeccion, segundaSeccion }
            );

        Assert.Equal<decimal?>(300m, resultado.Calorias);
        Assert.Equal<decimal?>(30m, resultado.Proteinas);
        Assert.Equal<decimal?>(45m, resultado.Carbohidratos);
        Assert.Equal<decimal?>(15m, resultado.Grasas);

        Assert.Equal(2, resultado.CantidadItems);
        Assert.Equal(0, resultado.ItemsSinCalculo);
        Assert.Equal(0, resultado.SeccionesSinOpcionPredeterminada);
        Assert.True(resultado.EsCompleto);
    }

    [Fact]
    public void CalcularSecciones_SinPredeterminada_MarcaResultadoIncompleto()
    {
        var primeraSeccion = new SeccionComida
        {
            Opciones =
            {
                CrearOpcion(true, CrearItem(100m))
            }
        };

        var segundaSeccion = new SeccionComida
        {
            Opciones =
            {
                CrearOpcion(false, CrearItem(200m))
            }
        };

        var resultado =
            CalculadoraTotalesNutricionales.CalcularSecciones(
                new[] { primeraSeccion, segundaSeccion }
            );

        Assert.Equal<decimal?>(200m, resultado.Calorias);
        Assert.Equal<decimal?>(20m, resultado.Proteinas);
        Assert.Equal<decimal?>(30m, resultado.Carbohidratos);
        Assert.Equal<decimal?>(10m, resultado.Grasas);

        Assert.Equal(1, resultado.CantidadItems);
        Assert.Equal(1, resultado.SeccionesSinOpcionPredeterminada);
        Assert.False(resultado.EsCompleto);
    }

    [Fact]
    public void CalcularSecciones_ColeccionVacia_RetornaTotalesEnCero()
    {
        var resultado =
            CalculadoraTotalesNutricionales.CalcularSecciones(
                Array.Empty<SeccionComida>()
            );

        Assert.Equal<decimal?>(0m, resultado.Calorias);
        Assert.Equal<decimal?>(0m, resultado.Proteinas);
        Assert.Equal<decimal?>(0m, resultado.Carbohidratos);
        Assert.Equal<decimal?>(0m, resultado.Grasas);

        Assert.Equal(0, resultado.CantidadItems);
        Assert.Equal(0, resultado.SeccionesSinOpcionPredeterminada);
        Assert.True(resultado.EsCompleto);
    }

    // ==========================================
    // SELECCION DETERMINISTA
    // ==========================================

    [Fact]
    public void CalcularSecciones_MultiplesPredeterminadas_SeleccionaPorOrdenEId()
    {
        var primera = CrearOpcion(true, CrearItem(500m));
        primera.Id = 1;
        primera.Orden = 2;

        var segunda = CrearOpcion(true, CrearItem(200m));
        segunda.Id = 20;
        segunda.Orden = 1;

        var tercera = CrearOpcion(true, CrearItem(100m));
        tercera.Id = 10;
        tercera.Orden = 1;

        var seccion = new SeccionComida
        {
            Opciones =
            {
                primera,
                segunda,
                tercera
            }
        };

        var resultado =
            CalculadoraTotalesNutricionales.CalcularSecciones(
                new[] { seccion }
            );

        Assert.Equal<decimal?>(200m, resultado.Calorias);
        Assert.Equal<decimal?>(20m, resultado.Proteinas);
        Assert.Equal<decimal?>(30m, resultado.Carbohidratos);
        Assert.Equal<decimal?>(10m, resultado.Grasas);

        Assert.Equal(1, resultado.CantidadItems);
        Assert.True(resultado.EsCompleto);
    }

    [Fact]
    public void CalcularSecciones_PredeterminadaVacia_RetornaTotalesEnCero()
    {
        var seccion = new SeccionComida
        {
            Opciones =
            {
                CrearOpcion(true),
                CrearOpcion(false, CrearItem(100m))
            }
        };

        var resultado =
            CalculadoraTotalesNutricionales.CalcularSecciones(
                new[] { seccion }
            );

        Assert.Equal<decimal?>(0m, resultado.Calorias);
        Assert.Equal<decimal?>(0m, resultado.Proteinas);
        Assert.Equal<decimal?>(0m, resultado.Carbohidratos);
        Assert.Equal<decimal?>(0m, resultado.Grasas);

        Assert.Equal(0, resultado.CantidadItems);
        Assert.Equal(0, resultado.SeccionesSinOpcionPredeterminada);
        Assert.True(resultado.EsCompleto);
    }

    // ==========================================
    // METODOS AUXILIARES
    // ==========================================

    private static ItemOpcionComida CrearItem(decimal cantidad)
    {
        return new ItemOpcionComida
        {
            Cantidad = cantidad,
            UnidadMedida = UnidadMedida.Gramos,

            Alimento = new Alimento
            {
                Nombre = "Alimento de prueba",
                CantidadBase = 100m,
                UnidadBase = UnidadMedida.Gramos,
                Calorias = 200m,
                Proteinas = 20m,
                Carbohidratos = 30m,
                Grasas = 10m
            }
        };
    }

    private static OpcionSeccionComida CrearOpcion(
        bool predeterminada,
        params ItemOpcionComida[] items)
    {
        return new OpcionSeccionComida
        {
            EsPredeterminada = predeterminada,
            Items = items.ToList()
        };
    }
}