using NutriApi.DTOs.Dietas;
using NutriApi.Services.Dietas;
using NutriApp.Enums;
using NutriApp.Models.Dietas;

namespace NutriApi.Tests.Calculos.PlanificacionNutricional;

public sealed class PlanificacionNutricionalEditorTests
{
    [Fact]
    public void OmitirNullYQuitarTienenSemanticaDistinta()
    {
        var solicitud = new GuardarDietaEditorDto(null, null, null, null, null, null, [], null);
        Assert.Equal(PlanificacionNutricionalEditor.Operacion.Conservar, PlanificacionNutricionalEditor.LeerOperacion(solicitud).Operacion);
        Assert.Equal(PlanificacionNutricionalEditor.Operacion.Quitar,
            PlanificacionNutricionalEditor.LeerOperacion(solicitud with { OperacionPlanificacionNutricional = "quitar" }).Operacion);
        var conPlan = solicitud with { PlanificacionNutricional = new(ObjetivoCalorico: new("manual", ObjetivoManualKcal: 1800m)) };
        Assert.Equal(PlanificacionNutricionalEditor.Operacion.Reemplazar, PlanificacionNutricionalEditor.LeerOperacion(conPlan).Operacion);
        Assert.NotNull(PlanificacionNutricionalEditor.LeerOperacion(conPlan with { OperacionPlanificacionNutricional = "quitar" }).Error);
        Assert.NotNull(PlanificacionNutricionalEditor.LeerOperacion(solicitud with { OperacionPlanificacionNutricional = "reemplazar" }).Error);
    }

    [Fact]
    public void DistingueLasCaloriasAsignadasDeLasDerivadasYConservaLosObjetivosManualesFueraDelPlan()
    {
        var comida = new Comida { Id = 15, ObjetivoCalorias = 615m };
        var dieta = new Dieta { Comidas = [comida], ObjetivoCalorias = 605m };
        var entrada = new PlanificacionNutricionalEditor.Entrada(new(Distribucion: new("porcentajesIndependientes",
            [new("comida:15", Porcentajes: new(100m, 100m, 100m))], new(Proteinas: 10m, Carbohidratos: 10m, Grasas: 10m))), null, null);
        var calculada = PlanificacionNutricionalEditor.PrepararReemplazo(entrada, dieta, [new(comida)], EstadoDieta.Borrador,
            CancellationToken.None);

        Assert.Empty(calculada.Errores);
        Assert.Equal(605m, dieta.ObjetivoCalorias);
        Assert.Equal(615m, comida.ObjetivoCalorias);
        Assert.Equal(10m, comida.ObjetivoGrasas);
        var fila = new PlanificacionNutricionalComida { ComidaId = 15, ContenidoJson = calculada.Plan!.Comidas[0].ContenidoJson };
        var plan = new PlanificacionNutricionalDieta { VersionEsquema = 1, ContenidoJson = calculada.Plan.ContenidoJson, Comidas = [fila] };
        var proyectado = SnapshotPlanificacionNutricional.Proyectar(plan)!;
        Assert.Equal(170m, proyectado.Resultados!.Distribucion!.Comidas[0].CaloriasDerivadasKcal);
        Assert.Null(proyectado.Comidas[0].ObjetivosAplicados.Calorias);
        Assert.Equal("comida:15", proyectado.Configuracion!.Distribucion!.Comidas![0]!.Clave);
    }

    [Fact]
    public void PlanificacionParcialNoReemplazaLaDeUnaDietaActivaYUnEsquemaFuturoNoSeRecalcula()
    {
        var entrada = new PlanificacionNutricionalEditor.Entrada(new(Macronutrientes: new(Proteinas: new("gramosAbsolutos", 30m))),
            null, null);
        var parcial = PlanificacionNutricionalEditor.PrepararReemplazo(entrada, new(), [], EstadoDieta.Activa, CancellationToken.None);
        Assert.Equal("PlanificacionParcialRequiereBorrador", Assert.Single(parcial.Errores).Codigo);
        var plan = new PlanificacionNutricionalDieta { VersionEsquema = 999, ContenidoJson = "{}" };
        var dto = SnapshotPlanificacionNutricional.Proyectar(plan)!;
        Assert.Equal("noDisponible", dto.Estado);
        Assert.Null(dto.Resultados);
    }
}
