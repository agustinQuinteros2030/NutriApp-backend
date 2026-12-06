using NutriApi.Calculos;
using NutriApi.DTOs.Dietas;
using NutriApp.Enums;
using NutriApp.Models.Dietas;
using Xunit;

namespace NutriApi.Tests.Calculos;

public class CalculadoraDistribucionNutricionalTests
{
    // ==========================================
    // DISTRIBUCION COMPLETA
    // ==========================================

    [Fact]
    public void Calcular_ObjetivosDistribuidos_RetornaDistribucionCompleta()
    {
        var dieta = CrearDietaValida();

        var resultado =
            CalculadoraDistribucionNutricional.Calcular(dieta);

        Assert.Equal(dieta.Id, resultado.DietaId);
        Assert.Equal(dieta.Nombre, resultado.NombreDieta);
        Assert.Equal(4, resultado.CantidadComidas);

        Assert.True(resultado.DistribucionCompleta);
        Assert.False(resultado.TieneExcesos);

        foreach (var balance in ObtenerBalances(resultado))
        {
            Assert.Equal<decimal?>(
                balance.TotalAsignado,
                balance.ObjetivoDiario
            );

            Assert.Equal<decimal?>(0m, balance.Diferencia);
            Assert.Equal<decimal?>(0m, balance.Excedente);

            Assert.Equal(4, balance.ComidasConObjetivo);
            Assert.Equal(0, balance.ComidasSinObjetivo);

            Assert.False(balance.ExcedeObjetivo);
            Assert.True(balance.DistribucionCompleta);
        }
    }

    // ==========================================
    // OBJETIVOS PENDIENTES DE ASIGNAR
    // ==========================================

    [Theory]
    [InlineData("Calorias")]
    [InlineData("Proteinas")]
    [InlineData("Carbohidratos")]
    [InlineData("Grasas")]
    public void Calcular_ObjetivoPendiente_RetornaDiferenciaPositiva(
        string nutriente)
    {
        var dieta = CrearDietaValida();

        ModificarObjetivoComida(
            dieta.Comidas.First(),
            nutriente,
            -10m
        );

        var resultado =
            CalculadoraDistribucionNutricional.Calcular(dieta);

        var balance = ObtenerBalance(resultado, nutriente);

        Assert.Equal<decimal?>(10m, balance.Diferencia);
        Assert.Equal<decimal?>(0m, balance.Excedente);

        Assert.Equal(4, balance.ComidasConObjetivo);
        Assert.Equal(0, balance.ComidasSinObjetivo);

        Assert.False(balance.ExcedeObjetivo);
        Assert.False(balance.DistribucionCompleta);

        Assert.False(resultado.TieneExcesos);
        Assert.False(resultado.DistribucionCompleta);
    }

    // ==========================================
    // OBJETIVOS EXCEDIDOS
    // ==========================================

    [Theory]
    [InlineData("Calorias")]
    [InlineData("Proteinas")]
    [InlineData("Carbohidratos")]
    [InlineData("Grasas")]
    public void Calcular_ObjetivoExcedido_RetornaDiferenciaNegativa(
        string nutriente)
    {
        var dieta = CrearDietaValida();

        ModificarObjetivoComida(
            dieta.Comidas.First(),
            nutriente,
            10m
        );

        var resultado =
            CalculadoraDistribucionNutricional.Calcular(dieta);

        var balance = ObtenerBalance(resultado, nutriente);

        Assert.Equal<decimal?>(-10m, balance.Diferencia);
        Assert.Equal<decimal?>(10m, balance.Excedente);

        Assert.True(balance.ExcedeObjetivo);
        Assert.False(balance.DistribucionCompleta);

        Assert.True(resultado.TieneExcesos);
        Assert.False(resultado.DistribucionCompleta);
    }

    // ==========================================
    // COMIDAS SIN OBJETIVOS
    // ==========================================

    [Theory]
    [InlineData("Calorias", 500)]
    [InlineData("Proteinas", 30)]
    [InlineData("Carbohidratos", 60)]
    [InlineData("Grasas", 20)]
    public void Calcular_ComidaSinObjetivo_DistribucionIncompleta(
        string nutriente,
        int diferenciaEsperada)
    {
        var dieta = CrearDietaValida();

        var comida = dieta.Comidas.First();

        switch (nutriente)
        {
            case "Calorias":
                comida.ObjetivoCalorias = null;
                break;

            case "Proteinas":
                comida.ObjetivoProteinas = null;
                break;

            case "Carbohidratos":
                comida.ObjetivoCarbohidratos = null;
                break;

            case "Grasas":
                comida.ObjetivoGrasas = null;
                break;

            default:
                throw new ArgumentException(nameof(nutriente));
        }

        var resultado =
            CalculadoraDistribucionNutricional.Calcular(dieta);

        var balance = ObtenerBalance(resultado, nutriente);

        Assert.Equal<decimal?>(
            diferenciaEsperada,
            balance.Diferencia
        );

        Assert.Equal(3, balance.ComidasConObjetivo);
        Assert.Equal(1, balance.ComidasSinObjetivo);

        Assert.False(balance.ExcedeObjetivo);
        Assert.False(balance.DistribucionCompleta);

        Assert.False(resultado.DistribucionCompleta);
        Assert.False(resultado.TieneExcesos);
    }

    // ==========================================
    // DIETA SIN OBJETIVOS DIARIOS
    // ==========================================

    [Theory]
    [InlineData("Calorias", 2500)]
    [InlineData("Proteinas", 150)]
    [InlineData("Carbohidratos", 300)]
    [InlineData("Grasas", 80)]
    public void Calcular_SinObjetivoDiario_NoEvaluaDiferencia(
        string nutriente,
        int totalEsperado)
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
            CalculadoraDistribucionNutricional.Calcular(dieta);

        var balance = ObtenerBalance(resultado, nutriente);

        Assert.Null(balance.ObjetivoDiario);
        Assert.Null(balance.Diferencia);
        Assert.Null(balance.Excedente);

        Assert.Equal(
            (decimal)totalEsperado,
            balance.TotalAsignado
        );

        Assert.Equal(4, balance.ComidasConObjetivo);
        Assert.Equal(0, balance.ComidasSinObjetivo);

        Assert.False(balance.ExcedeObjetivo);
        Assert.False(balance.DistribucionCompleta);
        Assert.False(resultado.DistribucionCompleta);
        Assert.False(resultado.TieneExcesos);
    }

    // ==========================================
    // DIETA SIN COMIDAS
    // ==========================================

    [Fact]
    public void Calcular_DietaSinComidas_RetornaDistribucionIncompleta()
    {
        var dieta = CrearDietaValida();

        dieta.Comidas.Clear();

        var resultado =
            CalculadoraDistribucionNutricional.Calcular(dieta);

        Assert.Equal(0, resultado.CantidadComidas);
        Assert.Empty(resultado.Comidas);

        Assert.False(resultado.DistribucionCompleta);
        Assert.False(resultado.TieneExcesos);

        foreach (var balance in ObtenerBalances(resultado))
        {
            Assert.Equal(0m, balance.TotalAsignado);
            Assert.Equal(balance.ObjetivoDiario, balance.Diferencia);

            Assert.Equal<decimal?>(0m, balance.Excedente);

            Assert.Equal(0, balance.ComidasConObjetivo);
            Assert.Equal(0, balance.ComidasSinObjetivo);

            Assert.False(balance.ExcedeObjetivo);
            Assert.False(balance.DistribucionCompleta);
        }
    }

    // ==========================================
    // PRECISION DECIMAL
    // ==========================================

    [Theory]
    [InlineData(-1, false)]
    [InlineData(1, true)]
    public void Calcular_DiferenciaMinima_NoConsideraDistribucionCompleta(
        int centesimas,
        bool excedeObjetivo)
    {
        var dieta = CrearDietaValida();

        decimal ajuste = centesimas / 100m;

        dieta.Comidas.First().ObjetivoCalorias += ajuste;

        var resultado =
            CalculadoraDistribucionNutricional.Calcular(dieta);

        Assert.Equal<decimal?>(
            -ajuste,
            resultado.Calorias.Diferencia
        );

        Assert.Equal<decimal?>(
            excedeObjetivo ? ajuste : 0m,
            resultado.Calorias.Excedente
        );

        Assert.Equal(
            excedeObjetivo,
            resultado.Calorias.ExcedeObjetivo
        );

        Assert.False(resultado.Calorias.DistribucionCompleta);
        Assert.False(resultado.DistribucionCompleta);

        Assert.Equal(excedeObjetivo, resultado.TieneExcesos);
    }

    // ==========================================
    // DIFERENCIA ENTRE CERO Y NULL
    // ==========================================

    [Fact]
    public void Calcular_ObjetivosEnCero_LosConsideraConfigurados()
    {
        var dieta = CrearDietaValida();

        dieta.ObjetivoGrasas = 0m;

        foreach (var comida in dieta.Comidas)
        {
            comida.ObjetivoGrasas = 0m;
        }

        var resultado =
            CalculadoraDistribucionNutricional.Calcular(dieta);

        Assert.Equal<decimal?>(0m, resultado.Grasas.ObjetivoDiario);
        Assert.Equal(0m, resultado.Grasas.TotalAsignado);
        Assert.Equal<decimal?>(0m, resultado.Grasas.Diferencia);

        Assert.Equal(4, resultado.Grasas.ComidasConObjetivo);
        Assert.Equal(0, resultado.Grasas.ComidasSinObjetivo);

        Assert.True(resultado.Grasas.DistribucionCompleta);
        Assert.True(resultado.DistribucionCompleta);
    }

    // ==========================================
    // ORDENAMIENTO Y MAPEO
    // ==========================================

    [Fact]
    public void Calcular_ComidasDesordenadas_OrdenaPorOrdenEId()
    {
        var dieta = CrearDietaValida();

        var desayuno = dieta.Comidas.First();
        var almuerzo = dieta.Comidas.ElementAt(1);
        var merienda = dieta.Comidas.ElementAt(2);
        var cena = dieta.Comidas.ElementAt(3);

        desayuno.Id = 20;
        desayuno.Orden = 1;

        almuerzo.Id = 10;
        almuerzo.Orden = 1;

        merienda.Id = 30;
        merienda.Orden = 2;

        cena.Id = 40;
        cena.Orden = 3;

        dieta.Comidas = new List<Comida>
        {
            cena,
            desayuno,
            merienda,
            almuerzo
        };

        var resultado =
            CalculadoraDistribucionNutricional.Calcular(dieta);

        Assert.Equal(
            new[] { 10, 20, 30, 40 },
            resultado.Comidas.Select(c => c.ComidaId).ToArray()
        );

        var primeraComida = resultado.Comidas.First();

        Assert.Equal(almuerzo.Id, primeraComida.ComidaId);
        Assert.Equal(almuerzo.Nombre, primeraComida.Nombre);
        Assert.Equal(almuerzo.Tipo.ToString(), primeraComida.Tipo);
        Assert.Equal(almuerzo.Orden, primeraComida.Orden);

        Assert.Equal(
            almuerzo.ObjetivoCalorias,
            primeraComida.ObjetivoCalorias
        );

        Assert.Equal(
            almuerzo.ObjetivoProteinas,
            primeraComida.ObjetivoProteinas
        );

        Assert.Equal(
            almuerzo.ObjetivoCarbohidratos,
            primeraComida.ObjetivoCarbohidratos
        );

        Assert.Equal(
            almuerzo.ObjetivoGrasas,
            primeraComida.ObjetivoGrasas
        );

        Assert.True(resultado.DistribucionCompleta);
    }

    // ==========================================
    // DIETA NULA
    // ==========================================

    [Fact]
    public void Calcular_DietaNula_LanzaExcepcion()
    {
        var excepcion = Assert.Throws<ArgumentNullException>(() =>
            CalculadoraDistribucionNutricional.Calcular(null!)
        );

        Assert.Equal("dieta", excepcion.ParamName);
    }

    // ==========================================
    // METODOS AUXILIARES
    // ==========================================

    private static Dieta CrearDietaValida()
    {
        return new Dieta
        {
            Id = 1,
            Nombre = "Dieta de prueba",

            ObjetivoCalorias = 2500m,
            ObjetivoProteinas = 150m,
            ObjetivoCarbohidratos = 300m,
            ObjetivoGrasas = 80m,

            Comidas = new List<Comida>
            {
                new Comida
                {
                    Id = 1,
                    Nombre = "Desayuno",
                    Tipo = TipoComida.Desayuno,
                    Orden = 1,

                    ObjetivoCalorias = 500m,
                    ObjetivoProteinas = 30m,
                    ObjetivoCarbohidratos = 60m,
                    ObjetivoGrasas = 20m
                },

                new Comida
                {
                    Id = 2,
                    Nombre = "Almuerzo",
                    Tipo = TipoComida.Almuerzo,
                    Orden = 2,

                    ObjetivoCalorias = 800m,
                    ObjetivoProteinas = 50m,
                    ObjetivoCarbohidratos = 100m,
                    ObjetivoGrasas = 25m
                },

                new Comida
                {
                    Id = 3,
                    Nombre = "Merienda",
                    Tipo = TipoComida.Merienda,
                    Orden = 3,

                    ObjetivoCalorias = 400m,
                    ObjetivoProteinas = 20m,
                    ObjetivoCarbohidratos = 40m,
                    ObjetivoGrasas = 15m
                },

                new Comida
                {
                    Id = 4,
                    Nombre = "Cena",
                    Tipo = TipoComida.Cena,
                    Orden = 4,

                    ObjetivoCalorias = 800m,
                    ObjetivoProteinas = 50m,
                    ObjetivoCarbohidratos = 100m,
                    ObjetivoGrasas = 20m
                }
            }
        };
    }

    private static BalanceDistribucionNutrienteDto[] ObtenerBalances(
        DistribucionNutricionalDto resultado)
    {
        return new[]
        {
            resultado.Calorias,
            resultado.Proteinas,
            resultado.Carbohidratos,
            resultado.Grasas
        };
    }

    private static BalanceDistribucionNutrienteDto ObtenerBalance(
        DistribucionNutricionalDto resultado,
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

    private static void ModificarObjetivoComida(
        Comida comida,
        string nutriente,
        decimal diferencia)
    {
        switch (nutriente)
        {
            case "Calorias":
                comida.ObjetivoCalorias += diferencia;
                break;

            case "Proteinas":
                comida.ObjetivoProteinas += diferencia;
                break;

            case "Carbohidratos":
                comida.ObjetivoCarbohidratos += diferencia;
                break;

            case "Grasas":
                comida.ObjetivoGrasas += diferencia;
                break;

            default:
                throw new ArgumentException(nameof(nutriente));
        }
    }
}