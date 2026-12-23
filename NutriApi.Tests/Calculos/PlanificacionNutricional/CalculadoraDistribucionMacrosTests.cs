using System.Text.Json;
using NutriApi.Calculos.PlanificacionNutricional;
using static NutriApi.Calculos.PlanificacionNutricional.ModalidadDistribucionMacros;

namespace NutriApi.Tests.Calculos.PlanificacionNutricional;

public sealed class CalculadoraDistribucionMacrosTests
{
    private static readonly ObjetivosDiariosDistribucionMacros Objetivos = new(3000m, 180m, 390m, 80m);

    [Fact]
    public void PorcentajeGeneral_DistribuyeCadaObjetivoYConservaElOrdenDeLasClaves()
    {
        var resultado = Calcular(PorcentajeGeneral, Objetivos, new("borrador:desayuno", 20m), new("Comida a elección", 80m));

        Assert.Equal(EstadoDistribucionMacros.CompletaEquilibrada, resultado.Estado);
        Assert.Equal(Objetivos, resultado.ObjetivosDiariosOriginales);
        Assert.Equal(new AvanceDistribucionPorcentual(100m, 0m, 0m), resultado.PorcentajeGeneral);
        Assert.Equal(3000m, resultado.CaloriasAsignadas.TotalDistribuido);
        Assert.Equal(3000m, resultado.CaloriasDerivadas.TotalDistribuido);
        Assert.Collection(resultado.Comidas,
            desayuno =>
            {
                Assert.Equal("borrador:desayuno", desayuno.Clave);
                Assert.Equal(1, desayuno.Orden);
                Assert.Equal(20m, desayuno.PorcentajeGeneral);
                Assert.Equal(new ValoresMacros(20m, 20m, 20m), desayuno.Porcentajes);
                Assert.Equal(new ValoresMacros(36m, 78m, 16m), desayuno.Gramos);
                Assert.Equal(600m, desayuno.ObjetivoCaloricoKcal);
                Assert.Equal(600m, desayuno.CaloriasDerivadasKcal);
                Assert.True(desayuno.EsCalculoAutomatico);
            },
            otra =>
            {
                Assert.Equal("Comida a elección", otra.Clave);
                Assert.Equal(2, otra.Orden);
            });
    }

    [Fact]
    public void PorcentajeGeneral_PreservaAmbasReferenciasDeEnergia()
    {
        var resultado = Calcular(PorcentajeGeneral, Objetivos with { CaloriasKcal = 3200m }, new("primera", 20m), new("segunda", 80m));

        Assert.Equal(EstadoDistribucionMacros.CompletaConDiferencias, resultado.Estado);
        Assert.Equal(3200m, resultado.CaloriasAsignadas.TotalDistribuido);
        Assert.Equal(3000m, resultado.CaloriasDerivadas.TotalDistribuido);
        Assert.Equal(3000m, resultado.EnergiaDiariaDeMacrosKcal);
        Assert.Equal(-200m, resultado.DiferenciaEnergiaDiariaKcal);
        Assert.Equal(-200m, resultado.CaloriasDerivadas.Diferencia);
        Assert.Equal(200m, resultado.CaloriasDerivadas.Pendiente);
        Assert.Equal(-40m, resultado.Comidas[0].DiferenciaCaloricaKcal);
        Assert.Equal(EstadoDistribucionMacros.CompletaConDiferencias, resultado.Comidas[0].Estado);
    }

    [Fact]
    public void PorcentajesIndependientes_CalculanLosGramosYLaEnergiaDeLosMacros()
    {
        var resultado = Calcular(PorcentajesIndependientes, new(ProteinasG: 200m, CarbohidratosG: 400m, GrasasG: 100m),
            new("preentreno", Porcentajes: new(25m, 30m, 10m)), new("postentreno", Porcentajes: new(75m, 70m, 90m)));

        Assert.Equal(EstadoDistribucionMacros.CompletaEquilibrada, resultado.Estado);
        Assert.Equal(new ValoresMacros(50m, 120m, 10m), resultado.Comidas[0].Gramos);
        Assert.Equal(new ValoresMacros(25m, 30m, 10m), resultado.Comidas[0].Porcentajes);
        Assert.Null(resultado.Comidas[0].ObjetivoCaloricoKcal);
        Assert.Equal(770m, resultado.Comidas[0].CaloriasDerivadasKcal);
        Assert.Equal(3300m, resultado.CaloriasDerivadas.TotalDistribuido);
        Assert.Equal(100m, resultado.PorcentajeProteinas!.PorcentajeInformado);
        Assert.Equal(100m, resultado.PorcentajeCarbohidratos!.PorcentajeInformado);
        Assert.Equal(100m, resultado.PorcentajeGrasas!.PorcentajeInformado);
    }

    [Fact]
    public void PorcentajesIndependientes_DiagnosticanCadaMacroYConservanLosResultadosValidos()
    {
        var resultado = Calcular(PorcentajesIndependientes, Objetivos,
            new("a", Porcentajes: new(30m, 50m, 60m)), new("b", Porcentajes: new(null, 50m, 50m)));

        Assert.Equal(EstadoDistribucionMacros.Invalida, resultado.Estado);
        Assert.Equal(new(CampoDistribucionMacros.Grasas, CodigoErrorDistribucionMacros.PorcentajesExcedidos), Assert.Single(resultado.Errores));
        Assert.Equal(new AvanceDistribucionPorcentual(30m, 70m, 0m), resultado.PorcentajeProteinas);
        Assert.Equal(new AvanceDistribucionPorcentual(110m, 0m, 10m), resultado.PorcentajeGrasas);
        Assert.Equal(54m, resultado.Proteinas.SubtotalParcial);
        Assert.Null(resultado.Proteinas.TotalDistribuido);
        Assert.Null(resultado.Grasas.TotalDistribuido);
        Assert.Equal(88m, resultado.Grasas.SubtotalParcial);
        Assert.Equal(390m, resultado.Carbohidratos.TotalDistribuido);
        Assert.Null(resultado.CaloriasDerivadas.TotalDistribuido);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void PorcentajesConCamposAusentes_PublicanAvanceYValidanSiSeDeclaraCompleta(bool declaradaCompleta, bool invalida)
    {
        var resultado = CalculadoraDistribucionMacros.Calcular(new(PorcentajeGeneral, [new("a", 20m), new("b")], Objetivos, declaradaCompleta));

        Assert.Equal(invalida ? EstadoDistribucionMacros.Invalida : EstadoDistribucionMacros.Incompleta, resultado.Estado);
        Assert.Equal(new AvanceDistribucionPorcentual(20m, 80m, 0m), resultado.PorcentajeGeneral);
        Assert.Equal(600m, resultado.CaloriasAsignadas.SubtotalParcial);
        Assert.Null(resultado.CaloriasAsignadas.TotalDistribuido);
        Assert.Null(resultado.Comidas[1].Gramos.Proteinas);
        Assert.Contains(CampoDistribucionMacros.PorcentajeGeneral, resultado.Comidas[1].DatosFaltantes);
        Assert.Equal(invalida, resultado.Errores.Any(e => e.Codigo == CodigoErrorDistribucionMacros.PorcentajesNoSuman100));
    }

    [Theory]
    [InlineData(20, 60, false)]
    [InlineData(75, 30, true)]
    public void PorcentajesInformadosConSumaDistintaDe100_InformanElSubtotalSinNormalizar(int primero, int segundo, bool excedido)
    {
        var resultado = Calcular(PorcentajeGeneral, Objetivos, new("a", primero), new("b", segundo));

        Assert.Equal(EstadoDistribucionMacros.Invalida, resultado.Estado);
        Assert.Equal(excedido ? CodigoErrorDistribucionMacros.PorcentajesExcedidos : CodigoErrorDistribucionMacros.PorcentajesNoSuman100,
            Assert.Single(resultado.Errores).Codigo);
        Assert.Equal(30m * (primero + segundo), resultado.CaloriasAsignadas.SubtotalParcial);
        Assert.Null(resultado.CaloriasAsignadas.TotalDistribuido);
        Assert.Null(resultado.CaloriasDerivadas.TotalDistribuido);
    }

    [Fact]
    public void PorcentajeGeneral_UnExcesoEsInvalidoAunqueQuedenComidasSinConfigurar()
    {
        var resultado = Calcular(PorcentajeGeneral, Objetivos, new("a", 70m), new("b", 35m), new("c"));

        Assert.Equal(EstadoDistribucionMacros.Invalida, resultado.Estado);
        Assert.Equal(new AvanceDistribucionPorcentual(105m, 0m, 5m), resultado.PorcentajeGeneral);
        Assert.Equal(CodigoErrorDistribucionMacros.PorcentajesExcedidos, Assert.Single(resultado.Errores).Codigo);
    }

    [Fact]
    public void GramosManuales_InformanPendientesYExcedentesConLaConvencionDeSigno()
    {
        var resultado = Calcular(GramosManuales, Objetivos, new("a", Gramos: new(100m, 200m, 50m)), new("b", Gramos: new(100m, 100m, 30m)));

        Assert.Equal(EstadoDistribucionMacros.CompletaConDiferencias, resultado.Estado);
        Assert.Empty(resultado.Errores);
        Assert.Contains(AdvertenciaDistribucionMacros.DiferenciaRespectoAlObjetivo, resultado.Advertencias);
        Assert.Equal(new(180m, 200m, null, 20m, 0m, 20m, 111.11m, 11.11m, 0m) { TieneDiferenciaReal = true }, resultado.Proteinas);
        Assert.Equal(90m, resultado.Carbohidratos.Pendiente);
        Assert.Equal(-90m, resultado.Carbohidratos.Diferencia);
        Assert.Equal(0m, resultado.Grasas.Diferencia);
        Assert.Equal(2720m, resultado.CaloriasDerivadas.TotalDistribuido);
        Assert.All(resultado.Comidas, comida => Assert.False(comida.EsCalculoAutomatico));
    }

    [Fact]
    public void EdicionParcial_DistingueCerosObjetivosAusentesYCamposSinRegistro()
    {
        var resultado = Calcular(PorcentajeGeneral, new(ProteinasG: 0m, CarbohidratosG: 400m), new("a", 0m), new("b", 100m));
        var manual = Calcular(GramosManuales, null, new("a", Gramos: new(0m, 10m)), new("b"));

        Assert.Equal(EstadoDistribucionMacros.Incompleta, resultado.Estado);
        Assert.Equal(new ValoresMacros(0m, 0m, null), resultado.Comidas[0].Gramos);
        Assert.Equal(0m, resultado.Proteinas.TotalDistribuido);
        Assert.Null(resultado.Proteinas.PorcentajeDistribuido);
        Assert.Null(resultado.CaloriasAsignadas.SubtotalParcial);
        Assert.Null(resultado.CaloriasDerivadas.TotalDistribuido);
        Assert.Equal(1600m, resultado.CaloriasDerivadas.SubtotalParcial);
        Assert.Contains(CampoDistribucionMacros.Grasas, resultado.DatosFaltantes);
        Assert.Equal(0m, manual.Proteinas.SubtotalParcial);
        Assert.Null(manual.Proteinas.TotalDistribuido);
        Assert.Null(manual.Comidas[0].Gramos.Grasas);
        Assert.Equal(40m, manual.Comidas[0].SubtotalCaloriasDerivadasKcal);
        Assert.Null(manual.Comidas[1].SubtotalCaloriasDerivadasKcal);
    }

    [Fact]
    public void GramosManuales_CompletosSinObjetivoProducenTotalSinComparacion()
    {
        var resultado = Calcular(GramosManuales, null, new ConfiguracionDistribucionComida("a", Gramos: new(0m, 0m, 0m)));

        Assert.Equal(EstadoDistribucionMacros.CompletaSinReferencias, resultado.Estado);
        Assert.Equal(0m, resultado.CaloriasDerivadas.TotalDistribuido);
        Assert.Null(resultado.CaloriasDerivadas.Diferencia);
    }

    [Fact]
    public void Restante_CalculaLoQueFaltaYMarcaSoloLaComidaElegidaComoAutomatica()
    {
        var resultado = Calcular(ComidaRestante, Objetivos,
            new("postentreno", EsRestante: true), new("resto del día", Gramos: new(140m, 300m, 60m)));

        Assert.Equal(EstadoDistribucionMacros.CompletaEquilibrada, resultado.Estado);
        Assert.Equal(new ValoresMacros(40m, 90m, 20m), resultado.Comidas[0].Gramos);
        Assert.Equal(700m, resultado.Comidas[0].CaloriasDerivadasKcal);
        Assert.True(resultado.Comidas[0].EsCalculoAutomatico);
        Assert.False(resultado.Comidas[1].EsCalculoAutomatico);
        Assert.Equal(180m, resultado.Proteinas.TotalDistribuido);
        Assert.Equal(390m, resultado.Carbohidratos.TotalDistribuido);
        Assert.Equal(80m, resultado.Grasas.TotalDistribuido);
    }

    [Fact]
    public void Restante_CalculaLosMacrosPosiblesCuandoOtroExcedeLaMeta()
    {
        var resultado = Calcular(ComidaRestante, Objetivos, new("fija", Gramos: new(181m, 390m, 60m)), new("restante", EsRestante: true));

        Assert.Equal(EstadoDistribucionMacros.Invalida, resultado.Estado);
        Assert.Equal(new ValoresMacros(null, 0m, 20m), resultado.Comidas[1].Gramos);
        Assert.Equal(180m, resultado.Comidas[1].SubtotalCaloriasDerivadasKcal);
        Assert.Equal(new(CampoDistribucionMacros.Proteinas, CodigoErrorDistribucionMacros.ObjetivoInsuficienteParaRestante),
            Assert.Single(resultado.Comidas[1].Errores));
    }

    [Fact]
    public void Restante_RequiereUnaComidaSinGramosManuales()
    {
        var ausente = Calcular(ComidaRestante, Objetivos, new ConfiguracionDistribucionComida("a", Gramos: new(0m, 0m, 0m)));
        var multiples = Calcular(ComidaRestante, Objetivos, new("a", EsRestante: true), new("b", EsRestante: true));
        var incompatible = Calcular(ComidaRestante, Objetivos, new ConfiguracionDistribucionComida("a", Gramos: new(0m), EsRestante: true));

        Assert.Equal(EstadoDistribucionMacros.Incompleta, ausente.Estado);
        Assert.Contains(CampoDistribucionMacros.ComidaRestante, ausente.DatosFaltantes);
        Assert.Equal(CodigoErrorDistribucionMacros.MultiplesComidasRestantes, Assert.Single(multiples.Errores).Codigo);
        Assert.Equal(CodigoErrorDistribucionMacros.ParametroIncompatible, Assert.Single(Assert.Single(incompatible.Comidas).Errores).Codigo);
        Assert.Null(Assert.Single(incompatible.Comidas).Gramos.Proteinas);
    }

    [Theory]
    [InlineData(1, 10000, 10000)]
    [InlineData(3, 3334, 3333)]
    [InlineData(5, 2000, 2000)]
    [InlineData(6, 1667, 1666)]
    [InlineData(7, 1429, 1428)]
    public void Equitativa_ConservaLasMetasYDesempataPorOrden(int cantidad, int primeraEnCentesimos, int ultimaEnCentesimos)
    {
        var comidas = Enumerable.Range(1, cantidad).Reverse().Select(i => new ConfiguracionDistribucionComida($"temporal:{i}")).ToArray();
        var resultado = Calcular(Equitativa, new(3000m, 100m, 425m, 100m), comidas);

        Assert.Equal(EstadoDistribucionMacros.CompletaEquilibrada, resultado.Estado);
        Assert.Equal(comidas.Select(c => c.Clave), resultado.Comidas.Select(c => c.Clave));
        Assert.Equal(Enumerable.Range(1, cantidad), resultado.Comidas.Select(c => c.Orden));
        Assert.Equal(primeraEnCentesimos / 100m, resultado.Comidas[0].Gramos.Proteinas);
        Assert.Equal(ultimaEnCentesimos / 100m, resultado.Comidas[^1].Gramos.Proteinas);
        Assert.Equal(100m, resultado.Comidas.Sum(c => c.Gramos.Proteinas));
        Assert.Equal(425m, resultado.Comidas.Sum(c => c.Gramos.Carbohidratos));
        Assert.Equal(100m, resultado.Comidas.Sum(c => c.Gramos.Grasas));
        Assert.Equal(3000m, resultado.Comidas.Sum(c => c.ObjetivoCaloricoKcal));
        Assert.Equal(3000m, resultado.Comidas.Sum(c => c.CaloriasDerivadasKcal));
        if (cantidad == 5) Assert.All(resultado.Comidas, c => Assert.Equal(600m, c.ObjetivoCaloricoKcal));
    }

    [Fact]
    public void LaDistribucionAutomaticaDaElCentesimoAlMayorRestoAunqueEsteUltimo()
    {
        var resultado = Calcular(PorcentajeGeneral, new(ProteinasG: 1m, CarbohidratosG: 0m, GrasasG: 0m),
            new("a", 33.33m), new("b", 33.33m), new("c", 33.34m));

        Assert.Equal(new decimal?[] { .33m, .33m, .34m }, resultado.Comidas.Select(c => c.Gramos.Proteinas));
        Assert.Equal(1m, resultado.Comidas.Sum(c => c.Gramos.Proteinas));
        Assert.Equal(4m, resultado.Comidas.Sum(c => c.CaloriasDerivadasKcal));
    }

    [Fact]
    public void RedondeoManual_YRestanteSinAjustePosible_DistinguenPresentacionDeDiferenciaReal()
    {
        var metas = new ObjetivosDiariosDistribucionMacros(ProteinasG: .01m, CarbohidratosG: 0m, GrasasG: 0m);
        var a = new ConfiguracionDistribucionComida("a", Gramos: new(.005m, 0m, 0m));
        var b = a with { Clave = "b" };
        var manual = Calcular(GramosManuales, metas, a, b);
        var restante = Calcular(ComidaRestante, metas, a, b, new("c", EsRestante: true));

        Assert.Equal(new decimal?[] { .01m, .01m }, manual.Comidas.Select(c => c.Gramos.Proteinas));
        Assert.Equal(new decimal?[] { .01m, .01m, 0m }, restante.Comidas.Select(c => c.Gramos.Proteinas));
        foreach (var resultado in new[] { manual, restante })
        {
            Assert.Equal(EstadoDistribucionMacros.CompletaEquilibrada, resultado.Estado);
            Assert.Equal(.01m, resultado.Proteinas.TotalDistribuido);
            Assert.Equal(0m, resultado.Proteinas.Diferencia);
            Assert.False(resultado.Proteinas.TieneDiferenciaReal);
            Assert.Equal(.01m, resultado.Proteinas.DiferenciaDePresentacion);
            Assert.Contains(AdvertenciaDistribucionMacros.DiferenciaDePresentacion, resultado.Advertencias);
        }
    }

    [Fact]
    public void Restante_SoloAjustaLaComidaAutomaticaCuandoHayResiduoVisible()
    {
        var resultado = Calcular(ComidaRestante, new(ProteinasG: .014m, CarbohidratosG: 0m, GrasasG: 0m),
            new("fija", Gramos: new(.006m, 0m, 0m)), new("restante", EsRestante: true));

        Assert.Equal(.01m, resultado.Comidas[0].Gramos.Proteinas);
        Assert.Equal(0m, resultado.Comidas[1].Gramos.Proteinas);
        Assert.Equal(.01m, resultado.Proteinas.TotalDistribuido);
        Assert.Contains(AdvertenciaDistribucionMacros.AjusteDeRedondeo, resultado.Comidas[1].Advertencias);
    }

    [Fact]
    public void UnaDiferenciaRealInferiorAUnCentesimo_ConservaSuIndicadorAunqueSeMuestreComoCero()
    {
        var resultado = Calcular(GramosManuales, new(ProteinasG: 1m), new ConfiguracionDistribucionComida("a", Gramos: new(1.004m, 0m, 0m)));

        Assert.Equal(0m, resultado.Proteinas.Diferencia);
        Assert.True(resultado.Proteinas.TieneDiferenciaReal);
        Assert.Equal(EstadoDistribucionMacros.CompletaConDiferencias, resultado.Estado);
    }

    [Fact]
    public void ValidaClavesRangosYParametrosIncompatibles()
    {
        var resultado = Calcular(PorcentajeGeneral, Objetivos with { GrasasG = -1m },
            new("repetida", -1m), new("repetida", 101m), new(" ", 0m), new("otra", 0m, Gramos: new(0m)), null);
        var manual = Calcular(GramosManuales, Objetivos, new ConfiguracionDistribucionComida("a", Gramos: new(-1m, 0m, 2m)));

        Assert.Equal(EstadoDistribucionMacros.Invalida, resultado.Estado);
        Assert.Contains(new(CampoDistribucionMacros.Grasas, CodigoErrorDistribucionMacros.ValorNegativo), resultado.Errores);
        foreach (var comida in resultado.Comidas.Take(2))
        {
            Assert.Contains(new(CampoDistribucionMacros.Clave, CodigoErrorDistribucionMacros.ClaveDuplicada), comida.Errores);
            Assert.Contains(new(CampoDistribucionMacros.PorcentajeGeneral, CodigoErrorDistribucionMacros.PorcentajeFueraDeRango), comida.Errores);
        }
        Assert.Contains(CampoDistribucionMacros.Clave, resultado.Comidas[2].DatosFaltantes);
        Assert.Contains(CampoDistribucionMacros.Clave, resultado.Comidas[4].DatosFaltantes);
        Assert.Equal(CodigoErrorDistribucionMacros.ParametroIncompatible, Assert.Single(resultado.Comidas[3].Errores).Codigo);
        Assert.Equal(new(CampoDistribucionMacros.Proteinas, CodigoErrorDistribucionMacros.ValorNegativo), Assert.Single(manual.Comidas[0].Errores));
        Assert.Equal(new ValoresMacros(null, 0m, 2m), manual.Comidas[0].Gramos);
    }

    [Fact]
    public void ValidaColeccionesVaciasLimiteEstructuralYEnumDesconocido()
    {
        var ausente = CalculadoraDistribucionMacros.Calcular(new(Equitativa, null, Objetivos));
        var vacia = Calcular(Equitativa, Objetivos);
        var limite = Calcular(Equitativa, Objetivos, Enumerable.Range(1, 21).Select(i => new ConfiguracionDistribucionComida($"id:{i}")).ToArray());
        var desconocida = Calcular((ModalidadDistribucionMacros)999, Objetivos, new ConfiguracionDistribucionComida("a"));

        Assert.Equal(EstadoDistribucionMacros.Incompleta, ausente.Estado);
        Assert.Equal(CampoDistribucionMacros.Comidas, Assert.Single(ausente.DatosFaltantes));
        Assert.Equal(EstadoDistribucionMacros.Incompleta, vacia.Estado);
        Assert.Null(vacia.CaloriasAsignadas.TotalDistribuido);
        Assert.Equal(CodigoErrorDistribucionMacros.LimiteDeComidas, Assert.Single(limite.Errores).Codigo);
        Assert.Equal(CodigoErrorDistribucionMacros.ModalidadDesconocida, Assert.Single(desconocida.Errores).Codigo);
    }

    [Fact]
    public void ElDesbordamientoAislaElCalculoAfectadoYConservaElSubtotalPosible()
    {
        var resultado = Calcular(GramosManuales, Objetivos,
            new("a", Gramos: new(decimal.MaxValue, 2m, 1m)), new("b", Gramos: new(decimal.MaxValue, 3m, 0m)));
        var automatico = Calcular(PorcentajeGeneral, new(CaloriasKcal: decimal.MaxValue, ProteinasG: 0m, CarbohidratosG: 0m, GrasasG: 0m),
            new ConfiguracionDistribucionComida("a", 100m));

        Assert.Equal(EstadoDistribucionMacros.Invalida, resultado.Estado);
        Assert.Contains(new(CampoDistribucionMacros.Proteinas, CodigoErrorDistribucionMacros.DesbordamientoDecimal), resultado.Errores);
        Assert.Contains(new(CampoDistribucionMacros.Calorias, CodigoErrorDistribucionMacros.DesbordamientoDecimal), resultado.Comidas[0].Errores);
        Assert.Null(resultado.Proteinas.TotalDistribuido);
        Assert.Equal(5m, resultado.Carbohidratos.TotalDistribuido);
        Assert.Equal(29m, resultado.CaloriasDerivadas.SubtotalParcial);
        Assert.Equal(decimal.MaxValue, automatico.CaloriasAsignadas.TotalDistribuido);
    }

    [Fact]
    public void EncadenaLasFasesAnterioresSinRedondearLaReferenciaInterna()
    {
        var calorias = CalculadoraEnergetica.Comparar(new(PesoKg: 100m, KcalPorKgPeso: 30m));
        var objetivo = CalculadoraObjetivoCalorico.Calcular(new(ModalidadObjetivoCalorico.SuperavitAbsoluto,
            MetodoEnergeticoId: "kcal-por-kg-peso", AjusteKcal: .004m), calorias);
        var macros = CalculadoraMacronutrientes.Calcular(new(ObjetivoCaloricoKcal: objetivo.ObjetivoSinRedondearKcal,
            Proteinas: new(ModalidadMacronutriente.GramosAbsolutos, 180.004m),
            Carbohidratos: new(ModalidadMacronutriente.Restante), Grasas: new(ModalidadMacronutriente.GramosAbsolutos, 80m)));
        var metas = ObjetivosDiariosDistribucionMacros.Desde(macros);
        var resultado = Calcular(PorcentajeGeneral, metas, new("borrador:1", 20m), new("borrador:2", 80m));

        Assert.Equal(3000m, objetivo.ObjetivoCaloricoKcal);
        Assert.Equal(3000.004m, metas.CaloriasKcal);
        Assert.Equal(180m, macros.Proteinas.GramosDiarios);
        Assert.Equal(180.004m, metas.ProteinasG);
        Assert.Equal(389.997m, metas.CarbohidratosG);
        Assert.Equal(EstadoDistribucionMacros.CompletaEquilibrada, resultado.Estado);
        Assert.Equal(600m, resultado.Comidas[0].ObjetivoCaloricoKcal);
        Assert.Equal(new ValoresMacros(36m, 78m, 16m), resultado.Comidas[0].Gramos);
    }

    [Fact]
    public void CalcularEsRepetibleYNoModificaLasEntradas()
    {
        var comidas = new ConfiguracionDistribucionComida[] { new("z"), new("a"), new("m") };
        var entrada = new EntradaDistribucionMacros(Equitativa, comidas, Objetivos with { ProteinasG = 100m });
        var original = JsonSerializer.Serialize(entrada);
        var primero = CalculadoraDistribucionMacros.Calcular(entrada);
        var invertido = CalculadoraDistribucionMacros.Calcular(entrada with { Comidas = comidas.Reverse().ToArray() });
        var segundo = CalculadoraDistribucionMacros.Calcular(entrada);

        Assert.Equal(original, JsonSerializer.Serialize(entrada));
        Assert.Equal(JsonSerializer.Serialize(primero), JsonSerializer.Serialize(segundo));
        Assert.Equal("z", primero.Comidas[0].Clave);
        Assert.Equal(33.34m, primero.Comidas[0].Gramos.Proteinas);
        Assert.Equal("m", invertido.Comidas[0].Clave);
        Assert.Equal(33.34m, invertido.Comidas[0].Gramos.Proteinas);
    }

    private static ResultadoDistribucionMacros Calcular(ModalidadDistribucionMacros modalidad, ObjetivosDiariosDistribucionMacros? metas,
        params ConfiguracionDistribucionComida?[] comidas) => CalculadoraDistribucionMacros.Calcular(new(modalidad, comidas, metas));
}
