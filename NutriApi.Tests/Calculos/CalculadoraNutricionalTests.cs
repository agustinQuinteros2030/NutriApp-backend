using NutriApi.Calculos;
using Xunit;

namespace NutriApi.Tests.Calculos;

public class CalculadoraNutricionalTests
{
    // ==========================================
    // PROPORCIONALIDAD NUTRICIONAL
    // ==========================================

    [Theory]
    [InlineData(100, 200, 20, 30, 10)]
    [InlineData(200, 400, 40, 60, 20)]
    [InlineData(50, 100, 10, 15, 5)]
    public void Calcular_CantidadValida_RetornaNutrientesCorrectos(
        int cantidad,
        int calorias,
        int proteinas,
        int carbohidratos,
        int grasas)
    {
        var resultado = CalculadoraNutricional.Calcular(
            cantidad,
            100m,
            200m,
            20m,
            30m,
            10m
        );

        Assert.Equal((decimal)cantidad, resultado.Cantidad);
        Assert.Equal(cantidad / 100m, resultado.Factor);

        Assert.Equal<decimal?>(calorias, resultado.Calorias);
        Assert.Equal<decimal?>(proteinas, resultado.Proteinas);
        Assert.Equal<decimal?>(carbohidratos, resultado.Carbohidratos);
        Assert.Equal<decimal?>(grasas, resultado.Grasas);
    }

    // ==========================================
    // NUTRIENTES DESCONOCIDOS
    // ==========================================

    [Fact]
    public void Calcular_TodosLosNutrientesNulos_ConservaValoresNulos()
    {
        var resultado = CalculadoraNutricional.Calcular(
            100m,
            100m,
            null,
            null,
            null,
            null
        );

        Assert.Null(resultado.Calorias);
        Assert.Null(resultado.Proteinas);
        Assert.Null(resultado.Carbohidratos);
        Assert.Null(resultado.Grasas);
    }

    [Fact]
    public void Calcular_NutrientesParcialmenteNulos_CalculaLosDisponibles()
    {
        var resultado = CalculadoraNutricional.Calcular(
            200m,
            100m,
            200m,
            null,
            30m,
            null
        );

        Assert.Equal<decimal?>(400m, resultado.Calorias);
        Assert.Null(resultado.Proteinas);
        Assert.Equal<decimal?>(60m, resultado.Carbohidratos);
        Assert.Null(resultado.Grasas);
    }

    // ==========================================
    // NUTRIENTES IGUALES A CERO
    // ==========================================

    [Fact]
    public void Calcular_NutrientesEnCero_ConservaValoresEnCero()
    {
        var resultado = CalculadoraNutricional.Calcular(
            150m,
            100m,
            0m,
            0m,
            0m,
            0m
        );

        Assert.Equal<decimal?>(0m, resultado.Calorias);
        Assert.Equal<decimal?>(0m, resultado.Proteinas);
        Assert.Equal<decimal?>(0m, resultado.Carbohidratos);
        Assert.Equal<decimal?>(0m, resultado.Grasas);
    }

    // ==========================================
    // PRECISION DEL CALCULO
    // ==========================================

    [Fact]
    public void Calcular_FactorPeriodico_NoPierdePrecision()
    {
        var resultado = CalculadoraNutricional.Calcular(
            1m,
            3m,
            300m,
            30m,
            60m,
            15m
        );

        Assert.Equal(0.3333m, resultado.Factor);

        Assert.Equal<decimal?>(100m, resultado.Calorias);
        Assert.Equal<decimal?>(10m, resultado.Proteinas);
        Assert.Equal<decimal?>(20m, resultado.Carbohidratos);
        Assert.Equal<decimal?>(5m, resultado.Grasas);
    }

    [Fact]
    public void Calcular_NutrientesDecimales_AplicaRedondeoCorrecto()
    {
        var resultado = CalculadoraNutricional.Calcular(
            100m,
            100m,
            123.456m,
            10.123m,
            20.567m,
            5.678m
        );

        Assert.Equal<decimal?>(123.46m, resultado.Calorias);
        Assert.Equal<decimal?>(10.12m, resultado.Proteinas);
        Assert.Equal<decimal?>(20.57m, resultado.Carbohidratos);
        Assert.Equal<decimal?>(5.68m, resultado.Grasas);
    }

    // ==========================================
    // VALIDACIONES
    // ==========================================

    [Theory]
    [InlineData(0)]
    [InlineData(-100)]
    public void Calcular_CantidadConsumidaInvalida_LanzaExcepcion(
        int cantidad)
    {
        var excepcion = Assert.Throws<ArgumentOutOfRangeException>(() =>
            CalculadoraNutricional.Calcular(
                cantidad,
                100m,
                200m,
                20m,
                30m,
                10m
            )
        );

        Assert.Equal("cantidadConsumida", excepcion.ParamName);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-100)]
    public void Calcular_CantidadBaseInvalida_LanzaExcepcion(
        int cantidadBase)
    {
        var excepcion = Assert.Throws<ArgumentOutOfRangeException>(() =>
            CalculadoraNutricional.Calcular(
                100m,
                cantidadBase,
                200m,
                20m,
                30m,
                10m
            )
        );

        Assert.Equal("cantidadBase", excepcion.ParamName);
    }
}