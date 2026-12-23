using NutriApi.DTOs.Dietas;
using NutriApi.Services.Dietas;

namespace NutriApi.Tests.Calculos.PlanificacionNutricional;

public sealed class PlanificacionNutricionalServiceTests
{
    [Fact]
    public void EncadenaLaEstimacionElObjetivoLosMacrosYLaDistribucionConPrecisionInterna()
    {
        var solicitud = new SolicitudPlanificacionNutricionalDto(
            Antropometria: new(PesoKg: 100m, KcalPorKgPeso: 30.00004m),
            ObjetivoCalorico: new("superavitAbsoluto", MetodoEnergeticoId: "kcal-por-kg-peso", AjusteKcal: .002m),
            Macronutrientes: new(new("gramosAbsolutos", 180m), new("restante"), new("gramosAbsolutos", 80m)),
            Distribucion: new("porcentajeGeneral", [new("borrador:1", 20m), new("borrador:2", 80m)]));
        var resultado = PlanificacionNutricionalService.Ejecutar(solicitud, CancellationToken.None).Publico;

        Assert.Empty(resultado.Errores);
        var datos = Assert.IsType<ResultadoPlanificacionNutricionalDto>(resultado.Datos);
        Assert.Equal(3000m, Assert.Single(datos.Energia!.Metodos, m => m.Id == "kcal-por-kg-peso").EstimacionDiariaKcal);
        Assert.Equal(3000.01m, datos.ObjetivoCalorico!.ObjetivoKcal);
        Assert.Equal(390m, datos.Macronutrientes!.Carbohidratos.GramosDiarios);
        Assert.Equal(3000.006m, datos.Distribucion!.ObjetivosDiariosOriginales.Calorias);
        Assert.Equal(600m, datos.Distribucion.Comidas[0].ObjetivoCaloricoKcal);
    }

    [Fact]
    public void ConservaAusenciasYCerosExplicitosEnEtapasIndependientes()
    {
        var datos = PlanificacionNutricionalService.Ejecutar(new(Distribucion: new("porcentajeGeneral",
            [new("a", 0m), new("b", 100m)], new(0m, 0m, null, 5m))), CancellationToken.None).Publico.Datos!;

        Assert.Null(datos.Energia);
        Assert.Null(datos.Macronutrientes);
        Assert.Equal(0m, datos.Distribucion!.Comidas[0].ObjetivoCaloricoKcal);
        Assert.Equal(0m, datos.Distribucion.Comidas[0].Gramos.Proteinas);
        Assert.Null(datos.Distribucion.Comidas[0].Gramos.Carbohidratos);
        Assert.Contains(datos.Distribucion.Comidas[0].Diagnosticos, d => d.Codigo == "DatoFaltante" && d.ClaveComida == "a");
    }

    [Fact]
    public void LaConfiguracionIncompatibleDevuelveErroresEstructuralesConCampo()
    {
        var resultado = PlanificacionNutricionalService.Ejecutar(new(ObjetivoCalorico:
            new("manual", GastoDiarioKcal: 2500m, MetodoEnergeticoId: "kcal-por-kg-peso", ObjetivoManualKcal: 2300m)),
            CancellationToken.None).Publico;
        Assert.Null(resultado.Datos);
        var error = Assert.Single(resultado.Errores);
        Assert.Equal("ParametroIncompatible", error.Codigo);
        Assert.Equal("objetivoCalorico.gastoDiarioKcal", error.Campo);
    }

    [Fact]
    public void CancelaAntesDeCalcular()
    {
        Assert.Throws<OperationCanceledException>(() => PlanificacionNutricionalService.Ejecutar(
            new(Antropometria: new()), new CancellationToken(canceled: true)));
    }
}
