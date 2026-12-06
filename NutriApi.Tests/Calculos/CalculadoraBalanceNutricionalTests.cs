using NutriApi.Calculos;
using NutriApi.DTOs.Dietas;
using Xunit;

namespace NutriApi.Tests.Calculos;

public class CalculadoraBalanceNutricionalTests
{
    // ==========================================
    // CUMPLIMIENTO DE OBJETIVOS
    // ==========================================

    [Fact]
    public void Calcular_ObjetivosExactos_RetornaBalanceCorrecto()
    {
        var dieta = CrearDietaValida();

        var resultado =
            CalculadoraBalanceNutricional.Calcular(dieta);

        Assert.Equal(dieta.Id, resultado.DietaId);
        Assert.Equal(dieta.Nombre, resultado.NombreDieta);

        Assert.True(resultado.CalculoCompleto);
        Assert.True(resultado.ObjetivosCompletos);
        Assert.Equal<bool?>(true, resultado.CumpleTolerancias);

        foreach (var balance in ObtenerBalances(resultado))
        {
            Assert.Equal(balance.Objetivo, balance.Actual);
            Assert.Equal<decimal?>(0m, balance.Diferencia);
            Assert.Equal("DentroDeRango", balance.Estado);
        }

        Assert.Equal(200m, resultado.Calorias.Tolerancia);
        Assert.Equal(10m, resultado.Proteinas.Tolerancia);
        Assert.Equal(10m, resultado.Carbohidratos.Tolerancia);
        Assert.Equal(10m, resultado.Grasas.Tolerancia);

        Assert.Empty(resultado.Advertencias);
        Assert.Empty(resultado.Sugerencias);
    }

    // ==========================================
    // TOLERANCIA CALORICA
    // ==========================================

    [Theory]
    [InlineData(-20000, true)]
    [InlineData(20000, true)]
    [InlineData(-20001, false)]
    [InlineData(20001, false)]
    public void Calcular_ToleranciaCalorica_EvaluaLimitesCorrectamente(
        int diferenciaCentésimas,
        bool dentroDeRango)
    {
        var dieta = CrearDietaValida();

        decimal diferencia = diferenciaCentésimas / 100m;

        dieta.Totales.Calorias =
            dieta.ObjetivoCalorias + diferencia;

        var resultado =
            CalculadoraBalanceNutricional.Calcular(dieta);

        Assert.Equal<decimal?>(
            diferencia,
            resultado.Calorias.Diferencia
        );

        Assert.Equal(
            dentroDeRango ? "DentroDeRango" : "FueraDeRango",
            resultado.Calorias.Estado
        );

        Assert.Equal<bool?>(
            dentroDeRango,
            resultado.CumpleTolerancias
        );

        if (dentroDeRango)
        {
            Assert.Empty(resultado.Advertencias);
            Assert.Empty(resultado.Sugerencias);
        }
        else
        {
            var advertencia = Assert.Single(resultado.Advertencias);

            Assert.Contains("Calorías", advertencia);

            Assert.Contains(
                diferencia > 0m ? "por encima" : "por debajo",
                advertencia
            );

            Assert.Single(resultado.Sugerencias);
        }
    }

    // ==========================================
    // TOLERANCIA DE MACRONUTRIENTES
    // ==========================================

    [Theory]
    [InlineData("Proteinas", -1000, true)]
    [InlineData("Proteinas", 1000, true)]
    [InlineData("Proteinas", -1001, false)]
    [InlineData("Proteinas", 1001, false)]

    [InlineData("Carbohidratos", -1000, true)]
    [InlineData("Carbohidratos", 1000, true)]
    [InlineData("Carbohidratos", -1001, false)]
    [InlineData("Carbohidratos", 1001, false)]

    [InlineData("Grasas", -1000, true)]
    [InlineData("Grasas", 1000, true)]
    [InlineData("Grasas", -1001, false)]
    [InlineData("Grasas", 1001, false)]
    public void Calcular_ToleranciaMacros_EvaluaLimitesCorrectamente(
        string nutriente,
        int diferenciaCentésimas,
        bool dentroDeRango)
    {
        var dieta = CrearDietaValida();

        decimal diferencia = diferenciaCentésimas / 100m;

        switch (nutriente)
        {
            case "Proteinas":
                dieta.Totales.Proteinas =
                    dieta.ObjetivoProteinas + diferencia;
                break;

            case "Carbohidratos":
                dieta.Totales.Carbohidratos =
                    dieta.ObjetivoCarbohidratos + diferencia;
                break;

            case "Grasas":
                dieta.Totales.Grasas =
                    dieta.ObjetivoGrasas + diferencia;
                break;

            default:
                throw new ArgumentException(nameof(nutriente));
        }

        var resultado =
            CalculadoraBalanceNutricional.Calcular(dieta);

        var balance = ObtenerBalance(resultado, nutriente);

        Assert.Equal<decimal?>(diferencia, balance.Diferencia);
        Assert.Equal(10m, balance.Tolerancia);

        Assert.Equal(
            dentroDeRango ? "DentroDeRango" : "FueraDeRango",
            balance.Estado
        );

        Assert.Equal<bool?>(
            dentroDeRango,
            resultado.CumpleTolerancias
        );

        if (dentroDeRango)
        {
            Assert.Empty(resultado.Advertencias);
            Assert.Empty(resultado.Sugerencias);
        }
        else
        {
            var advertencia = Assert.Single(resultado.Advertencias);

            Assert.Contains(
                diferencia > 0m ? "por encima" : "por debajo",
                advertencia
            );

            Assert.Single(resultado.Sugerencias);
        }
    }

    // ==========================================
    // CALCULOS INCOMPLETOS
    // ==========================================

    [Theory]
    [InlineData("SinComidas")]
    [InlineData("SinAlimentos")]
    [InlineData("TotalesIncompletos")]
    [InlineData("CaloriasNulas")]
    [InlineData("ProteinasNulas")]
    [InlineData("CarbohidratosNulos")]
    [InlineData("GrasasNulas")]
    public void Calcular_DatosIncompletos_NoEvaluaTolerancias(
        string escenario)
    {
        var dieta = CrearDietaValida();

        switch (escenario)
        {
            case "SinComidas":
                dieta.CantidadComidas = 0;
                break;

            case "SinAlimentos":
                dieta.Totales.CantidadItems = 0;
                break;

            case "TotalesIncompletos":
                dieta.Totales.EsCompleto = false;
                break;

            case "CaloriasNulas":
                dieta.Totales.Calorias = null;
                break;

            case "ProteinasNulas":
                dieta.Totales.Proteinas = null;
                break;

            case "CarbohidratosNulos":
                dieta.Totales.Carbohidratos = null;
                break;

            case "GrasasNulas":
                dieta.Totales.Grasas = null;
                break;

            default:
                throw new ArgumentException(nameof(escenario));
        }

        var resultado =
            CalculadoraBalanceNutricional.Calcular(dieta);

        Assert.False(resultado.CalculoCompleto);
        Assert.True(resultado.ObjetivosCompletos);
        Assert.Null(resultado.CumpleTolerancias);

        foreach (var balance in ObtenerBalances(resultado))
        {
            Assert.Equal("DatosIncompletos", balance.Estado);
            Assert.Null(balance.Actual);
            Assert.Null(balance.Diferencia);
        }

        var advertencia = Assert.Single(resultado.Advertencias);

        Assert.Contains("incompleto", advertencia);
        Assert.Empty(resultado.Sugerencias);
    }

    // ==========================================
    // OBJETIVOS SIN CONFIGURAR
    // ==========================================

    [Theory]
    [InlineData("Calorias")]
    [InlineData("Proteinas")]
    [InlineData("Carbohidratos")]
    [InlineData("Grasas")]
    public void Calcular_ObjetivoAusente_NoEvaluaCumplimientoGlobal(
        string nutriente)
    {
        var dieta = CrearDietaValida();

        switch (nutriente)
        {
            case "Calorias":
                dieta.ObjetivoCalorias = null;
                break;

            case "Proteinas":
                dieta.ObjetivoProteinas = null;
                break;

            case "Carbohidratos":
                dieta.ObjetivoCarbohidratos = null;
                break;

            case "Grasas":
                dieta.ObjetivoGrasas = null;
                break;

            default:
                throw new ArgumentException(nameof(nutriente));
        }

        var resultado =
            CalculadoraBalanceNutricional.Calcular(dieta);

        var balance = ObtenerBalance(resultado, nutriente);

        Assert.True(resultado.CalculoCompleto);
        Assert.False(resultado.ObjetivosCompletos);
        Assert.Null(resultado.CumpleTolerancias);

        Assert.Equal("SinObjetivo", balance.Estado);
        Assert.Null(balance.Objetivo);
        Assert.Null(balance.Actual);
        Assert.Null(balance.Diferencia);

        var otrosBalances = ObtenerBalances(resultado)
            .Where(b => !ReferenceEquals(b, balance));

        Assert.All(otrosBalances, b =>
            Assert.Equal("DentroDeRango", b.Estado)
        );

        var advertencia = Assert.Single(resultado.Advertencias);

        Assert.Contains("Faltan objetivos", advertencia);
        Assert.Empty(resultado.Sugerencias);
    }

    [Fact]
    public void Calcular_SinObjetivosYDatosIncompletos_GeneraAdvertencias()
    {
        var dieta = CrearDietaValida();

        dieta.ObjetivoCalorias = null;
        dieta.ObjetivoProteinas = null;
        dieta.ObjetivoCarbohidratos = null;
        dieta.ObjetivoGrasas = null;

        dieta.Totales.EsCompleto = false;

        var resultado =
            CalculadoraBalanceNutricional.Calcular(dieta);

        Assert.False(resultado.CalculoCompleto);
        Assert.False(resultado.ObjetivosCompletos);
        Assert.Null(resultado.CumpleTolerancias);

        Assert.All(ObtenerBalances(resultado), balance =>
        {
            Assert.Equal("SinObjetivo", balance.Estado);
            Assert.Null(balance.Diferencia);
        });

        Assert.Equal(2, resultado.Advertencias.Count);
        Assert.Empty(resultado.Sugerencias);
    }

    // ==========================================
    // MULTIPLES ADVERTENCIAS
    // ==========================================

    [Fact]
    public void Calcular_MultiplesDesviaciones_GeneraAdvertenciasIndividuales()
    {
        var dieta = CrearDietaValida();

        dieta.Totales.Calorias = 2800m;
        dieta.Totales.Proteinas = 120m;
        dieta.Totales.Carbohidratos = 330m;
        dieta.Totales.Grasas = 80m;

        var resultado =
            CalculadoraBalanceNutricional.Calcular(dieta);

        Assert.True(resultado.CalculoCompleto);
        Assert.True(resultado.ObjetivosCompletos);
        Assert.Equal<bool?>(false, resultado.CumpleTolerancias);

        Assert.Equal<decimal?>(300m, resultado.Calorias.Diferencia);
        Assert.Equal<decimal?>(-30m, resultado.Proteinas.Diferencia);
        Assert.Equal<decimal?>(30m, resultado.Carbohidratos.Diferencia);
        Assert.Equal<decimal?>(0m, resultado.Grasas.Diferencia);

        Assert.Equal("FueraDeRango", resultado.Calorias.Estado);
        Assert.Equal("FueraDeRango", resultado.Proteinas.Estado);
        Assert.Equal("FueraDeRango", resultado.Carbohidratos.Estado);
        Assert.Equal("DentroDeRango", resultado.Grasas.Estado);

        Assert.Equal(3, resultado.Advertencias.Count);
        Assert.Equal(3, resultado.Sugerencias.Count);

        Assert.Contains(resultado.Advertencias, a =>
            a.Contains("Calorías") && a.Contains("por encima")
        );

        Assert.Contains(resultado.Advertencias, a =>
            a.Contains("Proteínas") && a.Contains("por debajo")
        );

        Assert.Contains(resultado.Advertencias, a =>
            a.Contains("Carbohidratos") && a.Contains("por encima")
        );
    }

    // ==========================================
    // METODOS AUXILIARES
    // ==========================================

    private static DietaDetalleDto CrearDietaValida()
    {
        return new DietaDetalleDto
        {
            Id = 1,
            Nombre = "Dieta de prueba",
            CantidadComidas = 4,

            ObjetivoCalorias = 2500m,
            ObjetivoProteinas = 150m,
            ObjetivoCarbohidratos = 300m,
            ObjetivoGrasas = 80m,

            Totales = new TotalesNutricionalesDto
            {
                Calorias = 2500m,
                Proteinas = 150m,
                Carbohidratos = 300m,
                Grasas = 80m,

                CantidadItems = 10,
                ItemsSinCalculo = 0,
                SeccionesSinOpcionPredeterminada = 0,
                EsCompleto = true
            }
        };
    }

    private static BalanceNutrienteDto[] ObtenerBalances(
        BalanceNutricionalDiarioDto resultado)
    {
        return new[]
        {
            resultado.Calorias,
            resultado.Proteinas,
            resultado.Carbohidratos,
            resultado.Grasas
        };
    }

    private static BalanceNutrienteDto ObtenerBalance(
        BalanceNutricionalDiarioDto resultado,
        string nutriente)
    {
        return nutriente switch
        {
            "Calorias" => resultado.Calorias,
            "Proteinas" => resultado.Proteinas,
            "Carbohidratos" => resultado.Carbohidratos,
            "Grasas" => resultado.Grasas,

            _ => throw new ArgumentException(nameof(nutriente))
        };
    }
}