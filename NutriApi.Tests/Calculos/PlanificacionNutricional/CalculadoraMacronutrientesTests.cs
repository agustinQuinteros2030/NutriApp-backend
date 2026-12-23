using System.Text.Json;
using NutriApi.Calculos.PlanificacionNutricional;

namespace NutriApi.Tests.Calculos.PlanificacionNutricional;

public sealed class CalculadoraMacronutrientesTests
{
    [Fact]
    public void Calcular_GramosPorKg_DevuelveGramosEnergiaYDistribucionDelTotal()
    {
        var resultado = CalculadoraMacronutrientes.Calcular(new(90m, Proteinas: PorKg(2m), Carbohidratos: PorKg(4m), Grasas: PorKg(1m)));

        Assert.True(resultado.EsCompleto);
        Assert.Equal(2970m, resultado.TotalEnergeticoKcal);
        Assert.Null(resultado.SubtotalEnergeticoKcal);
        Assert.Null(resultado.DiferenciaKcal);
        Assert.Equal(new ResultadoMacronutriente(ModalidadMacronutriente.GramosPorKilogramo, 2m, 180m, 2m, 720m, 24.24m, null, true),
            resultado.Proteinas);
        Assert.Equal(360m, resultado.Carbohidratos.GramosDiarios);
        Assert.Equal(90m, resultado.Grasas.GramosDiarios);
        Assert.Equal(810m, resultado.Grasas.EnergiaKcal);
    }

    [Fact]
    public void Calcular_GramosAbsolutosSinPeso_ConservaLosValoresIndicados()
    {
        var resultado = CalculadoraMacronutrientes.Calcular(new(Proteinas: Gramos(150.125m), Carbohidratos: Gramos(250m), Grasas: Gramos(70m)));

        Assert.True(resultado.EsCompleto);
        Assert.Equal(2230.50m, resultado.TotalEnergeticoKcal);
        Assert.Equal(150.125m, resultado.Proteinas.ValorOriginal);
        Assert.Equal(150.13m, resultado.Proteinas.GramosDiarios);
        Assert.Equal(600.50m, resultado.Proteinas.EnergiaKcal);
        Assert.Null(resultado.Proteinas.GramosPorKg);
        Assert.False(resultado.Proteinas.EsCalculoAutomatico);
        Assert.Empty(resultado.DatosFaltantes);
    }

    [Fact]
    public void Calcular_PorcentajesCompletos_DistribuyeElObjetivoConLosFactoresDeCadaMacro()
    {
        var resultado = CalculadoraMacronutrientes.Calcular(new(ObjetivoCaloricoKcal: 3000m,
            Proteinas: Porcentaje(30m), Carbohidratos: Porcentaje(40m), Grasas: Porcentaje(30m)));

        Assert.True(resultado.EsCompleto);
        Assert.Equal(225m, resultado.Proteinas.GramosDiarios);
        Assert.Equal(300m, resultado.Carbohidratos.GramosDiarios);
        Assert.Equal(100m, resultado.Grasas.GramosDiarios);
        Assert.Equal(30m, resultado.Grasas.PorcentajeSobreEnergiaMacros);
        Assert.Equal(30m, resultado.Grasas.PorcentajeSobreObjetivoCalorico);
        Assert.Equal(3000m, resultado.TotalEnergeticoKcal);
        Assert.Equal(0m, resultado.DiferenciaKcal);
        Assert.Empty(resultado.Advertencias);
    }

    [Theory]
    [InlineData("Proteinas", 270)]
    [InlineData("Carbohidratos", 390)]
    [InlineData("Grasas", 120)]
    public void Calcular_CadaMacroPuedeSerElRestante_ConOtrosEnGramosOGramosPorKg(string restante, int gramos)
    {
        var entrada = new EntradaMacronutrientes(90m, 3000m,
            restante == "Proteinas" ? Restante() : PorKg(2m),
            restante == "Carbohidratos" ? Restante() : Gramos(300m),
            restante == "Grasas" ? Restante() : Gramos(80m));
        var resultado = CalculadoraMacronutrientes.Calcular(entrada);
        var calculado = Assert.Single(new[] { resultado.Proteinas, resultado.Carbohidratos, resultado.Grasas },
            macro => macro.Modalidad == ModalidadMacronutriente.Restante);

        Assert.True(resultado.EsCompleto);
        Assert.Equal(gramos, calculado.GramosDiarios);
        Assert.True(calculado.EsCalculoAutomatico);
        Assert.Null(calculado.ValorOriginal);
        Assert.Equal(3000m, resultado.TotalEnergeticoKcal);
        Assert.Equal(0m, resultado.DiferenciaKcal);
    }

    [Fact]
    public void Calcular_RestanteConEnergiaInsuficiente_ConservaLosMacrosIndicados()
    {
        var resultado = CalculadoraMacronutrientes.Calcular(new(ObjetivoCaloricoKcal: 2000m,
            Proteinas: Gramos(300m), Carbohidratos: Restante(), Grasas: Gramos(100m)));

        Assert.Equal(EstadoCalculoMacronutrientes.Invalido, resultado.Estado);
        Assert.Equal(300m, resultado.Proteinas.GramosDiarios);
        Assert.Equal(100m, resultado.Grasas.GramosDiarios);
        Assert.Null(resultado.Carbohidratos.GramosDiarios);
        Assert.Null(resultado.TotalEnergeticoKcal);
        Assert.Equal(2100m, resultado.SubtotalEnergeticoKcal);
        Assert.Equal(new ErrorPlanificacion(CampoPlanificacion.Carbohidratos, CodigoErrorPlanificacion.EnergiaInsuficienteParaRestante),
            Assert.Single(resultado.Errores));
    }

    [Fact]
    public void Calcular_RestanteExactamenteCero_DevuelveCeroComoResultadoDisponible()
    {
        var resultado = CalculadoraMacronutrientes.Calcular(new(ObjetivoCaloricoKcal: 2000m,
            Proteinas: Gramos(275m), Carbohidratos: Restante(), Grasas: Gramos(100m)));

        Assert.True(resultado.EsCompleto);
        Assert.Equal(0m, resultado.Carbohidratos.GramosDiarios);
        Assert.Equal(0m, resultado.Carbohidratos.EnergiaKcal);
        Assert.Equal(0m, resultado.Carbohidratos.PorcentajeSobreObjetivoCalorico);
        Assert.Equal(2000m, resultado.TotalEnergeticoKcal);
    }

    [Theory]
    [InlineData(90)]
    [InlineData(110)]
    public void Calcular_SumaPorcentualInconsistente_MarcaLaDistribucionSinNormalizar(int suma)
    {
        var resultado = CalculadoraMacronutrientes.Calcular(new(ObjetivoCaloricoKcal: 3000m,
            Proteinas: Porcentaje(30m), Carbohidratos: Porcentaje(40m), Grasas: Porcentaje(suma - 70m)));

        Assert.Equal(EstadoCalculoMacronutrientes.Invalido, resultado.Estado);
        Assert.Equal(CodigoErrorPlanificacion.PorcentajesNoSuman100, Assert.Single(resultado.Errores).Codigo);
        Assert.Equal(900m, resultado.Proteinas.EnergiaKcal);
        Assert.Equal(1200m, resultado.Carbohidratos.EnergiaKcal);
        Assert.Equal(suma * 30m, resultado.SubtotalEnergeticoKcal);
        Assert.Null(resultado.TotalEnergeticoKcal);
        Assert.Null(resultado.DiferenciaKcal);
        Assert.Null(resultado.Proteinas.PorcentajeSobreEnergiaMacros);
    }

    [Fact]
    public void Calcular_ParcialDistingueCeroDeAusenciaYNoComparaElSubtotalConLaMeta()
    {
        var resultado = CalculadoraMacronutrientes.Calcular(new(ObjetivoCaloricoKcal: 2000m,
            Proteinas: Gramos(0m), Carbohidratos: Porcentaje(50m), Grasas: Gramos(null)));

        Assert.Equal(EstadoCalculoMacronutrientes.Parcial, resultado.Estado);
        Assert.Equal(0m, resultado.Proteinas.GramosDiarios);
        Assert.Null(resultado.Grasas.GramosDiarios);
        Assert.Equal(CampoPlanificacion.Grasas, Assert.Single(resultado.DatosFaltantes));
        Assert.Equal(250m, resultado.Carbohidratos.GramosDiarios);
        Assert.Null(resultado.Carbohidratos.PorcentajeSobreEnergiaMacros);
        Assert.Equal(50m, resultado.Carbohidratos.PorcentajeSobreObjetivoCalorico);
        Assert.Equal(1000m, resultado.SubtotalEnergeticoKcal);
        Assert.Null(resultado.TotalEnergeticoKcal);
        Assert.Null(resultado.DiferenciaKcal);
        var vacio = CalculadoraMacronutrientes.Calcular(new());
        Assert.Equal(EstadoCalculoMacronutrientes.Incompleto, vacio.Estado);
        Assert.Null(vacio.SubtotalEnergeticoKcal);
    }

    [Fact]
    public void Calcular_TresCerosSonUnTotalCompletoSinDivisionPorCero()
    {
        var resultado = CalculadoraMacronutrientes.Calcular(new(ObjetivoCaloricoKcal: 1500m,
            Proteinas: Gramos(0m), Carbohidratos: Gramos(0m), Grasas: Gramos(0m)));

        Assert.True(resultado.EsCompleto);
        Assert.Equal(0m, resultado.TotalEnergeticoKcal);
        Assert.Null(resultado.Proteinas.PorcentajeSobreEnergiaMacros);
        Assert.Equal(-100m, resultado.DiferenciaPorcentual);
        Assert.Equal(1500m, resultado.EnergiaPendienteKcal);
    }

    [Theory]
    [InlineData(2000, 230, 11.5, 0, 230)]
    [InlineData(2500, -270, -10.8, 270, 0)]
    public void Calcular_DiferenciasConMeta_ConservaElPlanCompletoYSuSigno(
        int objetivo, int diferencia, double porcentaje, int pendiente, int excedente)
    {
        var resultado = CalculadoraMacronutrientes.Calcular(new(ObjetivoCaloricoKcal: objetivo,
            Proteinas: Gramos(150m), Carbohidratos: Gramos(250m), Grasas: Gramos(70m)));

        Assert.True(resultado.EsCompleto);
        Assert.Empty(resultado.Errores);
        Assert.Equal(2230m, resultado.TotalEnergeticoKcal);
        Assert.Equal(diferencia, resultado.DiferenciaKcal);
        Assert.Equal((decimal)porcentaje, resultado.DiferenciaPorcentual);
        Assert.Equal(pendiente, resultado.EnergiaPendienteKcal);
        Assert.Equal(excedente, resultado.EnergiaExcedenteKcal);
        Assert.Contains(AdvertenciaPlanificacion.DiferenciaRespectoAlObjetivo, resultado.Advertencias);
    }

    [Fact]
    public void Calcular_ReferenciasNecesarias_SoloBloqueanLosMacrosDependientes()
    {
        var entrada = new EntradaMacronutrientes(Proteinas: PorKg(2m), Carbohidratos: Porcentaje(35m), Grasas: Gramos(10m));
        var ausentes = CalculadoraMacronutrientes.Calcular(entrada);
        var invalidas = CalculadoraMacronutrientes.Calcular(entrada with { PesoKg = 0m, ObjetivoCaloricoKcal = -1m });

        Assert.Equal(EstadoCalculoMacronutrientes.Parcial, ausentes.Estado);
        Assert.Equal(new[] { CampoPlanificacion.PesoKg, CampoPlanificacion.ObjetivoCaloricoKcal }, ausentes.DatosFaltantes);
        Assert.Equal(90m, ausentes.SubtotalEnergeticoKcal);
        Assert.Equal(EstadoCalculoMacronutrientes.Invalido, invalidas.Estado);
        Assert.Empty(invalidas.DatosFaltantes);
        Assert.Equal(2, invalidas.Errores.Count);
        Assert.All(invalidas.Errores, error => Assert.Equal(CodigoErrorPlanificacion.ValorDebeSerPositivo, error.Codigo));
        Assert.Equal(90m, invalidas.Grasas.EnergiaKcal);
    }

    [Fact]
    public void Calcular_ReferenciasOpcionalesInvalidas_AdvierteSinBloquearGramosAbsolutos()
    {
        var resultado = CalculadoraMacronutrientes.Calcular(new(0m, -1m, Gramos(1m), Gramos(2m), Gramos(3m)));

        Assert.True(resultado.EsCompleto);
        Assert.Null(resultado.Proteinas.GramosPorKg);
        Assert.Null(resultado.ObjetivoCaloricoKcal);
        Assert.Contains(AdvertenciaPlanificacion.PesoOpcionalInvalido, resultado.Advertencias);
        Assert.Contains(AdvertenciaPlanificacion.ObjetivoOpcionalInvalido, resultado.Advertencias);
    }

    [Fact]
    public void Calcular_RechazaNegativosPorcentajesInvalidosYEnumeracionDesconocida()
    {
        var resultado = CalculadoraMacronutrientes.Calcular(new(80m, 2000m, Gramos(-1m), Porcentaje(101m), new((ModalidadMacronutriente)99, 2m)));
        var porKg = CalculadoraMacronutrientes.Calcular(new(80m, 2000m, PorKg(-1m), Porcentaje(-1m), Gramos(2m)));

        Assert.Equal(EstadoCalculoMacronutrientes.Invalido, resultado.Estado);
        Assert.Equal(new[]
        {
            new ErrorPlanificacion(CampoPlanificacion.Proteinas, CodigoErrorPlanificacion.ValorNegativo),
            new ErrorPlanificacion(CampoPlanificacion.Carbohidratos, CodigoErrorPlanificacion.PorcentajeFueraDeRango),
            new ErrorPlanificacion(CampoPlanificacion.Grasas, CodigoErrorPlanificacion.ModalidadDesconocida)
        }, resultado.Errores);
        Assert.Contains(new ErrorPlanificacion(CampoPlanificacion.Proteinas, CodigoErrorPlanificacion.ValorNegativo), porKg.Errores);
        Assert.Contains(new ErrorPlanificacion(CampoPlanificacion.Carbohidratos, CodigoErrorPlanificacion.PorcentajeFueraDeRango), porKg.Errores);
        Assert.Equal(18m, porKg.Grasas.EnergiaKcal);
    }

    [Fact]
    public void Calcular_RechazaRestantesMultiplesPorcentajeFijoYValorManualEnRestante()
    {
        var varios = CalculadoraMacronutrientes.Calcular(new(ObjetivoCaloricoKcal: 2000m,
            Proteinas: Restante(), Carbohidratos: Restante(), Grasas: Gramos(80m)));
        var incompatible = CalculadoraMacronutrientes.Calcular(new(ObjetivoCaloricoKcal: 2000m,
            Proteinas: Porcentaje(30m), Carbohidratos: Restante(), Grasas: Gramos(80m)));
        var conValor = CalculadoraMacronutrientes.Calcular(new(ObjetivoCaloricoKcal: 2000m,
            Proteinas: Gramos(80m), Carbohidratos: new(ModalidadMacronutriente.Restante, 0m), Grasas: Gramos(80m)));

        Assert.Equal(CodigoErrorPlanificacion.MasDeUnMacronutrienteRestante, Assert.Single(varios.Errores).Codigo);
        Assert.Equal(CodigoErrorPlanificacion.ParametroIncompatible, Assert.Single(incompatible.Errores).Codigo);
        Assert.Equal(CodigoErrorPlanificacion.ParametroIncompatible, Assert.Single(conValor.Errores).Codigo);
        Assert.All(new[] { varios, incompatible, conValor }, resultado => Assert.Null(resultado.Carbohidratos.GramosDiarios));
    }

    [Fact]
    public void Calcular_DesbordamientoIndividualODeSuma_ConservaLosValoresRepresentables()
    {
        var individual = CalculadoraMacronutrientes.Calcular(new(Proteinas: Gramos(decimal.MaxValue), Carbohidratos: Gramos(10m)));
        var valor = decimal.MaxValue / 10m;
        var total = CalculadoraMacronutrientes.Calcular(new(Proteinas: Gramos(valor), Carbohidratos: Gramos(valor), Grasas: Gramos(valor)));

        Assert.Equal(decimal.MaxValue, individual.Proteinas.GramosDiarios);
        Assert.Null(individual.Proteinas.EnergiaKcal);
        Assert.Equal(40m, individual.Carbohidratos.EnergiaKcal);
        Assert.Equal(new ErrorPlanificacion(CampoPlanificacion.Proteinas, CodigoErrorPlanificacion.DesbordamientoDecimal),
            Assert.Single(individual.Errores));
        Assert.Null(total.TotalEnergeticoKcal);
        Assert.Equal(EstadoCalculoMacronutrientes.Invalido, total.Estado);
        Assert.NotNull(total.Grasas.EnergiaKcal);
        Assert.Equal(new ErrorPlanificacion(CampoPlanificacion.Distribucion, CodigoErrorPlanificacion.DesbordamientoDecimal),
            Assert.Single(total.Errores));
    }

    [Fact]
    public void Calcular_EvitaDesbordamientoIntermedioYConservaPorcentajesDecimalesPequenios()
    {
        var resultado = CalculadoraMacronutrientes.Calcular(new(ObjetivoCaloricoKcal: decimal.MaxValue,
            Proteinas: Porcentaje(100m), Grasas: Porcentaje(0.0000000000000000000000000001m)));

        Assert.Empty(resultado.Errores);
        Assert.Equal(decimal.MaxValue, resultado.Proteinas.EnergiaKcal);
        Assert.Equal(0.08m, resultado.Grasas.EnergiaKcal);
    }

    [Fact]
    public void Calcular_UsaValoresSinRedondearParaTotalesYSePuedeEncadenarConElObjetivo()
    {
        var objetivo = CalculadoraObjetivoCalorico.Calcular(new(ModalidadObjetivoCalorico.Manual, ObjetivoManualKcal: 1000.004m));
        var entrada = new EntradaMacronutrientes(ObjetivoCaloricoKcal: objetivo.ObjetivoSinRedondearKcal,
            Proteinas: Porcentaje(33.33m), Carbohidratos: Porcentaje(33.33m), Grasas: Porcentaje(33.34m));
        var resultado = CalculadoraMacronutrientes.Calcular(entrada);

        Assert.Equal(37.04m, resultado.Grasas.GramosDiarios);
        Assert.Equal(333.40m, resultado.Grasas.EnergiaKcal);
        Assert.Equal(1000m, resultado.TotalEnergeticoKcal);
        Assert.Equal(0m, resultado.DiferenciaKcal);
        Assert.Equal(JsonSerializer.Serialize(resultado), JsonSerializer.Serialize(CalculadoraMacronutrientes.Calcular(entrada)));
    }

    private static IndicacionMacronutriente Gramos(decimal? valor) => new(ModalidadMacronutriente.GramosAbsolutos, valor);
    private static IndicacionMacronutriente PorKg(decimal valor) => new(ModalidadMacronutriente.GramosPorKilogramo, valor);
    private static IndicacionMacronutriente Porcentaje(decimal valor) => new(ModalidadMacronutriente.Porcentaje, valor);
    private static IndicacionMacronutriente Restante() => new(ModalidadMacronutriente.Restante);
}
