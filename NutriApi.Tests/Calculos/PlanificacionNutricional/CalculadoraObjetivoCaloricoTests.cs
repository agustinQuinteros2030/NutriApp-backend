using System.Text.Json;
using NutriApi.Calculos.PlanificacionNutricional;

namespace NutriApi.Tests.Calculos.PlanificacionNutricional;

public sealed class CalculadoraObjetivoCaloricoTests
{
    [Theory]
    [InlineData("DeficitPorcentual", 15, 2550, -450, -15)]
    [InlineData("SuperavitPorcentual", 10, 3300, 300, 10)]
    [InlineData("DeficitAbsoluto", 500, 2500, -500, -16.67)]
    [InlineData("SuperavitAbsoluto", 250, 3250, 250, 8.33)]
    public void Calcular_Ajustes_DevuelveElObjetivoYLosAjustesConSigno(
        string nombreModalidad, int ajuste, int esperado, int ajusteKcal, double porcentaje)
    {
        var modalidad = Enum.Parse<ModalidadObjetivoCalorico>(nombreModalidad);
        var esPorcentaje = modalidad is ModalidadObjetivoCalorico.DeficitPorcentual or ModalidadObjetivoCalorico.SuperavitPorcentual;
        var entrada = new EntradaObjetivoCalorico(modalidad, GastoDiarioKcal: 3000m,
            AjusteKcal: esPorcentaje ? null : ajuste, AjustePorcentual: esPorcentaje ? ajuste : null);

        var resultado = CalculadoraObjetivoCalorico.Calcular(entrada);

        Assert.True(resultado.Disponible);
        Assert.Equal(modalidad, resultado.Modalidad);
        Assert.Equal(3000m, resultado.GastoDiarioReferenciaKcal);
        Assert.Equal(esperado, resultado.ObjetivoCaloricoKcal);
        Assert.Equal(ajusteKcal, resultado.AjusteAbsolutoEfectivoKcal);
        Assert.Equal((decimal)porcentaje, resultado.AjustePorcentualEfectivo);
        Assert.Empty(resultado.Errores);
    }

    [Fact]
    public void Calcular_MantenimientoYCeroExplicito_DevuelvenElGastoDiario()
    {
        var mantenimiento = CalculadoraObjetivoCalorico.Calcular(new(ModalidadObjetivoCalorico.Mantenimiento, GastoDiarioKcal: 2989.235m));
        var ajusteCero = CalculadoraObjetivoCalorico.Calcular(new(ModalidadObjetivoCalorico.DeficitAbsoluto,
            GastoDiarioKcal: 2989.235m, AjusteKcal: 0m));

        Assert.All(new[] { mantenimiento, ajusteCero }, resultado =>
        {
            Assert.True(resultado.Disponible);
            Assert.Equal(2989.24m, resultado.ObjetivoCaloricoKcal);
            Assert.Equal(2989.235m, resultado.ObjetivoSinRedondearKcal);
            Assert.Equal(0m, resultado.AjusteAbsolutoEfectivoKcal);
            Assert.Equal(0m, resultado.AjustePorcentualEfectivo);
            Assert.Empty(resultado.DatosFaltantes);
        });
    }

    [Fact]
    public void Calcular_Manual_PuedeCalcularSinReferenciaYCompararCuandoExiste()
    {
        var entrada = new EntradaObjetivoCalorico(ModalidadObjetivoCalorico.Manual, ObjetivoManualKcal: 2800m);
        var sinGasto = CalculadoraObjetivoCalorico.Calcular(entrada);
        var conGasto = CalculadoraObjetivoCalorico.Calcular(entrada with { GastoDiarioKcal = 3200m });

        Assert.Equal(2800m, sinGasto.ObjetivoCaloricoKcal);
        Assert.Null(sinGasto.GastoDiarioReferenciaKcal);
        Assert.Null(sinGasto.AjusteAbsolutoEfectivoKcal);
        Assert.Null(sinGasto.AjustePorcentualEfectivo);
        Assert.Empty(sinGasto.DatosFaltantes);
        Assert.Equal(-400m, conGasto.AjusteAbsolutoEfectivoKcal);
        Assert.Equal(-12.5m, conGasto.AjustePorcentualEfectivo);
    }

    [Fact]
    public void Calcular_SeleccionaElMetodoPorId_YNuncaUsaElGastoBasalComoDiario()
    {
        var datos = new EntradaEnergetica(80m, 180m, 30, SexoEcuacionEnergetica.Masculino, FactorActividad: 1.5m, KcalPorKgPeso: 30m);
        var entrada = new EntradaObjetivoCalorico(ModalidadObjetivoCalorico.Mantenimiento, MetodoEnergeticoId: "mifflin-st-jeor");
        var resultado = CalculadoraObjetivoCalorico.Calcular(entrada, CalculadoraEnergetica.Comparar(datos));
        var sinActividad = CalculadoraEnergetica.Comparar(datos with { FactorActividad = null });
        var sinDiario = CalculadoraObjetivoCalorico.Calcular(entrada, sinActividad);
        var manual = CalculadoraObjetivoCalorico.Calcular(entrada with { Modalidad = ModalidadObjetivoCalorico.Manual, ObjetivoManualKcal = 2800m },
            sinActividad);
        var directo = CalculadoraObjetivoCalorico.Calcular(entrada with { MetodoEnergeticoId = "kcal-por-kg-peso" }, sinActividad);

        Assert.Equal("mifflin-st-jeor", resultado.MetodoEnergeticoId);
        Assert.Equal("1990-simplificada", resultado.VersionMetodoEnergetico);
        Assert.Equal(2670m, resultado.GastoDiarioReferenciaKcal);
        Assert.Equal(2670m, resultado.ObjetivoCaloricoKcal);
        Assert.False(sinDiario.Disponible);
        Assert.Null(sinDiario.GastoDiarioReferenciaKcal);
        Assert.Equal(CodigoErrorPlanificacion.GastoDiarioNoDisponible, Assert.Single(sinDiario.Errores).Codigo);
        Assert.Equal(2800m, manual.ObjetivoCaloricoKcal);
        Assert.Contains(AdvertenciaPlanificacion.ReferenciaEnergeticaNoDisponible, manual.Advertencias);
        Assert.Equal(2400m, directo.ObjetivoCaloricoKcal);
    }

    [Fact]
    public void Calcular_DatosFaltantesYNumerosInvalidos_TienenDiagnosticosDistintos()
    {
        var ausentes = CalculadoraObjetivoCalorico.Calcular(new(ModalidadObjetivoCalorico.DeficitPorcentual));
        var invalido = CalculadoraObjetivoCalorico.Calcular(new(ModalidadObjetivoCalorico.DeficitPorcentual, GastoDiarioKcal: 0m, AjustePorcentual: -1m));

        Assert.False(ausentes.Disponible);
        Assert.Equal(new[] { CampoPlanificacion.GastoDiarioKcal, CampoPlanificacion.AjustePorcentual }, ausentes.DatosFaltantes);
        Assert.Empty(ausentes.Errores);
        Assert.Empty(invalido.DatosFaltantes);
        Assert.Contains(new ErrorPlanificacion(CampoPlanificacion.GastoDiarioKcal, CodigoErrorPlanificacion.ValorDebeSerPositivo), invalido.Errores);
        Assert.Contains(new ErrorPlanificacion(CampoPlanificacion.AjustePorcentual, CodigoErrorPlanificacion.ValorNegativo), invalido.Errores);
    }

    [Theory]
    [InlineData(100)]
    [InlineData(101)]
    public void Calcular_DeficitDeCienOMas_RechazaElPorcentaje(int porcentaje)
    {
        var resultado = CalculadoraObjetivoCalorico.Calcular(new(ModalidadObjetivoCalorico.DeficitPorcentual,
            GastoDiarioKcal: 3000m, AjustePorcentual: porcentaje));

        Assert.False(resultado.Disponible);
        Assert.Equal(CodigoErrorPlanificacion.DeficitDebeSerMenorA100, Assert.Single(resultado.Errores).Codigo);
    }

    [Fact]
    public void Calcular_ObjetivoFinalPositivo_RechazaCeroNegativoYPorDebajoDePrecision()
    {
        var entrada = new EntradaObjetivoCalorico(ModalidadObjetivoCalorico.DeficitAbsoluto, GastoDiarioKcal: 100m);
        var cero = CalculadoraObjetivoCalorico.Calcular(entrada with { AjusteKcal = 100m });
        var negativo = CalculadoraObjetivoCalorico.Calcular(entrada with { AjusteKcal = 101m });
        var diminuto = CalculadoraObjetivoCalorico.Calcular(entrada with { AjusteKcal = 99.999m });

        Assert.All(new[] { cero, negativo }, resultado =>
            Assert.Equal(new ErrorPlanificacion(CampoPlanificacion.ObjetivoCaloricoKcal, CodigoErrorPlanificacion.ValorDebeSerPositivo),
                Assert.Single(resultado.Errores)));
        Assert.Equal(CodigoErrorPlanificacion.ObjetivoInferiorALaPrecision, Assert.Single(diminuto.Errores).Codigo);
        Assert.Null(diminuto.ObjetivoSinRedondearKcal);
    }

    [Fact]
    public void Calcular_RechazaModalidadesDesconocidasParametrosIncompatiblesYMetodoInexistente()
    {
        var desconocida = CalculadoraObjetivoCalorico.Calcular(new((ModalidadObjetivoCalorico)99, GastoDiarioKcal: 3000m));
        var incompatible = CalculadoraObjetivoCalorico.Calcular(new(ModalidadObjetivoCalorico.Mantenimiento,
            GastoDiarioKcal: 3000m, MetodoEnergeticoId: "mifflin-st-jeor", AjusteKcal: 0m));
        var inexistente = CalculadoraObjetivoCalorico.Calcular(new(ModalidadObjetivoCalorico.Mantenimiento, MetodoEnergeticoId: "otro"),
            CalculadoraEnergetica.Comparar(new EntradaEnergetica()));

        Assert.Equal(CodigoErrorPlanificacion.ModalidadDesconocida, Assert.Single(desconocida.Errores).Codigo);
        Assert.Equal(2, incompatible.Errores.Count);
        Assert.All(incompatible.Errores, error => Assert.Equal(CodigoErrorPlanificacion.ParametroIncompatible, error.Codigo));
        Assert.Equal(CodigoErrorPlanificacion.MetodoEnergeticoDesconocido, Assert.Single(inexistente.Errores).Codigo);
        Assert.False(inexistente.Disponible);
    }

    [Fact]
    public void Calcular_DesbordamientoDelObjetivoEsErrorYDelPorcentajeEsAdvertencia()
    {
        var desbordado = CalculadoraObjetivoCalorico.Calcular(new(ModalidadObjetivoCalorico.SuperavitAbsoluto,
            GastoDiarioKcal: decimal.MaxValue, AjusteKcal: 1m));
        var porcentaje = CalculadoraObjetivoCalorico.Calcular(new(ModalidadObjetivoCalorico.Manual,
            GastoDiarioKcal: 0.01m, ObjetivoManualKcal: decimal.MaxValue));

        Assert.Equal(CodigoErrorPlanificacion.DesbordamientoDecimal, Assert.Single(desbordado.Errores).Codigo);
        Assert.False(desbordado.Disponible);
        Assert.True(porcentaje.Disponible);
        Assert.Null(porcentaje.AjustePorcentualEfectivo);
        Assert.Contains(AdvertenciaPlanificacion.IndicadorFueraDeRangoDecimal, porcentaje.Advertencias);
    }

    [Fact]
    public void Calcular_EsRepetibleYRedondeaSinAlterarElCalculoDelAjuste()
    {
        var entrada = new EntradaObjetivoCalorico(ModalidadObjetivoCalorico.SuperavitPorcentual,
            GastoDiarioKcal: 100.005m, AjustePorcentual: 10m);
        var primero = CalculadoraObjetivoCalorico.Calcular(entrada);
        _ = CalculadoraObjetivoCalorico.Calcular(new(ModalidadObjetivoCalorico.Manual));
        var segundo = CalculadoraObjetivoCalorico.Calcular(entrada);

        Assert.Equal(100.01m, primero.GastoDiarioReferenciaKcal);
        Assert.Equal(110.0055m, primero.ObjetivoSinRedondearKcal);
        Assert.Equal(110.01m, primero.ObjetivoCaloricoKcal);
        Assert.Equal(10m, primero.AjusteAbsolutoEfectivoKcal);
        Assert.Equal(10m, primero.AjustePorcentualEfectivo);
        Assert.Equal(JsonSerializer.Serialize(primero), JsonSerializer.Serialize(segundo));
    }
}
