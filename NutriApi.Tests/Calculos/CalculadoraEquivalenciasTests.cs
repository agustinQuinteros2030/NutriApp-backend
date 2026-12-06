using NutriApi.Calculos;
using NutriApp.Enums.Alimentos;
using NutriApp.Models.Alimentos;
using Xunit;

namespace NutriApi.Tests.Calculos;

public class CalculadoraEquivalenciasTests
{
    // ==========================================
    // EQUIVALENCIAS POR NUTRIENTES
    // ==========================================

    [Fact]
    public void CalcularCantidadDestino_Carbohidratos_RetornaCantidadCorrecta()
    {
        var arroz = new Alimento
        {
            Nombre = "Arroz",
            CantidadBase = 50m,
            Carbohidratos = 39m
        };

        var papa = new Alimento
        {
            Nombre = "Papa",
            CantidadBase = 100m,
            Carbohidratos = 20.5m
        };

        var resultado = CalculadoraEquivalencias.CalcularCantidadDestino(
            100m,
            arroz,
            papa,
            CriterioEquivalencia.Carbohidratos
        );

        Assert.Equal(380.49m, resultado);
    }

    [Fact]
    public void CalcularCantidadDestino_Proteinas_RetornaCantidadCorrecta()
    {
        var pollo = new Alimento
        {
            CantidadBase = 100m,
            Proteinas = 30m
        };

        var carne = new Alimento
        {
            CantidadBase = 100m,
            Proteinas = 25m
        };

        var resultado = CalculadoraEquivalencias.CalcularCantidadDestino(
            100m,
            pollo,
            carne,
            CriterioEquivalencia.Proteinas
        );

        Assert.Equal(120m, resultado);
    }

    [Fact]
    public void CalcularCantidadDestino_Grasas_RetornaCantidadCorrecta()
    {
        var aceite = new Alimento
        {
            CantidadBase = 10m,
            Grasas = 10m
        };

        var nueces = new Alimento
        {
            CantidadBase = 100m,
            Grasas = 60m
        };

        var resultado = CalculadoraEquivalencias.CalcularCantidadDestino(
            10m,
            aceite,
            nueces,
            CriterioEquivalencia.Grasas
        );

        Assert.Equal(16.67m, resultado);
    }

    [Fact]
    public void CalcularCantidadDestino_Calorias_RetornaCantidadCorrecta()
    {
        var origen = new Alimento
        {
            CantidadBase = 100m,
            Calorias = 200m
        };

        var destino = new Alimento
        {
            CantidadBase = 100m,
            Calorias = 100m
        };

        var resultado = CalculadoraEquivalencias.CalcularCantidadDestino(
            150m,
            origen,
            destino,
            CriterioEquivalencia.Calorias
        );

        Assert.Equal(300m, resultado);
    }

    // ==========================================
    // VALIDACIONES DE CANTIDAD
    // ==========================================

    [Theory]
    [InlineData(0)]
    [InlineData(-10)]
    public void CalcularCantidadDestino_CantidadInvalida_LanzaExcepcion(
        int cantidad)
    {
        var origen = CrearAlimentoValido();
        var destino = CrearAlimentoValido();

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            CalculadoraEquivalencias.CalcularCantidadDestino(
                cantidad,
                origen,
                destino,
                CriterioEquivalencia.Proteinas
            )
        );
    }

    // ==========================================
    // VALIDACIONES DE ALIMENTOS
    // ==========================================

    [Fact]
    public void CalcularCantidadDestino_OrigenNulo_LanzaExcepcion()
    {
        Assert.Throws<ArgumentNullException>(() =>
            CalculadoraEquivalencias.CalcularCantidadDestino(
                100m,
                null!,
                CrearAlimentoValido(),
                CriterioEquivalencia.Proteinas
            )
        );
    }

    [Fact]
    public void CalcularCantidadDestino_DestinoNulo_LanzaExcepcion()
    {
        Assert.Throws<ArgumentNullException>(() =>
            CalculadoraEquivalencias.CalcularCantidadDestino(
                100m,
                CrearAlimentoValido(),
                null!,
                CriterioEquivalencia.Proteinas
            )
        );
    }

    // ==========================================
    // VALIDACIONES DE CANTIDAD BASE
    // ==========================================

    [Theory]
    [InlineData(0)]
    [InlineData(-100)]
    public void CalcularCantidadDestino_BaseOrigenInvalida_LanzaExcepcion(
        int cantidadBase)
    {
        var origen = CrearAlimentoValido();
        var destino = CrearAlimentoValido();

        origen.CantidadBase = cantidadBase;

        Assert.Throws<ArgumentException>(() =>
            CalculadoraEquivalencias.CalcularCantidadDestino(
                100m,
                origen,
                destino,
                CriterioEquivalencia.Proteinas
            )
        );
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-100)]
    public void CalcularCantidadDestino_BaseDestinoInvalida_LanzaExcepcion(
        int cantidadBase)
    {
        var origen = CrearAlimentoValido();
        var destino = CrearAlimentoValido();

        destino.CantidadBase = cantidadBase;

        Assert.Throws<ArgumentException>(() =>
            CalculadoraEquivalencias.CalcularCantidadDestino(
                100m,
                origen,
                destino,
                CriterioEquivalencia.Proteinas
            )
        );
    }

    // ==========================================
    // VALIDACIONES DE NUTRIENTES
    // ==========================================

    [Theory]
    [InlineData(0)]
    [InlineData(-10)]
    [InlineData(null)]
    public void CalcularCantidadDestino_NutrienteOrigenInvalido_LanzaExcepcion(
        int? nutriente)
    {
        var origen = CrearAlimentoValido();
        var destino = CrearAlimentoValido();

        origen.Proteinas = nutriente;

        Assert.Throws<InvalidOperationException>(() =>
            CalculadoraEquivalencias.CalcularCantidadDestino(
                100m,
                origen,
                destino,
                CriterioEquivalencia.Proteinas
            )
        );
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-10)]
    [InlineData(null)]
    public void CalcularCantidadDestino_NutrienteDestinoInvalido_LanzaExcepcion(
        int? nutriente)
    {
        var origen = CrearAlimentoValido();
        var destino = CrearAlimentoValido();

        destino.Proteinas = nutriente;

        Assert.Throws<InvalidOperationException>(() =>
            CalculadoraEquivalencias.CalcularCantidadDestino(
                100m,
                origen,
                destino,
                CriterioEquivalencia.Proteinas
            )
        );
    }

    // ==========================================
    // VALIDACION DEL CRITERIO
    // ==========================================

    [Fact]
    public void CalcularCantidadDestino_CriterioInvalido_LanzaExcepcion()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            CalculadoraEquivalencias.CalcularCantidadDestino(
                100m,
                CrearAlimentoValido(),
                CrearAlimentoValido(),
                (CriterioEquivalencia)999
            )
        );
    }

    // ==========================================
    // REDONDEO DECIMAL
    // ==========================================

    [Fact]
    public void CalcularCantidadDestino_RedondeaADosDecimales()
    {
        var origen = CrearAlimentoValido();
        var destino = CrearAlimentoValido();

        origen.Proteinas = 10m;
        destino.Proteinas = 30m;

        var resultado = CalculadoraEquivalencias.CalcularCantidadDestino(
            100m,
            origen,
            destino,
            CriterioEquivalencia.Proteinas
        );

        Assert.Equal(33.33m, resultado);
    }

    // ==========================================
    // METODO ANTERIOR DE EQUIVALENCIAS
    // ==========================================

    [Theory]
    [InlineData(100, 50, 200, 400)]
    [InlineData(50, 100, 200, 100)]
    public void CalcularCantidadDestino_EquivalenciaManual_RetornaCantidadCorrecta(
        int cantidadOrigen,
        int equivalenteOrigen,
        int equivalenteDestino,
        int esperado)
    {
        var resultado = CalculadoraEquivalencias.CalcularCantidadDestino(
            cantidadOrigen,
            equivalenteOrigen,
            equivalenteDestino
        );

        Assert.Equal((decimal)esperado, resultado);
    }

    [Theory]
    [InlineData(0, 100, 100)]
    [InlineData(100, 0, 100)]
    [InlineData(100, 100, 0)]
    public void CalcularCantidadDestino_EquivalenciaManualInvalida_LanzaExcepcion(
        int cantidadOrigen,
        int equivalenteOrigen,
        int equivalenteDestino)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            CalculadoraEquivalencias.CalcularCantidadDestino(
                cantidadOrigen,
                equivalenteOrigen,
                equivalenteDestino
            )
        );
    }

    // ==========================================
    // METODO AUXILIAR
    // ==========================================

    private static Alimento CrearAlimentoValido()
    {
        return new Alimento
        {
            Nombre = "Alimento de prueba",
            CantidadBase = 100m,
            Calorias = 250m,
            Proteinas = 20m,
            Carbohidratos = 30m,
            Grasas = 5m
        };
    }
}