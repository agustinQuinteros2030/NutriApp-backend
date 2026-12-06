using NutriApi.Calculos;
using NutriApi.DTOs.Dietas;
using NutriApp.Enums;
using NutriApp.Models.Alimentos;
using NutriApp.Models.Dietas;
using Xunit;

namespace NutriApi.Tests.Calculos;

public class SimuladorAjustesPorcionesV2Tests
{
    // ==========================================
    // VALIDACIONES GENERALES
    // ==========================================

    [Fact]
    public void Calcular_ComidaNula_LanzaExcepcion()
    {
        var excepcion = Assert.Throws<ArgumentNullException>(() =>
            SimuladorAjustesPorcionesV2.Calcular(
                null!,
                PrioridadAjusteNutricional.Equilibrado
            )
        );

        Assert.Equal("comida", excepcion.ParamName);
    }

    [Fact]
    public void Calcular_PrioridadInvalida_LanzaExcepcion()
    {
        var comida = CrearComida(CrearItem());

        var excepcion = Assert.Throws<ArgumentOutOfRangeException>(() =>
            SimuladorAjustesPorcionesV2.Calcular(
                comida,
                (PrioridadAjusteNutricional)999
            )
        );

        Assert.Equal("prioridad", excepcion.ParamName);
    }

    // ==========================================
    // ESTRUCTURA DE LA COMIDA
    // ==========================================

    [Theory]
    [InlineData("SinSecciones", "no tiene secciones")]
    [InlineData("SinPredeterminada", "exactamente una opción predeterminada")]
    [InlineData("MultiplesPredeterminadas", "exactamente una opción predeterminada")]
    [InlineData("SinAlimentos", "no tiene alimentos")]
    public void Calcular_EstructuraInvalida_RechazaSimulacion(
        string escenario,
        string motivoEsperado)
    {
        var comida = CrearComida(CrearItem());

        var seccion = comida.Secciones.First();
        var opcion = seccion.Opciones.First();

        switch (escenario)
        {
            case "SinSecciones":
                comida.Secciones.Clear();
                break;

            case "SinPredeterminada":
                opcion.EsPredeterminada = false;
                break;

            case "MultiplesPredeterminadas":
                seccion.Opciones.Add(new OpcionSeccionComida
                {
                    Id = 2,
                    EsPredeterminada = true,
                    Items = new List<ItemOpcionComida>
                    {
                        CrearItem()
                    }
                });
                break;

            case "SinAlimentos":
                opcion.Items.Clear();
                break;

            default:
                throw new ArgumentException(nameof(escenario));
        }

        var resultado = Calcular(comida);

        Assert.False(resultado.EsCalculable);
        Assert.Null(resultado.TotalesActuales);
        Assert.Empty(resultado.Propuestas);

        Assert.Contains(motivoEsperado, resultado.Motivo!);
    }

    // ==========================================
    // INFORMACION NUTRICIONAL INVALIDA
    // ==========================================

    [Theory]
    [InlineData("NutrienteNulo")]
    [InlineData("UnidadIncompatible")]
    [InlineData("CantidadInvalida")]
    [InlineData("CantidadBaseInvalida")]
    [InlineData("AlimentoNulo")]
    public void Calcular_DatosInvalidos_RechazaSimulacion(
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

        var resultado = Calcular(CrearComida(item));

        Assert.False(resultado.EsCalculable);
        Assert.Null(resultado.TotalesActuales);
        Assert.Empty(resultado.Propuestas);

        Assert.Contains(
            "datos nutricionales están incompletos",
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

        var resultado = Calcular(comida);

        Assert.False(resultado.EsCalculable);
        Assert.NotNull(resultado.TotalesActuales);
        Assert.Empty(resultado.Propuestas);

        Assert.Equal(
            200m,
            resultado.TotalesActuales!.Calorias
        );

        Assert.Contains(
            "al menos un objetivo",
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

        var resultado = Calcular(comida);

        Assert.True(resultado.EsCalculable);
        Assert.Empty(resultado.Propuestas);

        Assert.Contains(
            "coinciden con todos los objetivos",
            resultado.Motivo!
        );
    }

    // ==========================================
    // PRIORIDADES NUTRICIONALES
    // ==========================================

    [Theory]
    [InlineData(PrioridadAjusteNutricional.Equilibrado, "Calorias")]
    [InlineData(PrioridadAjusteNutricional.Calorias, "Calorias")]
    [InlineData(PrioridadAjusteNutricional.Proteinas, "Proteinas")]
    [InlineData(PrioridadAjusteNutricional.Carbohidratos, "Carbohidratos")]
    [InlineData(PrioridadAjusteNutricional.Grasas, "Grasas")]
    public void Calcular_PrioridadConfigurada_AplicaPesoCorrectamente(
        PrioridadAjusteNutricional prioridad,
        string nutriente)
    {
        var item = CrearItem();
        var comida = CrearComida(item);

        comida.ObjetivoCalorias = null;

        decimal objetivo = nutriente switch
        {
            "Calorias" => 260m,
            "Proteinas" => 26m,
            "Carbohidratos" => 39m,
            "Grasas" => 13m,

            _ => throw new ArgumentException(nameof(nutriente))
        };

        switch (nutriente)
        {
            case "Calorias":
                comida.ObjetivoCalorias = objetivo;
                break;

            case "Proteinas":
                comida.ObjetivoProteinas = objetivo;
                break;

            case "Carbohidratos":
                comida.ObjetivoCarbohidratos = objetivo;
                break;

            case "Grasas":
                comida.ObjetivoGrasas = objetivo;
                break;
        }

        var resultado = Calcular(comida, prioridad);

        Assert.True(resultado.EsCalculable);
        Assert.Null(resultado.Motivo);

        Assert.Equal(comida.Id, resultado.ComidaId);
        Assert.Equal(comida.DietaId, resultado.DietaId);
        Assert.Equal(comida.Nombre, resultado.NombreComida);

        Assert.Equal(
            prioridad.ToString(),
            resultado.PrioridadAplicada
        );

        var propuesta = Assert.Single(resultado.Propuestas);

        Assert.Equal(item.Id, propuesta.ItemId);
        Assert.Equal(item.Alimento.Id, propuesta.AlimentoId);
        Assert.Equal(item.Alimento.Nombre, propuesta.NombreAlimento);

        Assert.Equal(100m, propuesta.CantidadActual);
        Assert.Equal(130m, propuesta.CantidadSugerida);

        Assert.Equal(260m, propuesta.TotalesSimulados.Calorias);
        Assert.Equal(26m, propuesta.TotalesSimulados.Proteinas);
        Assert.Equal(39m, propuesta.TotalesSimulados.Carbohidratos);
        Assert.Equal(13m, propuesta.TotalesSimulados.Grasas);

        decimal mejoraEsperada =
            prioridad == PrioridadAjusteNutricional.Equilibrado
                ? 0.230769m
                : 0.923077m;

        Assert.Equal(
            mejoraEsperada,
            propuesta.MejoraPuntaje
        );

        Assert.Equal(4, propuesta.Impactos.Count);

        var impacto = Assert.Single(
            propuesta.Impactos.Where(i => i.Nutriente == nutriente)
        );

        Assert.Equal<decimal?>(objetivo, impacto.Objetivo);
        Assert.Equal(objetivo, impacto.Simulado);

        Assert.Equal<decimal?>(0m, impacto.DiferenciaSimulada);
        Assert.Equal("Mejora", impacto.Estado);

        var otrosImpactos = propuesta.Impactos
            .Where(i => i.Nutriente != nutriente)
            .ToList();

        Assert.Equal(3, otrosImpactos.Count);

        Assert.All(otrosImpactos, i =>
        {
            Assert.Null(i.Objetivo);
            Assert.Null(i.DiferenciaAnterior);
            Assert.Null(i.DiferenciaSimulada);
            Assert.Equal("SinObjetivo", i.Estado);
        });

        Assert.Contains("Aumentar", propuesta.Explicacion);

        Assert.Contains(
            prioridad.ToString(),
            propuesta.Explicacion
        );

        Assert.Equal(100m, item.Cantidad);
    }

    // ==========================================
    // OBJETIVOS CONTRAPUESTOS
    // ==========================================

    [Theory]
    [InlineData(PrioridadAjusteNutricional.Equilibrado, 70)]
    [InlineData(PrioridadAjusteNutricional.Calorias, 130)]
    [InlineData(PrioridadAjusteNutricional.Proteinas, 70)]
    public void Calcular_ObjetivosContrapuestos_RespetaPrioridad(
        PrioridadAjusteNutricional prioridad,
        int cantidadEsperada)
    {
        var comida = CrearComida(CrearItem());

        comida.ObjetivoCalorias = 260m;
        comida.ObjetivoProteinas = 10m;

        var resultado = Calcular(comida, prioridad);

        Assert.True(resultado.EsCalculable);

        var propuesta = Assert.Single(resultado.Propuestas);

        Assert.Equal(
            (decimal)cantidadEsperada,
            propuesta.CantidadSugerida
        );

        Assert.True(propuesta.MejoraPuntaje > 0m);

        var calorias = Assert.Single(
            propuesta.Impactos.Where(i => i.Nutriente == "Calorias")
        );

        var proteinas = Assert.Single(
            propuesta.Impactos.Where(i => i.Nutriente == "Proteinas")
        );

        bool aumentaCantidad = cantidadEsperada > 100;

        Assert.Equal(
            aumentaCantidad ? "Mejora" : "Empeora",
            calorias.Estado
        );

        Assert.Equal(
            aumentaCantidad ? "Empeora" : "Mejora",
            proteinas.Estado
        );

        Assert.Equal<decimal?>(-60m, calorias.DiferenciaAnterior);
        Assert.Equal<decimal?>(10m, proteinas.DiferenciaAnterior);

        Assert.Equal<decimal?>(
            aumentaCantidad ? 0m : -120m,
            calorias.DiferenciaSimulada
        );

        Assert.Equal<decimal?>(
            aumentaCantidad ? 16m : 4m,
            proteinas.DiferenciaSimulada
        );

        Assert.Contains(
            aumentaCantidad ? "Aumentar" : "Reducir",
            propuesta.Explicacion
        );
    }

    // ==========================================
    // INCREMENTOS SEGUN UNIDAD
    // ==========================================

    [Theory]
    [InlineData(UnidadMedida.Gramos, 10000, 13000, 500)]
    [InlineData(UnidadMedida.Mililitros, 50000, 65000, 5000)]
    [InlineData(UnidadMedida.Unidad, 400, 500, 100)]
    [InlineData(UnidadMedida.Porcion, 100, 150, 50)]

    [InlineData(UnidadMedida.Gramos, 500, 1000, 500)]
    [InlineData(UnidadMedida.Mililitros, 5000, 10000, 5000)]
    [InlineData(UnidadMedida.Porcion, 50, 100, 50)]
    public void Calcular_DistintasUnidades_RespetaIncrementosYLimites(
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

        var resultado = Calcular(comida);

        Assert.True(resultado.EsCalculable);

        var propuesta = Assert.Single(resultado.Propuestas);

        Assert.Equal(
            esperada,
            propuesta.CantidadSugerida
        );

        Assert.Equal(
            0m,
            propuesta.CantidadSugerida % paso
        );

        decimal limite = unidad == UnidadMedida.Unidad
            ? cantidad * 0.30m
            : Math.Max(paso, cantidad * 0.30m);

        Assert.InRange(
            Math.Abs(propuesta.CantidadSugerida - cantidad),
            0m,
            limite
        );

        Assert.True(propuesta.CantidadSugerida > 0m);
        Assert.True(propuesta.MejoraPuntaje > 0m);

        Assert.Equal(
            unidad.ToString(),
            propuesta.UnidadMedida
        );

        Assert.Equal(cantidad, item.Cantidad);
    }

    // ==========================================
    // RESTRICCIONES DE UNIDADES ENTERAS
    // ==========================================

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void Calcular_UnidadesPequenas_NoSuperaTreintaPorCiento(
        int cantidad)
    {
        var item = CrearItem();

        item.Cantidad = cantidad;
        item.UnidadMedida = UnidadMedida.Unidad;

        item.Alimento.CantidadBase = cantidad;
        item.Alimento.UnidadBase = UnidadMedida.Unidad;

        var comida = CrearComida(item);

        comida.ObjetivoCalorias = 400m;

        var resultado = Calcular(comida);

        Assert.True(resultado.EsCalculable);
        Assert.Empty(resultado.Propuestas);

        Assert.Contains(
            "No se encontraron cambios individuales",
            resultado.Motivo!
        );

        Assert.Equal((decimal)cantidad, item.Cantidad);
    }

    // ==========================================
    // AUSENCIA DE CANDIDATOS VALIDOS
    // ==========================================

    [Theory]
    [InlineData("SinAporteCalorico")]
    [InlineData("UnidadNoSoportada")]
    [InlineData("NutrienteNegativo")]
    public void Calcular_SinCandidatosValidos_NoGeneraPropuestas(
        string escenario)
    {
        var item = CrearItem();

        switch (escenario)
        {
            case "SinAporteCalorico":
                item.Alimento.Calorias = 0m;
                break;

            case "UnidadNoSoportada":
                item.UnidadMedida = (UnidadMedida)999;
                item.Alimento.UnidadBase = (UnidadMedida)999;
                break;

            case "NutrienteNegativo":
                item.Alimento.Proteinas = -10m;
                break;

            default:
                throw new ArgumentException(nameof(escenario));
        }

        var resultado = Calcular(CrearComida(item));

        Assert.True(resultado.EsCalculable);
        Assert.NotNull(resultado.TotalesActuales);
        Assert.Empty(resultado.Propuestas);

        Assert.Contains(
            "No se encontraron cambios individuales",
            resultado.Motivo!
        );
    }

    // ==========================================
    // ORDENAMIENTO Y LIMITE DE PROPUESTAS
    // ==========================================

    [Fact]
    public void Calcular_MultiplesAlimentos_RetornaCincoMejores()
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

        var resultado = Calcular(comida);

        Assert.True(resultado.EsCalculable);
        Assert.Equal(5, resultado.Propuestas.Count);

        Assert.Equal(
            2100m,
            resultado.TotalesActuales!.Calorias
        );

        Assert.Equal(
            new[] { 6, 5, 4, 3, 2 },
            resultado.Propuestas.Select(p => p.ItemId).ToArray()
        );

        Assert.Equal(
            new[] { 2280m, 2250m, 2220m, 2190m, 2160m },
            resultado.Propuestas
                .Select(p => p.TotalesSimulados.Calorias)
                .ToArray()
        );

        Assert.Equal(
            new[]
            {
                0.045m,
                0.0375m,
                0.03m,
                0.0225m,
                0.015m
            },
            resultado.Propuestas
                .Select(p => p.MejoraPuntaje)
                .ToArray()
        );

        Assert.All(resultado.Propuestas, propuesta =>
        {
            Assert.Equal(130m, propuesta.CantidadSugerida);
            Assert.True(propuesta.MejoraPuntaje > 0m);
            Assert.Equal(4, propuesta.Impactos.Count);
        });

        Assert.All(items, item =>
            Assert.Equal(100m, item.Cantidad)
        );
    }

    // ==========================================
    // LIMITE DE EXPLORACION
    // ==========================================

    [Fact]
    public void Calcular_PorcionGrande_LimitaCantidadDeCandidatos()
    {
        var item = CrearItem();

        item.Cantidad = 1000m;
        item.Alimento.CantidadBase = 1000m;

        var comida = CrearComida(item);

        comida.ObjetivoCalorias = 400m;

        var resultado = Calcular(comida);

        var propuesta = Assert.Single(resultado.Propuestas);

        Assert.Equal(
            1100m,
            propuesta.CantidadSugerida
        );

        Assert.Equal(
            220m,
            propuesta.TotalesSimulados.Calorias
        );

        Assert.Equal(1000m, item.Cantidad);
    }

    // ==========================================
    // OPCIONES NO PREDETERMINADAS
    // ==========================================

    [Fact]
    public void Calcular_OpcionesAlternativas_NoLasIncluyeEnSimulacion()
    {
        var itemPredeterminado = CrearItem();

        itemPredeterminado.Id = 10;

        var comida = CrearComida(itemPredeterminado);

        var itemAlternativo = CrearItem();

        itemAlternativo.Id = 20;
        itemAlternativo.Alimento.Calorias = 1000m;

        comida.Secciones.First().Opciones.Add(
            new OpcionSeccionComida
            {
                Id = 2,
                EsPredeterminada = false,

                Items = new List<ItemOpcionComida>
                {
                    itemAlternativo
                }
            }
        );

        var resultado = Calcular(comida);

        Assert.Equal(
            200m,
            resultado.TotalesActuales!.Calorias
        );

        var propuesta = Assert.Single(resultado.Propuestas);

        Assert.Equal(10, propuesta.ItemId);
        Assert.Equal(130m, propuesta.CantidadSugerida);

        Assert.Equal(100m, itemPredeterminado.Cantidad);
        Assert.Equal(100m, itemAlternativo.Cantidad);
    }

    // ==========================================
    // OBJETIVOS EN CERO
    // ==========================================

    [Fact]
    public void Calcular_ObjetivosEnCero_EvitaDivisionPorCero()
    {
        var item = CrearItem();

        item.Alimento.Grasas = 0m;

        var comida = CrearComida(item);

        comida.ObjetivoCalorias = 0m;
        comida.ObjetivoGrasas = 0m;

        var resultado = Calcular(comida);

        Assert.True(resultado.EsCalculable);

        var propuesta = Assert.Single(resultado.Propuestas);

        Assert.Equal(70m, propuesta.CantidadSugerida);
        Assert.Equal(140m, propuesta.TotalesSimulados.Calorias);
        Assert.Equal(0m, propuesta.TotalesSimulados.Grasas);

        Assert.Equal(0.30m, propuesta.MejoraPuntaje);

        var grasas = Assert.Single(
            propuesta.Impactos.Where(i => i.Nutriente == "Grasas")
        );

        Assert.Equal<decimal?>(0m, grasas.Objetivo);
        Assert.Equal<decimal?>(0m, grasas.DiferenciaAnterior);
        Assert.Equal<decimal?>(0m, grasas.DiferenciaSimulada);

        Assert.Equal("SinCambio", grasas.Estado);
    }

    // ==========================================
    // METODOS AUXILIARES
    // ==========================================

    private static SimulacionAjustesPorcionesV2Dto Calcular(
        Comida comida,
        PrioridadAjusteNutricional prioridad =
            PrioridadAjusteNutricional.Equilibrado)
    {
        return SimuladorAjustesPorcionesV2.Calcular(
            comida,
            prioridad
        );
    }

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