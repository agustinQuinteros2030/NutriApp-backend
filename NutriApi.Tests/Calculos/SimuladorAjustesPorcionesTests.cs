using NutriApi.Calculos;
using NutriApp.Enums;
using NutriApp.Models.Alimentos;
using NutriApp.Models.Dietas;
using Xunit;

namespace NutriApi.Tests.Calculos;

public class SimuladorAjustesPorcionesTests
{
    // ==========================================
    // VALIDACIONES GENERALES
    // ==========================================

    [Fact]
    public void Calcular_ComidaNula_LanzaExcepcion()
    {
        var excepcion = Assert.Throws<ArgumentNullException>(() =>
            SimuladorAjustesPorciones.Calcular(null!)
        );

        Assert.Equal("comida", excepcion.ParamName);
    }

    [Theory]
    [InlineData("SinSecciones", "no tiene secciones")]
    [InlineData("SinPredeterminada", "no tiene una opción predeterminada")]
    [InlineData("SinAlimentos", "no tiene alimentos")]
    public void Calcular_EstructuraIncompleta_NoGeneraPropuestas(
        string escenario,
        string motivoEsperado)
    {
        var comida = CrearComida(CrearItem());

        var opcion = comida.Secciones.First().Opciones.First();

        switch (escenario)
        {
            case "SinSecciones":
                comida.Secciones.Clear();
                break;

            case "SinPredeterminada":
                opcion.EsPredeterminada = false;
                break;

            case "SinAlimentos":
                opcion.Items.Clear();
                break;

            default:
                throw new ArgumentException(nameof(escenario));
        }

        var resultado =
            SimuladorAjustesPorciones.Calcular(comida);

        Assert.False(resultado.EsCalculable);
        Assert.Null(resultado.TotalesActuales);
        Assert.Empty(resultado.Propuestas);

        Assert.Contains(motivoEsperado, resultado.Motivo!);
    }

    // ==========================================
    // DATOS NUTRICIONALES INVALIDOS
    // ==========================================

    [Theory]
    [InlineData("NutrienteNulo")]
    [InlineData("UnidadIncompatible")]
    [InlineData("CantidadInvalida")]
    [InlineData("CantidadBaseInvalida")]
    [InlineData("AlimentoNulo")]
    public void Calcular_DatosInvalidos_NoPermiteSimulacion(
        string escenario)
    {
        var item = CrearItem();

        switch (escenario)
        {
            case "NutrienteNulo":
                item.Alimento.Proteinas = null;
                break;

            case "UnidadIncompatible":
                item.UnidadMedida = UnidadMedida.Mililitros;
                break;

            case "CantidadInvalida":
                item.Cantidad = 0m;
                break;

            case "CantidadBaseInvalida":
                item.Alimento.CantidadBase = 0m;
                break;

            case "AlimentoNulo":
                item.Alimento = null!;
                break;

            default:
                throw new ArgumentException(nameof(escenario));
        }

        var comida = CrearComida(item);

        var resultado =
            SimuladorAjustesPorciones.Calcular(comida);

        Assert.False(resultado.EsCalculable);
        Assert.Null(resultado.TotalesActuales);
        Assert.Empty(resultado.Propuestas);

        Assert.Contains(
            "faltan datos nutricionales",
            resultado.Motivo!
        );
    }

    // ==========================================
    // OBJETIVOS NUTRICIONALES
    // ==========================================

    [Fact]
    public void Calcular_SinObjetivos_NoGeneraPropuestas()
    {
        var comida = CrearComida(CrearItem());

        comida.ObjetivoCalorias = null;

        var resultado =
            SimuladorAjustesPorciones.Calcular(comida);

        Assert.False(resultado.EsCalculable);
        Assert.NotNull(resultado.TotalesActuales);
        Assert.Empty(resultado.Propuestas);

        Assert.Equal(200m, resultado.TotalesActuales!.Calorias);

        Assert.Contains(
            "al menos un objetivo nutricional",
            resultado.Motivo!
        );
    }

    [Fact]
    public void Calcular_ObjetivosAlcanzados_NoSugiereCambios()
    {
        var comida = CrearComida(CrearItem());

        comida.ObjetivoCalorias = 200m;
        comida.ObjetivoProteinas = 20m;
        comida.ObjetivoCarbohidratos = 30m;
        comida.ObjetivoGrasas = 10m;

        var resultado =
            SimuladorAjustesPorciones.Calcular(comida);

        Assert.True(resultado.EsCalculable);
        Assert.Empty(resultado.Propuestas);

        Assert.Equal<decimal?>(200m, resultado.Objetivos.Calorias);
        Assert.Equal<decimal?>(20m, resultado.Objetivos.Proteinas);
        Assert.Equal<decimal?>(30m, resultado.Objetivos.Carbohidratos);
        Assert.Equal<decimal?>(10m, resultado.Objetivos.Grasas);

        Assert.Contains(
            "coinciden con todos los objetivos",
            resultado.Motivo!
        );
    }

    // ==========================================
    // AUMENTO Y REDUCCION DE PORCIONES
    // ==========================================

    [Theory]
    [InlineData(260, 130)]
    [InlineData(140, 70)]
    public void Calcular_ObjetivoDiferente_SugiereCantidadCorrecta(
        int objetivoCalorico,
        int cantidadEsperada)
    {
        var item = CrearItem();

        var comida = CrearComida(item);

        comida.ObjetivoCalorias = objetivoCalorico;

        var resultado =
            SimuladorAjustesPorciones.Calcular(comida);

        Assert.True(resultado.EsCalculable);
        Assert.Null(resultado.Motivo);

        Assert.Equal(comida.Id, resultado.ComidaId);
        Assert.Equal(comida.DietaId, resultado.DietaId);
        Assert.Equal(comida.Nombre, resultado.NombreComida);

        var propuesta = Assert.Single(resultado.Propuestas);

        Assert.Equal(item.Id, propuesta.ItemId);
        Assert.Equal(item.Alimento.Id, propuesta.AlimentoId);
        Assert.Equal(item.Alimento.Nombre, propuesta.NombreAlimento);

        Assert.Equal(100m, propuesta.CantidadActual);
        Assert.Equal((decimal)cantidadEsperada, propuesta.CantidadSugerida);
        Assert.Equal("Gramos", propuesta.UnidadMedida);

        Assert.Equal(
            (decimal)objetivoCalorico,
            propuesta.TotalesSimulados.Calorias
        );

        decimal factor = cantidadEsperada / 100m;

        Assert.Equal(
            20m * factor,
            propuesta.TotalesSimulados.Proteinas
        );

        Assert.Equal(
            30m * factor,
            propuesta.TotalesSimulados.Carbohidratos
        );

        Assert.Equal(
            10m * factor,
            propuesta.TotalesSimulados.Grasas
        );

        // La simulacion no modifica el alimento original.

        Assert.Equal(100m, item.Cantidad);
        Assert.Equal(200m, resultado.TotalesActuales!.Calorias);
    }

    // ==========================================
    // INCREMENTOS SEGUN UNIDAD
    // ==========================================

    [Theory]
    [InlineData(UnidadMedida.Gramos, 10000, 13000, 500)]
    [InlineData(UnidadMedida.Mililitros, 50000, 65000, 5000)]
    [InlineData(UnidadMedida.Unidad, 100, 150, 50)]
    [InlineData(UnidadMedida.Porcion, 100, 150, 50)]
    public void Calcular_DistintasUnidades_RespetaIncrementos(
        UnidadMedida unidad,
        int cantidadCentesimas,
        int esperadaCentesimas,
        int pasoCentesimas)
    {
        decimal cantidad = cantidadCentesimas / 100m;
        decimal esperada = esperadaCentesimas / 100m;
        decimal paso = pasoCentesimas / 100m;

        var item = CrearItem();

        item.Cantidad = cantidad;
        item.UnidadMedida = unidad;

        item.Alimento.CantidadBase = cantidad;
        item.Alimento.UnidadBase = unidad;

        var comida = CrearComida(item);

        comida.ObjetivoCalorias = 400m;

        var resultado =
            SimuladorAjustesPorciones.Calcular(comida);

        Assert.True(resultado.EsCalculable);

        var propuesta = Assert.Single(resultado.Propuestas);

        Assert.Equal(esperada, propuesta.CantidadSugerida);

        Assert.Equal(
            0m,
            propuesta.CantidadSugerida % paso
        );

        var limiteCambio = Math.Max(
            paso,
            cantidad * 0.30m
        );

        Assert.InRange(
            Math.Abs(propuesta.CantidadSugerida - cantidad),
            0m,
            limiteCambio
        );

        Assert.True(propuesta.CantidadSugerida > 0m);

        Assert.Equal(
            unidad.ToString(),
            propuesta.UnidadMedida
        );

        Assert.Equal(cantidad, item.Cantidad);
    }

    // ==========================================
    // AUSENCIA DE MEJORAS
    // ==========================================

    [Fact]
    public void Calcular_AlimentoSinAporteAlObjetivo_NoGeneraPropuestas()
    {
        var item = CrearItem();

        item.Alimento.Calorias = 0m;

        var comida = CrearComida(item);

        comida.ObjetivoCalorias = 100m;

        var resultado =
            SimuladorAjustesPorciones.Calcular(comida);

        Assert.True(resultado.EsCalculable);
        Assert.Empty(resultado.Propuestas);

        Assert.Equal(
            0m,
            resultado.TotalesActuales!.Calorias
        );

        Assert.Contains(
            "No se encontraron ajustes individuales",
            resultado.Motivo!
        );
    }

    // ==========================================
    // UNIDAD NO SOPORTADA
    // ==========================================

    [Fact]
    public void Calcular_UnidadNoSoportada_NoSugiereCambios()
    {
        var item = CrearItem();

        item.UnidadMedida = (UnidadMedida)999;
        item.Alimento.UnidadBase = (UnidadMedida)999;

        var comida = CrearComida(item);

        var resultado =
            SimuladorAjustesPorciones.Calcular(comida);

        Assert.True(resultado.EsCalculable);
        Assert.Empty(resultado.Propuestas);

        Assert.Contains(
            "No se encontraron ajustes individuales",
            resultado.Motivo!
        );
    }

    // ==========================================
    // OBJETIVOS CONTRAPUESTOS
    // ==========================================

    [Fact]
    public void Calcular_ObjetivosContrapuestos_PriorizaMejoraGlobal()
    {
        var comida = CrearComida(CrearItem());

        comida.ObjetivoCalorias = 260m;
        comida.ObjetivoProteinas = 10m;

        var resultado =
            SimuladorAjustesPorciones.Calcular(comida);

        var propuesta = Assert.Single(resultado.Propuestas);

        Assert.Equal(70m, propuesta.CantidadSugerida);

        Assert.Equal(
            140m,
            propuesta.TotalesSimulados.Calorias
        );

        Assert.Equal(
            14m,
            propuesta.TotalesSimulados.Proteinas
        );

        decimal errorInicial =
            Math.Abs(200m - 260m) / 260m
            + Math.Abs(20m - 10m) / 10m;

        decimal errorFinal =
            Math.Abs(140m - 260m) / 260m
            + Math.Abs(14m - 10m) / 10m;

        Assert.True(errorFinal < errorInicial);
    }

    // ==========================================
    // ORDENAMIENTO Y LIMITE DE PROPUESTAS
    // ==========================================

    [Fact]
    public void Calcular_MultiplesAlimentos_RetornaCincoMejoresPropuestas()
    {
        var items = Enumerable.Range(1, 6)
            .Select(id =>
            {
                var item = CrearItem();

                item.Id = id;
                item.Alimento.Id = id;
                item.Alimento.Calorias = id * 100m;

                return item;
            })
            .ToArray();

        var comida = CrearComida(items);

        comida.ObjetivoCalorias = 4000m;

        var resultado =
            SimuladorAjustesPorciones.Calcular(comida);

        Assert.True(resultado.EsCalculable);
        Assert.Equal(5, resultado.Propuestas.Count);

        Assert.Equal(
            2100m,
            resultado.TotalesActuales!.Calorias
        );

        Assert.Equal(
            new[] { 6, 5, 4, 3, 2 },
            resultado.Propuestas
                .Select(p => p.ItemId)
                .ToArray()
        );

        Assert.Equal(
            new[] { 2280m, 2250m, 2220m, 2190m, 2160m },
            resultado.Propuestas
                .Select(p => p.TotalesSimulados.Calorias)
                .ToArray()
        );

        Assert.All(resultado.Propuestas, propuesta =>
        {
            Assert.Equal(100m, propuesta.CantidadActual);
            Assert.Equal(130m, propuesta.CantidadSugerida);

            Assert.True(
                propuesta.TotalesSimulados.Calorias > 2100m
            );
        });

        Assert.All(items, item =>
            Assert.Equal(100m, item.Cantidad)
        );
    }

    // ==========================================
    // OPCIONES PREDETERMINADAS
    // ==========================================

    [Fact]
    public void Calcular_MultiplesOpciones_SeleccionaPredeterminadaPorOrdenEId()
    {
        var itemSeleccionado = CrearItem();

        itemSeleccionado.Id = 10;

        var comida = CrearComida(itemSeleccionado);

        var seccion = comida.Secciones.First();

        var seleccionada = seccion.Opciones.First();

        seleccionada.Id = 10;
        seleccionada.Orden = 1;

        var otroItem = CrearItem();

        otroItem.Id = 20;
        otroItem.Alimento.Calorias = 1000m;

        var tercerItem = CrearItem();

        tercerItem.Id = 30;
        tercerItem.Alimento.Calorias = 2000m;

        seccion.Opciones.Add(new OpcionSeccionComida
        {
            Id = 20,
            Orden = 1,
            EsPredeterminada = true,
            Items = new List<ItemOpcionComida>
            {
                otroItem
            }
        });

        seccion.Opciones.Add(new OpcionSeccionComida
        {
            Id = 1,
            Orden = 2,
            EsPredeterminada = true,
            Items = new List<ItemOpcionComida>
            {
                tercerItem
            }
        });

        seccion.Opciones.Add(new OpcionSeccionComida
        {
            Id = 2,
            Orden = 0,
            EsPredeterminada = false,
            Items = new List<ItemOpcionComida>
            {
                CrearItem()
            }
        });

        var resultado =
            SimuladorAjustesPorciones.Calcular(comida);

        Assert.Equal(
            200m,
            resultado.TotalesActuales!.Calorias
        );

        var propuesta = Assert.Single(resultado.Propuestas);

        Assert.Equal(10, propuesta.ItemId);
        Assert.Equal(130m, propuesta.CantidadSugerida);
    }

    // ==========================================
    // OBJETIVO IGUAL A CERO
    // ==========================================

    [Fact]
    public void Calcular_ObjetivoCero_NoProduceDivisionPorCero()
    {
        var comida = CrearComida(CrearItem());

        comida.ObjetivoCalorias = 0m;

        var resultado =
            SimuladorAjustesPorciones.Calcular(comida);

        Assert.True(resultado.EsCalculable);

        var propuesta = Assert.Single(resultado.Propuestas);

        Assert.Equal(70m, propuesta.CantidadSugerida);
        Assert.Equal(140m, propuesta.TotalesSimulados.Calorias);
    }

    // ==========================================
    // METODOS AUXILIARES
    // ==========================================

    private static Comida CrearComida(
        params ItemOpcionComida[] items)
    {
        return new Comida
        {
            Id = 1,
            DietaId = 10,
            Nombre = "Almuerzo de prueba",
            Tipo = TipoComida.Almuerzo,

            ObjetivoCalorias = 260m,

            Secciones = new List<SeccionComida>
            {
                new SeccionComida
                {
                    Id = 1,
                    Nombre = "Proteinas",

                    Opciones = new List<OpcionSeccionComida>
                    {
                        new OpcionSeccionComida
                        {
                            Id = 1,
                            EsPredeterminada = true,
                            Items = items.ToList()
                        }
                    }
                }
            }
        };
    }

    private static ItemOpcionComida CrearItem()
    {
        return new ItemOpcionComida
        {
            Id = 1,
            Cantidad = 100m,
            UnidadMedida = UnidadMedida.Gramos,

            Alimento = new Alimento
            {
                Id = 1,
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
}