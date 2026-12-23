using System.Text.Json;
using NutriApi.Calculos.PlanificacionNutricional;

namespace NutriApi.Tests.Calculos.PlanificacionNutricional;

public sealed class CalculadoraEnergeticaTests
{
    [Theory]
    [InlineData(true, 177350, 185473)]
    [InlineData(false, 160750, 161455)]
    public void Comparar_EcuacionesConSexo_UsaLosCoeficientesPublicados(bool masculino, int mifflinCent, int harrisCent)
    {
        var entrada = EntradaEjemplo() with { Sexo = masculino ? SexoEcuacionEnergetica.Masculino : SexoEcuacionEnergetica.Femenino };
        var resultado = CalculadoraEnergetica.Comparar(entrada);

        var mifflin = Metodo(resultado, "mifflin-st-jeor");
        var harris = Metodo(resultado, "harris-benedict-revisada");
        Assert.Equal(mifflinCent / 100m, mifflin.GastoBaseKcalPorDia);
        Assert.Equal(harrisCent / 100m, harris.GastoBaseKcalPorDia);
        Assert.Equal(TipoEstimacionEnergetica.GastoEnReposo, mifflin.Tipo);
        Assert.Equal(TipoEstimacionEnergetica.GastoEnReposo, harris.Tipo);
        Assert.Equal("1990-simplificada", mifflin.VersionEcuacion);
        Assert.Equal("1984-roza-shizgal", harris.VersionEcuacion);
    }

    [Fact]
    public void Comparar_MasaCunninghamYCoeficientes_DevuelveEstimacionesSeparadas()
    {
        var resultado = CalculadoraEnergetica.Comparar(EntradaEjemplo());

        Assert.Equal(68.14m, CalculadoraEnergetica.CalcularMasaLibreGrasa(82.35m, 17.25m).MasaLibreGrasaKg);
        Assert.Equal(68.14m, resultado.MasaLibreGrasa.MasaLibreGrasaKg);
        var cunningham = Metodo(resultado, "cunningham");
        Assert.Equal(TipoEstimacionEnergetica.GastoBasal, cunningham.Tipo);
        Assert.Equal(1999.18m, cunningham.GastoBaseKcalPorDia);
        Assert.Equal(2748.87m, cunningham.EstimacionDiariaKcal);
        Assert.Equal("1980", cunningham.VersionEcuacion);

        var porPeso = Metodo(resultado, "kcal-por-kg-peso");
        var porMasa = Metodo(resultado, "kcal-por-kg-masa-libre-grasa");
        Assert.Equal(2602.26m, porPeso.EstimacionDiariaKcal);
        Assert.Equal(2538.39m, porMasa.EstimacionDiariaKcal);
        Assert.Equal(31.6m, porPeso.CoeficienteKcalPorKgAplicado);
        Assert.Equal(37.25m, porMasa.CoeficienteKcalPorKgAplicado);
        Assert.All(new[] { porPeso, porMasa }, metodo =>
        {
            Assert.True(metodo.Disponible);
            Assert.Equal(TipoEstimacionEnergetica.DirectaPorKilogramo, metodo.Tipo);
            Assert.Null(metodo.GastoBaseKcalPorDia);
            Assert.Null(metodo.FactorActividadAplicado);
            Assert.Contains(AdvertenciaEnergetica.FactorActividadNoAplica, metodo.Advertencias);
        });
    }

    [Fact]
    public void Comparar_ConActividad_MultiplicaUnaSolaVezElGastoSinRedondear()
    {
        var resultado = CalculadoraEnergetica.Comparar(EntradaEjemplo() with { AlturaCm = 178.401m, FactorActividad = 2m });

        var mifflin = Metodo(resultado, "mifflin-st-jeor");
        Assert.Equal(1773.51m, mifflin.GastoBaseKcalPorDia);
        Assert.Equal(2m, mifflin.FactorActividadAplicado);
        Assert.Equal(3547.01m, mifflin.EstimacionDiariaKcal);
        Assert.Equal(3709.47m, Metodo(resultado, "harris-benedict-revisada").EstimacionDiariaKcal);
        Assert.Equal(3998.36m, Metodo(resultado, "cunningham").EstimacionDiariaKcal);
        Assert.Equal(2602.26m, Metodo(resultado, "kcal-por-kg-peso").EstimacionDiariaKcal);
    }

    [Fact]
    public void Comparar_SinActividad_ConservaBaseYDejaDiarioVacio()
    {
        var resultado = CalculadoraEnergetica.Comparar(EntradaEjemplo() with { FactorActividad = null });

        Assert.All(resultado.Metodos.Take(3), metodo =>
        {
            Assert.True(metodo.Disponible);
            Assert.NotNull(metodo.GastoBaseKcalPorDia);
            Assert.Null(metodo.EstimacionDiariaKcal);
            Assert.Null(metodo.FactorActividadAplicado);
            Assert.Null(metodo.MotivoIndisponibilidad);
            Assert.Equal(MotivoIndisponibilidadEnergetica.FactorActividadNoInformado, metodo.MotivoSinEstimacionDiaria);
        });
        Assert.Equal(2602.26m, Metodo(resultado, "kcal-por-kg-peso").EstimacionDiariaKcal);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-2)]
    public void Comparar_ActividadInvalida_ConservaEstimacionesBasalesYDirectas(int factor)
    {
        var resultado = CalculadoraEnergetica.Comparar(EntradaEjemplo() with { FactorActividad = factor });

        Assert.All(resultado.Metodos.Take(3), metodo =>
        {
            Assert.True(metodo.Disponible);
            Assert.Null(metodo.FactorActividadAplicado);
            Assert.Null(metodo.EstimacionDiariaKcal);
            Assert.Equal(MotivoIndisponibilidadEnergetica.DatosInvalidos, metodo.MotivoSinEstimacionDiaria);
            Assert.Equal(DatoEnergetico.FactorActividad, Assert.Single(metodo.DatosInvalidos));
            Assert.Empty(metodo.DatosFaltantes);
        });
        Assert.All(resultado.Metodos.Skip(3), metodo =>
        {
            Assert.True(metodo.Disponible);
            Assert.Empty(metodo.DatosInvalidos);
        });
    }

    [Fact]
    public void Comparar_DatosIncompletos_DevuelveMotivosPorMetodoYNoImputaGrasa()
    {
        var resultado = CalculadoraEnergetica.Comparar(new EntradaEnergetica(PesoKg: 80m, KcalPorKgPeso: 30m));

        Assert.Equal(new[] { DatoEnergetico.AlturaCm, DatoEnergetico.EdadAnios, DatoEnergetico.Sexo },
            Metodo(resultado, "mifflin-st-jeor").DatosFaltantes);
        Assert.Equal(DatoEnergetico.PorcentajeGrasa, Assert.Single(resultado.MasaLibreGrasa.DatosFaltantes));
        Assert.Equal(MotivoIndisponibilidadEnergetica.DatosFaltantes, Metodo(resultado, "cunningham").MotivoIndisponibilidad);
        Assert.Equal(new[] { DatoEnergetico.PorcentajeGrasa, DatoEnergetico.KcalPorKgMasaLibreGrasa },
            Metodo(resultado, "kcal-por-kg-masa-libre-grasa").DatosFaltantes);
        var disponible = Assert.Single(resultado.Metodos, m => m.Disponible);
        Assert.Equal(2400m, disponible.EstimacionDiariaKcal);
        Assert.Contains(AdvertenciaEnergetica.EdadNoInformada, disponible.Advertencias);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(99)]
    public void Comparar_SexoDesconocidoONoReconocido_ConservaLosMetodosIndependientes(int sexo)
    {
        var resultado = CalculadoraEnergetica.Comparar(EntradaEjemplo() with { Sexo = (SexoEcuacionEnergetica)sexo });

        Assert.All(resultado.Metodos.Take(2), metodo =>
        {
            Assert.False(metodo.Disponible);
            Assert.Equal(DatoEnergetico.Sexo, Assert.Single(metodo.DatosInvalidos));
            Assert.Empty(metodo.DatosFaltantes);
        });
        Assert.All(resultado.Metodos.Skip(2), metodo => Assert.True(metodo.Disponible));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(17)]
    public void Comparar_EdadFueraDeAlcance_MarcaLosMetodosEnergeticos(int edad)
    {
        var resultado = CalculadoraEnergetica.Comparar(EntradaEjemplo() with { EdadAnios = edad });

        Assert.True(resultado.MasaLibreGrasa.Disponible);
        Assert.All(resultado.Metodos, metodo =>
        {
            Assert.False(metodo.Disponible);
            Assert.Equal(DatoEnergetico.EdadAnios, Assert.Single(metodo.DatosInvalidos));
        });
        Assert.All(CalculadoraEnergetica.Comparar(EntradaEjemplo() with { EdadAnios = 18 }).Metodos,
            metodo => Assert.True(metodo.Disponible));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    public void Comparar_PesoInvalido_DistingueCeroDeAusencia(int peso)
    {
        var resultado = CalculadoraEnergetica.Comparar(EntradaEjemplo() with { PesoKg = peso });

        Assert.Equal(DatoEnergetico.PesoKg, Assert.Single(resultado.MasaLibreGrasa.DatosInvalidos));
        Assert.All(resultado.Metodos, metodo =>
        {
            Assert.False(metodo.Disponible);
            Assert.Empty(metodo.DatosFaltantes);
            Assert.Equal(DatoEnergetico.PesoKg, Assert.Single(metodo.DatosInvalidos));
        });
        Assert.Equal(DatoEnergetico.PesoKg, Assert.Single(CalculadoraEnergetica.CalcularMasaLibreGrasa(null, 20m).DatosFaltantes));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    public void Comparar_AlturaInvalida_NoBloqueaCunninghamNiLosMetodosPorKg(int altura)
    {
        var resultado = CalculadoraEnergetica.Comparar(EntradaEjemplo() with { AlturaCm = altura });

        Assert.All(resultado.Metodos.Take(2), metodo => Assert.Equal(DatoEnergetico.AlturaCm, Assert.Single(metodo.DatosInvalidos)));
        Assert.All(resultado.Metodos.Skip(2), metodo => Assert.True(metodo.Disponible));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(100)]
    [InlineData(101)]
    public void Comparar_GrasaFueraDelIntervaloAbierto_BloqueaSoloLosMetodosQueLaUsan(int grasa)
    {
        var resultado = CalculadoraEnergetica.Comparar(EntradaEjemplo() with { PorcentajeGrasa = grasa });

        Assert.Equal(DatoEnergetico.PorcentajeGrasa, Assert.Single(resultado.MasaLibreGrasa.DatosInvalidos));
        Assert.False(Metodo(resultado, "cunningham").Disponible);
        Assert.False(Metodo(resultado, "kcal-por-kg-masa-libre-grasa").Disponible);
        Assert.True(Metodo(resultado, "mifflin-st-jeor").Disponible);
        Assert.True(Metodo(resultado, "kcal-por-kg-peso").Disponible);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    public void Comparar_CoeficientesInvalidos_NoBloqueaLasEcuaciones(int coeficiente)
    {
        var resultado = CalculadoraEnergetica.Comparar(EntradaEjemplo() with
        {
            KcalPorKgPeso = coeficiente,
            KcalPorKgMasaLibreGrasa = coeficiente
        });

        Assert.All(resultado.Metodos.Take(3), metodo => Assert.True(metodo.Disponible));
        Assert.Equal(DatoEnergetico.KcalPorKgPeso, Assert.Single(Metodo(resultado, "kcal-por-kg-peso").DatosInvalidos));
        Assert.Equal(DatoEnergetico.KcalPorKgMasaLibreGrasa,
            Assert.Single(Metodo(resultado, "kcal-por-kg-masa-libre-grasa").DatosInvalidos));
    }

    [Fact]
    public void Comparar_GastoBaseNoPositivo_NoPublicaCeroNiUnaEstimacionDiaria()
    {
        var entradaCero = EntradaEjemplo() with { PesoKg = 8m, AlturaCm = 40m, EdadAnios = 67 };
        var cero = Metodo(CalculadoraEnergetica.Comparar(entradaCero), "mifflin-st-jeor");
        var negativo = Metodo(CalculadoraEnergetica.Comparar(entradaCero with { EdadAnios = 68 }), "mifflin-st-jeor");

        Assert.All(new[] { cero, negativo }, metodo =>
        {
            Assert.False(metodo.Disponible);
            Assert.Null(metodo.EstimacionDiariaKcal);
            Assert.Equal(MotivoIndisponibilidadEnergetica.ResultadoNoPositivo, metodo.MotivoIndisponibilidad);
        });
    }

    [Fact]
    public void Comparar_DesbordamientoDeUnaFormula_NoSePropagaAOtras()
    {
        var entrada = EntradaEjemplo() with { PesoKg = decimal.MaxValue, KcalPorKgPeso = 1m };
        var resultado = CalculadoraEnergetica.Comparar(entrada);

        Assert.Equal(MotivoIndisponibilidadEnergetica.DesbordamientoDecimal, Metodo(resultado, "mifflin-st-jeor").MotivoIndisponibilidad);
        Assert.Equal(MotivoIndisponibilidadEnergetica.DesbordamientoDecimal, Metodo(resultado, "cunningham").MotivoIndisponibilidad);
        Assert.Equal(decimal.MaxValue, Metodo(resultado, "kcal-por-kg-peso").EstimacionDiariaKcal);
        Assert.True(resultado.MasaLibreGrasa.Disponible);
    }

    [Fact]
    public void Comparar_DesbordamientoDeActividad_ConservaElGastoBase()
    {
        var resultado = CalculadoraEnergetica.Comparar(EntradaEjemplo() with { FactorActividad = decimal.MaxValue });

        var mifflin = Metodo(resultado, "mifflin-st-jeor");
        Assert.Equal(1773.50m, mifflin.GastoBaseKcalPorDia);
        Assert.Null(mifflin.EstimacionDiariaKcal);
        Assert.Null(mifflin.FactorActividadAplicado);
        Assert.Equal(MotivoIndisponibilidadEnergetica.DesbordamientoDecimal, mifflin.MotivoSinEstimacionDiaria);
    }

    [Fact]
    public void Comparar_RedondeaAlFinalConEmpatesHaciaAfueraYNoPublicaCeroPorRedondeo()
    {
        var resultado = CalculadoraEnergetica.Comparar(new EntradaEnergetica(PesoKg: 80.01m, PorcentajeGrasa: 50m,
            FactorActividad: 2m, KcalPorKgPeso: 0.5m));
        Assert.Equal(40.01m, resultado.MasaLibreGrasa.MasaLibreGrasaKg);
        Assert.Equal(40.01m, Metodo(resultado, "kcal-por-kg-peso").EstimacionDiariaKcal);
        Assert.Equal(1380.11m, Metodo(resultado, "cunningham").GastoBaseKcalPorDia);
        Assert.Equal(2760.22m, Metodo(resultado, "cunningham").EstimacionDiariaKcal);

        var bajo = CalculadoraEnergetica.Comparar(new EntradaEnergetica(PesoKg: 0.001m, KcalPorKgPeso: 1m));
        Assert.Equal(MotivoIndisponibilidadEnergetica.ResultadoInferiorALaPrecision,
            Metodo(bajo, "kcal-por-kg-peso").MotivoIndisponibilidad);
    }

    [Fact]
    public void Comparar_GastoBaseInferiorALaPrecision_AplicaActividadAlValorSinRedondear()
    {
        var entrada = EntradaEjemplo() with { PesoKg = 8.0001m, AlturaCm = 40m, EdadAnios = 67, FactorActividad = 10m };
        var resultado = Metodo(CalculadoraEnergetica.Comparar(entrada), "mifflin-st-jeor");

        Assert.Null(resultado.GastoBaseKcalPorDia);
        Assert.Equal(0.01m, resultado.EstimacionDiariaKcal);
        Assert.Equal(10m, resultado.FactorActividadAplicado);
        Assert.Null(resultado.MotivoIndisponibilidad);
        Assert.Contains(AdvertenciaEnergetica.GastoBaseInferiorALaPrecision, resultado.Advertencias);
    }

    [Fact]
    public void Comparar_EsRepetibleEntreLlamadasConOtrasEntradas()
    {
        var entrada = EntradaEjemplo();
        var primera = CalculadoraEnergetica.Comparar(entrada);
        _ = CalculadoraEnergetica.Comparar(new EntradaEnergetica());
        var segunda = CalculadoraEnergetica.Comparar(entrada);

        Assert.Equal(new[] { "mifflin-st-jeor", "harris-benedict-revisada", "cunningham", "kcal-por-kg-peso", "kcal-por-kg-masa-libre-grasa" },
            segunda.Metodos.Select(m => m.Id));
        Assert.Equal(JsonSerializer.Serialize(primera), JsonSerializer.Serialize(segunda));
    }

    private static EntradaEnergetica EntradaEjemplo() => new(82.35m, 178.4m, 34, SexoEcuacionEnergetica.Masculino, 17.25m, 1.375m, 31.6m, 37.25m);

    private static ResultadoEstimacionEnergetica Metodo(ComparacionEnergetica resultado, string id) =>
        Assert.Single(resultado.Metodos, metodo => metodo.Id == id);
}
