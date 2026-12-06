using NutriApi.Calculos;
using NutriApp.Enums;
using NutriApp.Enums.Alimentos;
using NutriApp.Models.Alimentos;
using NutriApp.Models.Dietas;
using Xunit;

namespace NutriApi.Tests.Calculos;

public class SimuladorSustitucionesNutricionalesTests
{
    // ==========================================
    // VALIDACIONES GENERALES
    // ==========================================

    [Fact]
    public void Calcular_ComidaNula_LanzaExcepcion()
    {
        var excepcion = Assert.Throws<ArgumentNullException>(() =>
            SimuladorSustitucionesNutricionales.Calcular(
                null!,
                Array.Empty<CandidatoSustitucion>()
            )
        );

        Assert.Equal("comida", excepcion.ParamName);
    }

    [Fact]
    public void Calcular_CandidatosNulos_LanzaExcepcion()
    {
        var excepcion = Assert.Throws<ArgumentNullException>(() =>
            SimuladorSustitucionesNutricionales.Calcular(
                CrearComida(CrearItem()),
                null!
            )
        );

        Assert.Equal("candidatos", excepcion.ParamName);
    }

    // ==========================================
    // ESTRUCTURA DE LA COMIDA
    // ==========================================

    [Theory]
    [InlineData("SinSecciones", "no tiene secciones")]
    [InlineData("SinPredeterminada", "exactamente una opción predeterminada")]
    [InlineData("MultiplesPredeterminadas", "exactamente una opción predeterminada")]
    [InlineData("SinAlimentos", "no tiene alimentos")]
    [InlineData("ItemsDuplicados", "ítems duplicados")]
    [InlineData("NutrienteNulo", "están incompletos")]
    [InlineData("UnidadIncompatible", "están incompletos")]
    public void Calcular_EstructuraInvalida_RechazaSimulacion(
        string escenario,
        string motivoEsperado)
    {
        var item = CrearItem();
        var comida = CrearComida(item);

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
                    EsPredeterminada = true
                });
                break;

            case "SinAlimentos":
                opcion.Items.Clear();
                break;

            case "ItemsDuplicados":
                opcion.Items.Add(CrearItem(item.Id));
                break;

            case "NutrienteNulo":
                item.Alimento.Proteinas = null;
                break;

            case "UnidadIncompatible":
                item.UnidadMedida = UnidadMedida.Mililitros;
                break;

            default:
                throw new ArgumentException(nameof(escenario));
        }

        var resultado =
            SimuladorSustitucionesNutricionales.Calcular(
                comida,
                new[]
                {
                    CrearCandidato(item, CrearAlimento(2))
                }
            );

        Assert.False(resultado.EsCalculable);
        Assert.Null(resultado.TotalesActuales);
        Assert.Empty(resultado.Propuestas);

        Assert.Contains(motivoEsperado, resultado.Motivo!);
    }

    // ==========================================
    // CRITERIOS DE EQUIVALENCIA
    // ==========================================

    [Theory]
    [InlineData(CriterioEquivalencia.Calorias)]
    [InlineData(CriterioEquivalencia.Proteinas)]
    [InlineData(CriterioEquivalencia.Carbohidratos)]
    [InlineData(CriterioEquivalencia.Grasas)]
    public void Calcular_CriterioValido_ConservaAporteNutricional(
        CriterioEquivalencia criterio)
    {
        var item = CrearItem();

        var destino = CrearAlimento(2);

        destino.Calorias = 100m;
        destino.Proteinas = 10m;
        destino.Carbohidratos = 15m;
        destino.Grasas = 5m;

        var comida = CrearComida(item);

        var resultado =
            SimuladorSustitucionesNutricionales.Calcular(
                comida,
                new[]
                {
                    CrearCandidato(item, destino, criterio)
                }
            );

        Assert.True(resultado.EsCalculable);
        Assert.Null(resultado.Motivo);

        var propuesta = Assert.Single(resultado.Propuestas);

        Assert.Equal(
            criterio.ToString(),
            propuesta.Criterio
        );

        Assert.Equal(200m, propuesta.CantidadTeoricaDestino);
        Assert.Equal(200m, propuesta.CantidadSugerida);
        Assert.Equal(0m, propuesta.DesviacionCriterioPorcentaje);

        Assert.Equal(200m, propuesta.TotalesSimulados.Calorias);
        Assert.Equal(20m, propuesta.TotalesSimulados.Proteinas);
        Assert.Equal(30m, propuesta.TotalesSimulados.Carbohidratos);
        Assert.Equal(10m, propuesta.TotalesSimulados.Grasas);

        Assert.Empty(propuesta.Advertencias);
    }

    // ==========================================
    // RECALCULO DE LA COMIDA
    // ==========================================

    [Fact]
    public void Calcular_SustitucionValida_RecalculaSoloAlimentoSeleccionado()
    {
        var item = CrearItem();

        var otroItem = CrearItem(10);
        otroItem.Cantidad = 50m;

        var destino = CrearAlimento(2);

        destino.Nombre = "Alimento sustituto";
        destino.Calorias = 150m;
        destino.Carbohidratos = 10m;
        destino.Grasas = 5m;

        var comida = CrearComida(item, otroItem);

        comida.ObjetivoCalorias = 250m;
        comida.ObjetivoProteinas = 30m;

        var resultado =
            SimuladorSustitucionesNutricionales.Calcular(
                comida,
                new[]
                {
                    CrearCandidato(item, destino)
                }
            );

        Assert.True(resultado.EsCalculable);

        Assert.Equal(comida.Id, resultado.ComidaId);
        Assert.Equal(comida.DietaId, resultado.DietaId);
        Assert.Equal(comida.Nombre, resultado.NombreComida);

        Assert.Equal(300m, resultado.TotalesActuales!.Calorias);
        Assert.Equal(30m, resultado.TotalesActuales.Proteinas);
        Assert.Equal(45m, resultado.TotalesActuales.Carbohidratos);
        Assert.Equal(15m, resultado.TotalesActuales.Grasas);

        var propuesta = Assert.Single(resultado.Propuestas);

        Assert.Equal(item.Id, propuesta.ItemOrigenId);
        Assert.Equal(item.Alimento.Id, propuesta.AlimentoOrigenId);
        Assert.Equal(item.Alimento.Nombre, propuesta.NombreOrigen);

        Assert.Equal(destino.Id, propuesta.AlimentoDestinoId);
        Assert.Equal(destino.Nombre, propuesta.NombreDestino);

        Assert.Equal(100m, propuesta.CantidadOrigen);
        Assert.Equal(100m, propuesta.CantidadSugerida);

        Assert.Equal("Gramos", propuesta.UnidadOrigen);
        Assert.Equal("Gramos", propuesta.UnidadDestino);

        Assert.Equal(7, propuesta.GrupoEquivalenciaId);
        Assert.Equal("Proteinas", propuesta.Criterio);

        Assert.Equal(250m, propuesta.TotalesSimulados.Calorias);
        Assert.Equal(30m, propuesta.TotalesSimulados.Proteinas);
        Assert.Equal(25m, propuesta.TotalesSimulados.Carbohidratos);
        Assert.Equal(10m, propuesta.TotalesSimulados.Grasas);

        Assert.Equal("Mejora", propuesta.EstadoBalance);

        Assert.Equal<decimal?>(
            0.16666667m,
            propuesta.MejoraPuntaje
        );

        Assert.Equal(4, propuesta.Impactos.Count);

        var impactoCalorias = Assert.Single(
            propuesta.Impactos.Where(i => i.Nutriente == "Calorias")
        );

        Assert.Equal("Mejora", impactoCalorias.Estado);

        Assert.Equal<decimal?>(
            50m,
            impactoCalorias.DiferenciaAnterior
        );

        Assert.Equal<decimal?>(
            0m,
            impactoCalorias.DiferenciaSimulada
        );

        var impactoProteinas = Assert.Single(
            propuesta.Impactos.Where(i => i.Nutriente == "Proteinas")
        );

        Assert.Equal("SinCambio", impactoProteinas.Estado);

        Assert.Equal(100m, item.Cantidad);
        Assert.Equal(50m, otroItem.Cantidad);

        Assert.Equal(1, item.Alimento.Id);
        Assert.Equal(200m, item.Alimento.Calorias!.Value);
    }

    // ==========================================
    // ESTADOS DEL BALANCE
    // ==========================================

    [Theory]
    [InlineData(150, true, "Mejora", 25)]
    [InlineData(250, true, "Empeora", -25)]
    [InlineData(200, true, "SinCambio", 0)]
    [InlineData(150, false, "SinObjetivos", null)]
    public void Calcular_DiferentesResultados_ClasificaBalance(
        int caloriasDestino,
        bool tieneObjetivos,
        string estadoEsperado,
        int? mejoraCentesimas)
    {
        var item = CrearItem();

        var destino = CrearAlimento(2);
        destino.Calorias = caloriasDestino;

        var comida = CrearComida(item);

        comida.ObjetivoCalorias =
            tieneObjetivos ? 150m : null;

        var resultado =
            SimuladorSustitucionesNutricionales.Calcular(
                comida,
                new[]
                {
                    CrearCandidato(item, destino)
                }
            );

        Assert.True(resultado.EsCalculable);

        var propuesta = Assert.Single(resultado.Propuestas);

        Assert.Equal(estadoEsperado, propuesta.EstadoBalance);

        Assert.Equal(
            mejoraCentesimas.HasValue
                ? mejoraCentesimas.Value / 100m
                : (decimal?)null,
            propuesta.MejoraPuntaje
        );

        var impacto = Assert.Single(
            propuesta.Impactos.Where(i => i.Nutriente == "Calorias")
        );

        if (tieneObjetivos)
        {
            Assert.Equal(estadoEsperado, impacto.Estado);

            Assert.Equal<decimal?>(
                50m,
                impacto.DiferenciaAnterior
            );

            Assert.Equal<decimal?>(
                caloriasDestino - 150m,
                impacto.DiferenciaSimulada
            );
        }
        else
        {
            Assert.Equal("SinObjetivo", impacto.Estado);
            Assert.Null(impacto.Objetivo);
            Assert.Null(impacto.DiferenciaAnterior);
            Assert.Null(impacto.DiferenciaSimulada);
        }

        if (estadoEsperado == "Empeora")
        {
            var advertencia = Assert.Single(propuesta.Advertencias);

            Assert.Contains(
                "empeora el balance global",
                advertencia
            );
        }
        else
        {
            Assert.Empty(propuesta.Advertencias);
        }
    }

    // ==========================================
    // DESVIACION DEL CRITERIO
    // ==========================================

    [Theory]
    [InlineData(82, 250, false)]
    [InlineData(84, 500, false)]
    [InlineData(86, 750, true)]
    public void Calcular_RedondeoCantidad_EvaluaDesviacion(
        int proteinasDestino,
        int desviacionCentesimas,
        bool generaAdvertencia)
    {
        var item = CrearItem();

        var destino = CrearAlimento(2);

        destino.Proteinas = proteinasDestino;

        var resultado =
            SimuladorSustitucionesNutricionales.Calcular(
                CrearComida(item),
                new[]
                {
                    CrearCandidato(item, destino)
                }
            );

        var propuesta = Assert.Single(resultado.Propuestas);

        Assert.Equal(25m, propuesta.CantidadSugerida);

        Assert.Equal(
            desviacionCentesimas / 100m,
            propuesta.DesviacionCriterioPorcentaje
        );

        if (generaAdvertencia)
        {
            var advertencia = Assert.Single(propuesta.Advertencias);

            Assert.Contains(
                "superior al 5%",
                advertencia
            );
        }
        else
        {
            Assert.Empty(propuesta.Advertencias);
        }
    }

    // ==========================================
    // REDONDEO SEGUN UNIDAD
    // ==========================================

    [Theory]
    [InlineData(UnidadMedida.Gramos, 1250, 1500)]
    [InlineData(UnidadMedida.Mililitros, 12500, 15000)]
    [InlineData(UnidadMedida.Unidad, 250, 300)]
    [InlineData(UnidadMedida.Porcion, 125, 150)]
    public void Calcular_UnidadDestino_AjustaCantidadPractica(
        UnidadMedida unidad,
        int teoricaCentesimas,
        int esperadaCentesimas)
    {
        var item = CrearItem();

        var destino = CrearAlimento(2);

        destino.UnidadBase = unidad;
        destino.CantidadBase = teoricaCentesimas / 100m;

        var resultado =
            SimuladorSustitucionesNutricionales.Calcular(
                CrearComida(item),
                new[]
                {
                    CrearCandidato(item, destino)
                }
            );

        var propuesta = Assert.Single(resultado.Propuestas);

        Assert.Equal(
            teoricaCentesimas / 100m,
            propuesta.CantidadTeoricaDestino
        );

        Assert.Equal(
            esperadaCentesimas / 100m,
            propuesta.CantidadSugerida
        );

        Assert.Equal(
            unidad.ToString(),
            propuesta.UnidadDestino
        );

        Assert.Equal(20m, propuesta.DesviacionCriterioPorcentaje);

        Assert.Single(propuesta.Advertencias);
    }

    // ==========================================
    // CANDIDATOS INVALIDOS
    // ==========================================

    [Theory]
    [InlineData("ItemNulo")]
    [InlineData("DestinoNulo")]
    [InlineData("ItemAjeno")]
    [InlineData("MismoAlimento")]
    [InlineData("BaseInvalida")]
    [InlineData("NutrienteNulo")]
    [InlineData("NutrienteNegativo")]
    [InlineData("CriterioDestinoCero")]
    [InlineData("CriterioOrigenCero")]
    [InlineData("CriterioInvalido")]
    [InlineData("UnidadNoSoportada")]
    [InlineData("CantidadRedondeadaCero")]
    public void Calcular_CandidatoInvalido_NoGeneraPropuesta(
        string escenario)
    {
        var item = CrearItem();

        var destino = CrearAlimento(2);

        ItemOpcionComida itemCandidato = item;

        var criterio = CriterioEquivalencia.Proteinas;

        switch (escenario)
        {
            case "ItemNulo":
                itemCandidato = null!;
                break;

            case "DestinoNulo":
                destino = null!;
                break;

            case "ItemAjeno":
                itemCandidato = CrearItem(999);
                break;

            case "MismoAlimento":
                destino.Id = item.Alimento.Id;
                break;

            case "BaseInvalida":
                destino.CantidadBase = 0m;
                break;

            case "NutrienteNulo":
                destino.Grasas = null;
                break;

            case "NutrienteNegativo":
                destino.Grasas = -10m;
                break;

            case "CriterioDestinoCero":
                destino.Proteinas = 0m;
                break;

            case "CriterioOrigenCero":
                item.Alimento.Proteinas = 0m;
                break;

            case "CriterioInvalido":
                criterio = (CriterioEquivalencia)999;
                break;

            case "UnidadNoSoportada":
                destino.UnidadBase = (UnidadMedida)999;
                break;

            case "CantidadRedondeadaCero":
                destino.Proteinas = 1000m;
                break;

            default:
                throw new ArgumentException(nameof(escenario));
        }

        var resultado =
            SimuladorSustitucionesNutricionales.Calcular(
                CrearComida(item),
                new[]
                {
                    CrearCandidato(
                        itemCandidato,
                        destino,
                        criterio
                    )
                }
            );

        Assert.True(resultado.EsCalculable);
        Assert.NotNull(resultado.TotalesActuales);
        Assert.Empty(resultado.Propuestas);

        Assert.Contains(
            "No se encontraron sustituciones calculables",
            resultado.Motivo!
        );
    }

    // ==========================================
    // OPCIONES NO PREDETERMINADAS
    // ==========================================

    [Fact]
    public void Calcular_ItemDeOpcionAlternativa_NoLoSimula()
    {
        var item = CrearItem();

        var itemAlternativo = CrearItem(10);

        var comida = CrearComida(item);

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

        var destino = CrearAlimento(2);

        var resultado =
            SimuladorSustitucionesNutricionales.Calcular(
                comida,
                new[]
                {
                    CrearCandidato(itemAlternativo, destino),
                    CrearCandidato(item, destino)
                }
            );

        var propuesta = Assert.Single(resultado.Propuestas);

        Assert.Equal(item.Id, propuesta.ItemOrigenId);
        Assert.Equal(200m, resultado.TotalesActuales!.Calorias);
    }

    // ==========================================
    // ORDENAMIENTO DE PROPUESTAS
    // ==========================================

    [Fact]
    public void Calcular_MultiplesCandidatos_OrdenaPorMejora()
    {
        var item = CrearItem();

        var comida = CrearComida(item);
        comida.ObjetivoCalorias = 100m;

        var mejor = CrearAlimento(2);
        mejor.Calorias = 100m;

        var intermedio = CrearAlimento(3);
        intermedio.Calorias = 150m;

        var peor = CrearAlimento(4);
        peor.Calorias = 250m;

        var resultado =
            SimuladorSustitucionesNutricionales.Calcular(
                comida,
                new[]
                {
                    CrearCandidato(item, peor),
                    CrearCandidato(item, intermedio),
                    CrearCandidato(item, mejor)
                }
            );

        Assert.Equal(
            new[] { 2, 3, 4 },
            resultado.Propuestas
                .Select(p => p.AlimentoDestinoId)
                .ToArray()
        );

        Assert.Equal(
            new decimal?[] { 0.50m, 0.25m, -0.25m },
            resultado.Propuestas
                .Select(p => p.MejoraPuntaje)
                .ToArray()
        );

        Assert.Equal(
            new[] { "Mejora", "Mejora", "Empeora" },
            resultado.Propuestas
                .Select(p => p.EstadoBalance)
                .ToArray()
        );
    }

    [Fact]
    public void Calcular_SinObjetivos_OrdenaPorDesviacionYNombre()
    {
        var item = CrearItem();

        var alfa = CrearAlimento(2);
        alfa.Nombre = "Alfa";

        var zeta = CrearAlimento(3);
        zeta.Nombre = "Zeta";

        var beta = CrearAlimento(4);
        beta.Nombre = "Beta";
        beta.Proteinas = 21m;

        var resultado =
            SimuladorSustitucionesNutricionales.Calcular(
                CrearComida(item),
                new[]
                {
                    CrearCandidato(item, beta),
                    CrearCandidato(item, zeta),
                    CrearCandidato(item, alfa)
                }
            );

        Assert.Equal(
            new[] { "Alfa", "Zeta", "Beta" },
            resultado.Propuestas
                .Select(p => p.NombreDestino)
                .ToArray()
        );

        Assert.Equal(
            new[] { 0m, 0m, 0.25m },
            resultado.Propuestas
                .Select(p => p.DesviacionCriterioPorcentaje)
                .ToArray()
        );

        Assert.All(resultado.Propuestas, propuesta =>
        {
            Assert.Null(propuesta.MejoraPuntaje);
            Assert.Equal("SinObjetivos", propuesta.EstadoBalance);
        });
    }

    // ==========================================
    // DATOS ORIGINALES DE LA COMIDA
    // ==========================================

    [Fact]
    public void Calcular_CandidatoConMismoId_UtilizaItemRealDeComida()
    {
        var itemReal = CrearItem();

        var itemCandidato = CrearItem(itemReal.Id);

        itemCandidato.Cantidad = 999m;
        itemCandidato.Alimento.Calorias = 5000m;

        var resultado =
            SimuladorSustitucionesNutricionales.Calcular(
                CrearComida(itemReal),
                new[]
                {
                    CrearCandidato(
                        itemCandidato,
                        CrearAlimento(2)
                    )
                }
            );

        var propuesta = Assert.Single(resultado.Propuestas);

        Assert.Equal(100m, propuesta.CantidadOrigen);
        Assert.Equal(100m, propuesta.CantidadSugerida);

        Assert.Equal(200m, resultado.TotalesActuales!.Calorias);

        Assert.Equal(
            200m,
            propuesta.TotalesSimulados.Calorias
        );

        Assert.Equal(100m, itemReal.Cantidad);
        Assert.Equal(999m, itemCandidato.Cantidad);
    }

    // ==========================================
    // AUSENCIA DE CANDIDATOS
    // ==========================================

    [Fact]
    public void Calcular_SinCandidatos_RetornaTotalesSinPropuestas()
    {
        var resultado =
            SimuladorSustitucionesNutricionales.Calcular(
                CrearComida(CrearItem()),
                Array.Empty<CandidatoSustitucion>()
            );

        Assert.True(resultado.EsCalculable);
        Assert.NotNull(resultado.TotalesActuales);
        Assert.Empty(resultado.Propuestas);

        Assert.Equal(
            200m,
            resultado.TotalesActuales!.Calorias
        );

        Assert.Contains(
            "No se encontraron sustituciones calculables",
            resultado.Motivo!
        );
    }

    // ==========================================
    // METODOS AUXILIARES
    // ==========================================

    private static CandidatoSustitucion CrearCandidato(
        ItemOpcionComida item,
        Alimento destino,
        CriterioEquivalencia criterio =
            CriterioEquivalencia.Proteinas)
    {
        return new CandidatoSustitucion(
            item,
            destino,
            7,
            criterio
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

    private static ItemOpcionComida CrearItem(int id = 1)
    {
        return new ItemOpcionComida
        {
            Id = id,
            Cantidad = 100m,
            UnidadMedida = UnidadMedida.Gramos,
            Alimento = CrearAlimento(id)
        };
    }

    private static Alimento CrearAlimento(int id)
    {
        return new Alimento
        {
            Id = id,
            Nombre = $"Alimento {id}",
            CantidadBase = 100m,
            UnidadBase = UnidadMedida.Gramos,

            Calorias = 200m,
            Proteinas = 20m,
            Carbohidratos = 30m,
            Grasas = 10m
        };
    }
}