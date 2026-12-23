using System.Text.Json;
using NutriApi.Calculos.PlanificacionNutricional;
using NutriApp.Enums;
using NutriApp.Enums.Alimentos;
using NutriApp.Models.Alimentos;
using NutriApp.Models.Dietas;

namespace NutriApi.Tests.Calculos.PlanificacionNutricional;

public sealed class CalculadoraComparacionMenusTests
{
    [Fact]
    public void TresMenusExcluyentesSeComparanIndividualmenteYNoSeSuman()
    {
        var desayuno = Comida(1, Menu(11, Item(590m, 30m, 20m, 10m)), Menu(12, Item(625m, 20m, 40m, 8m)),
            Menu(13, Item(540m, 50m, 30m, 15m)));
        var plan = Plan(new(600m, 30m, 25m, 10m), new ConfiguracionDistribucionComida("comida:1", 100m));
        var resultado = Comparar(plan, desayuno);

        var comida = Assert.Single(resultado.Comidas);
        Assert.Equal(3, comida.CantidadAlternativas);
        Assert.Equal(3, comida.CantidadCompletas);
        Assert.Equal(0, comida.CantidadIncompletas);
        Assert.Equal(3L, comida.CantidadCombinacionesDeOpciones);
        Assert.Equal(FuenteCaloriasObjetivoMenu.Asignadas, comida.FuenteCalorias);
        Assert.Equal(new decimal?[] { 590m, 625m, 540m }, comida.Menus.Select(m => m.Evaluacion.Nutrientes.Calorias.Valor));
        Assert.Equal(new decimal?[] { -10m, 25m, -60m }, comida.Menus.Select(m => m.Evaluacion.Nutrientes.Calorias.Diferencia));
        Assert.Equal(new decimal?[] { -1.67m, 4.17m, -10m }, comida.Menus.Select(m => m.Evaluacion.Nutrientes.Calorias.DiferenciaPorcentual));
        Assert.Equal(98.33m, comida.Menus[0].Evaluacion.Nutrientes.Calorias.CoberturaPorcentual);
        Assert.Equal("menu:11", comida.Menus[0].Clave);
        Assert.Equal("comida:1", comida.Menus[0].ClaveComida);
        Assert.Equal(0m, comida.Menus[0].Evaluacion.Nutrientes.Proteinas.Diferencia);
        Assert.Equal(540m, comida.Rango.Calorias.Minimo.Valor);
        Assert.Equal(625m, comida.Rango.Calorias.Maximo.Valor);
        Assert.Equal(585m, comida.Rango.Calorias.PromedioMenusBase);
        Assert.Equal(50m, comida.Rango.Proteinas.Maximo.Valor);
        Assert.Equal(40m, comida.Rango.Carbohidratos.Maximo.Valor);
        Assert.Equal(15m, comida.Rango.Grasas.Maximo.Valor);
        Assert.Equal(625m, resultado.RangoDiario.Calorias.Maximo.Valor);
    }

    [Fact]
    public void UnaAlternativaAcumulaSusAlimentosYReutilizaLaNutricionExistente()
    {
        var menu = Menu(11, Item(300m, 10m, 10m, 10m), Item(200m, 0m, 20m, 5m));
        menu.Items.First().Cantidad = 150m;
        var esperado = NutriApi.Calculos.CalculadoraTotalesNutricionales.CalcularOpcion(menu.Items);
        var comida = Comida(1, menu);
        comida.ObjetivoCalorias = 650m;

        var resultado = Comparar(null, comida);
        var comparada = Assert.Single(resultado.Comidas);
        var datos = Assert.Single(comparada.Menus).Evaluacion.Nutrientes;
        Assert.Equal(esperado.Calorias, datos.Calorias.Valor);
        Assert.Equal(esperado.Proteinas, datos.Proteinas.Valor);
        Assert.Equal(esperado.Carbohidratos, datos.Carbohidratos.Valor);
        Assert.Equal(esperado.Grasas, datos.Grasas.Valor);
        Assert.Equal(0m, datos.Calorias.Diferencia);
        Assert.False(datos.Calorias.DiferenciaReal);
        Assert.Equal(650m, comparada.Rango.Calorias.Minimo.Valor);
        Assert.Equal(650m, comparada.Rango.Calorias.Maximo.Valor);
        Assert.Equal(FuenteCaloriasObjetivoMenu.Guardadas, comparada.FuenteCalorias);
    }

    [Fact]
    public void SeccionesAcumulablesComparanCadaOpcionEnContextoYCalculanExtremosIndependientes()
    {
        var comida = Comida(1, Menu(11, Item(400m, 30m)), Menu(12, Item(300m, 50m)));
        comida.Secciones.Add(Seccion(2, Menu(13, Item(200m, 5m)), Menu(14, Item(250m, 2m))));
        var resultado = Assert.Single(Comparar(Plan(new(600m), new ConfiguracionDistribucionComida("comida:1", 100m)), comida).Comidas);

        Assert.Equal(4L, resultado.CantidadCombinacionesDeOpciones);
        Assert.All(resultado.Menus, m => Assert.Equal(ContextoMenu.OtrasSeccionesPredeterminadas, m.Contexto));
        Assert.Equal(new decimal?[] { 600m, 500m, 600m, 650m }, resultado.Menus.Select(m => m.Evaluacion.Nutrientes.Calorias.Valor));
        Assert.Equal(300m, resultado.Menus[1].AporteSeccion.Calorias);
        Assert.Equal(500m, resultado.Rango.Calorias.Minimo.Valor);
        Assert.Equal(650m, resultado.Rango.Calorias.Maximo.Valor);
        Assert.Equal(55m, resultado.Rango.Proteinas.Maximo.Valor);
        Assert.Null(resultado.Rango.Calorias.PromedioMenusBase);
    }

    [Fact]
    public void SeccionesSinPredeterminadaUnicaExponenAportesPeroNoInventanContexto()
    {
        var comida = Comida(1, Menu(11, Item(400m)), Menu(12, Item(300m)));
        var adicional = Seccion(2, Menu(13, Item(200m)));
        adicional.Opciones.Single().EsPredeterminada = false;
        comida.Secciones.Add(adicional);
        var resultado = Assert.Single(Comparar(null, comida).Comidas);

        var incompleta = resultado.Menus[0];
        Assert.Equal(ContextoMenu.SoloSeccion, incompleta.Contexto);
        Assert.Contains(incompleta.Diagnosticos, d => d.Codigo == CodigoDiagnosticoMenu.ContextoSinPredeterminadasUnicas);
        Assert.Equal(400m, incompleta.AporteSeccion.Calorias);
        Assert.Null(incompleta.Evaluacion.Nutrientes.Calorias.Valor);
        Assert.Equal(600m, resultado.Menus[2].Evaluacion.Nutrientes.Calorias.Valor);
        Assert.Equal(500m, resultado.Rango.Calorias.Minimo.Valor);
        Assert.Equal(600m, resultado.Rango.Calorias.Maximo.Valor);
    }

    [Fact]
    public void ReemplazosUsanLaRacionEquivalenteYEligenUnSoloAlimentoPorItem()
    {
        var titular = Item(300m, 10m);
        titular.Alternativas = [Reemplazo(21, 2, 200m, 5m), Reemplazo(22, 3, 40m, 20m), Reemplazo(23, 4, 900m, 10m, activa: false)];
        var fijo = Item(100m, 10m, id: 9);
        var otraOpcion = Menu(12, Item(800m, 40m));
        var comida = Comida(1, Menu(11, titular, fijo), otraOpcion);
        var entrada = new EntradaComparacionMenus([new(comida)],
            Plan(new(600m, 20m), new ConfiguracionDistribucionComida("comida:1", 100m)),
            new HashSet<(int, int)> { (7, 1), (7, 2), (7, 3), (7, 4) });
        var resultado = Assert.Single(CalculadoraComparacionMenus.Calcular(entrada).Comidas);
        var menu = resultado.Menus[0];

        Assert.Equal(400m, menu.Evaluacion.Nutrientes.Calorias.Valor);
        Assert.Collection(menu.Reemplazos, primero =>
        {
            Assert.Equal(21, primero.AlternativaId);
            Assert.Equal(200m, primero.Cantidad);
            Assert.Equal("Mililitros", primero.UnidadMedida);
            Assert.Equal(500m, primero.Evaluacion.Nutrientes.Calorias.Valor);
            Assert.Equal(-100m, primero.Evaluacion.Nutrientes.Calorias.Diferencia);
        }, segundo =>
        {
            Assert.Equal(50m, segundo.Cantidad);
            Assert.Equal(120m, segundo.Evaluacion.Nutrientes.Calorias.Valor);
            Assert.Equal(20m, segundo.Evaluacion.Nutrientes.Proteinas.Valor);
        });
        Assert.Equal(120m, resultado.Rango.Calorias.Minimo.Valor);
        Assert.Equal(800m, resultado.Rango.Calorias.Maximo.Valor);
        Assert.Equal(600m, resultado.Rango.Calorias.PromedioMenusBase);
    }

    [Fact]
    public void UnReemplazoSinVerificarNoInvalidaElMenuBasePeroImpideAfirmarUnRango()
    {
        var item = Item(300m);
        item.Alternativas = [Reemplazo(21, 2, 200m, 5m)];
        var entrada = new EntradaComparacionMenus([new(Comida(1, Menu(11, item)))]);
        var sinMembresias = CalculadoraComparacionMenus.Calcular(entrada);
        var sinVigencia = CalculadoraComparacionMenus.Calcular(entrada with { MembresiasEquivalenciasActivas = new HashSet<(int, int)> { (7, 1) } });

        var comida = Assert.Single(sinMembresias.Comidas);
        Assert.Equal(300m, comida.Menus[0].Evaluacion.Nutrientes.Calorias.Valor);
        var reemplazo = Assert.Single(comida.Menus[0].Reemplazos);
        Assert.Contains(reemplazo.Diagnosticos, d => d.Codigo == CodigoDiagnosticoMenu.ReemplazoSinVerificar);
        Assert.Null(comida.Rango.Calorias.Minimo.Valor);
        Assert.Null(sinMembresias.RangoDiario.Calorias.Maximo.Valor);
        Assert.Empty(sinVigencia.Comidas[0].Menus[0].Reemplazos);
        Assert.Equal(300m, sinVigencia.RangoDiario.Calorias.Maximo.Valor);
    }

    [Fact]
    public void ReemplazosEnItemsDistintosPermitenExtremosSimultaneosSinEnumerarCombinaciones()
    {
        var primerItem = Item(300m);
        var segundoItem = Item(100m, id: 9);
        primerItem.Alternativas = [Reemplazo(21, 2, 200m, 5m)];
        segundoItem.Alternativas = [Reemplazo(22, 3, 300m, 10m)];
        var resultado = Assert.Single(CalculadoraComparacionMenus.Calcular(new([new(Comida(1, Menu(11, primerItem, segundoItem)))],
            MembresiasEquivalenciasActivas: new HashSet<(int, int)> { (7, 1), (7, 2), (7, 9), (7, 3) })).Comidas);

        Assert.Equal(new decimal?[] { 500m, 600m }, resultado.Menus[0].Reemplazos.Select(r => r.Evaluacion.Nutrientes.Calorias.Valor));
        Assert.Equal(400m, resultado.Rango.Calorias.Minimo.Valor);
        Assert.Equal(700m, resultado.Rango.Calorias.Maximo.Valor);
    }

    [Fact]
    public void ObjetivosParcialesYCeroMantienenDiferenciasDisponiblesSinDividirPorCero()
    {
        var comida = Comida(1, Menu(11, Item(300m, 15m, 0m, null)));
        var plan = Plan(new(0m, 20m, null, 10m), new ConfiguracionDistribucionComida("comida:1", 100m));
        var comparacion = Comparar(plan, comida).Comidas[0].Menus[0].Evaluacion;

        Assert.Equal(EstadoDatosMenu.Parcial, comparacion.Estado);
        Assert.Equal(300m, comparacion.Nutrientes.Calorias.Diferencia);
        Assert.Null(comparacion.Nutrientes.Calorias.DiferenciaPorcentual);
        Assert.Null(comparacion.Nutrientes.Calorias.CoberturaPorcentual);
        Assert.False(comparacion.Nutrientes.Calorias.PorcentajeNoRepresentable);
        Assert.Equal(-5m, comparacion.Nutrientes.Proteinas.Diferencia);
        Assert.Equal(-25m, comparacion.Nutrientes.Proteinas.DiferenciaPorcentual);
        Assert.Equal(0m, comparacion.Nutrientes.Carbohidratos.Valor);
        Assert.Null(comparacion.Nutrientes.Carbohidratos.Objetivo);
        Assert.Equal(NutrienteMenu.Grasas, Assert.Single(comparacion.DatosFaltantes));
        Assert.Equal(NutrienteMenu.Carbohidratos, Assert.Single(comparacion.ObjetivosFaltantes));
    }

    [Fact]
    public void DistribucionSinCaloriasAsignadasUsaLaEnergiaDelObjetivoDeMacros()
    {
        var plan = CalculadoraDistribucionMacros.Calcular(new(ModalidadDistribucionMacros.PorcentajesIndependientes,
            [new("comida:1", Porcentajes: new(100m, 100m, 100m))], new(ProteinasG: 10m, CarbohidratosG: 20m, GrasasG: 5m)));
        var resultado = Assert.Single(Comparar(plan, Comida(1, Menu(11, Item(175m)))).Comidas);

        Assert.Equal(FuenteCaloriasObjetivoMenu.DerivadasDeMacros, resultado.FuenteCalorias);
        Assert.Equal(165m, resultado.Objetivos.Calorias);
        Assert.Equal(10m, resultado.Menus[0].Evaluacion.Nutrientes.Calorias.Diferencia);
    }

    [Fact]
    public void UnaDistribucionInvalidaPorNutrienteNoInvalidaLasOtrasMetas()
    {
        var plan = CalculadoraDistribucionMacros.Calcular(new(ModalidadDistribucionMacros.PorcentajesIndependientes,
            [new("comida:1", Porcentajes: new(80m, 50m, 50m)), new("comida:2", Porcentajes: new(80m, 50m, 50m))],
            new(ProteinasG: 10m, CarbohidratosG: 20m, GrasasG: 6m)));
        var resultado = Comparar(plan, Comida(1, Menu(11, Item(100m))), Comida(2, Menu(21, Item(100m))));

        Assert.Contains(new(CodigoDiagnosticoMenu.PlanificacionInvalida), resultado.Diagnosticos);
        Assert.All(resultado.Comidas, comida =>
        {
            Assert.Null(comida.Objetivos.Calorias);
            Assert.Null(comida.Objetivos.Proteinas);
            Assert.Equal(10m, comida.Objetivos.Carbohidratos);
            Assert.Equal(3m, comida.Objetivos.Grasas);
        });
    }

    [Fact]
    public void VinculaPorClaveEstableEnBorradoresReordenadosYDetectaReferenciasEliminadas()
    {
        var a = Comida(1, Menu(11, Item(300m)));
        var b = Comida(0, Menu(0, Item(200m)));
        var c = Comida(0, Menu(0, Item(100m)));
        var borradorB = new ComidaParaCompararMenus(b, "borrador:b", new Dictionary<OpcionSeccionComida, string>
        {
            [b.Secciones.Single().Opciones.Single()] = "menu:borrador:b"
        });
        var plan = Plan(new(1000m), new("comida:1", 20m), new("borrador:b", 60m), new("comida:7", 20m));
        a.Orden = 2;
        b.Orden = 1;
        c.Orden = 3;
        c.ObjetivoCalorias = 999m;
        var resultado = CalculadoraComparacionMenus.Calcular(new([new(a), borradorB, new(c, "borrador:c")], plan));

        Assert.Equal(new[] { "borrador:b", "comida:1", "borrador:c" }, resultado.Comidas.Select(x => x.Clave));
        Assert.Equal(new decimal?[] { 600m, 200m, null }, resultado.Comidas.Select(x => x.Objetivos.Calorias));
        Assert.Equal("menu:borrador:b", resultado.Comidas[0].Menus[0].Clave);
        Assert.Null(resultado.Comidas[0].ComidaId);
        Assert.Null(resultado.Comidas[0].Menus[0].MenuId);
        Assert.Contains(new(CodigoDiagnosticoMenu.ReferenciaPlanificacionObsoleta, "comida:7"), resultado.Diagnosticos);
        Assert.Contains(new(CodigoDiagnosticoMenu.SinObjetivoVinculado, "borrador:c"), resultado.Comidas[2].Diagnosticos);
    }

    [Fact]
    public void ClavesDuplicadasNoAsocianObjetivosYLasClavesDeMenuSeValidanEnLaComida()
    {
        var plan = Plan(new(600m), new("comida:1", 50m), new("comida:1", 50m));
        var comida = Comida(1, Menu(11, Item(300m)), Menu(11, Item(200m)), Menu(0, Item(500m)));
        var resultado = Comparar(plan, comida, Comida(1, Menu(21, Item(100m))), Comida(0, Menu(22, Item(100m))));
        var claveUnica = Comparar(plan, comida);

        Assert.Contains(new(CodigoDiagnosticoMenu.ClavePlanificacionDuplicada, "comida:1"), resultado.Diagnosticos);
        Assert.All(resultado.Comidas, c => Assert.Null(c.Objetivos.Calorias));
        Assert.Null(Assert.Single(claveUnica.Comidas).Objetivos.Calorias);
        var duplicada = resultado.Comidas.First(c => c.Menus.Count == 3);
        Assert.Contains(new(CodigoDiagnosticoMenu.ClaveComidaDuplicada, "comida:1"), duplicada.Diagnosticos);
        Assert.Equal(2, duplicada.Menus.Count(m => m.Diagnosticos.Contains(new(CodigoDiagnosticoMenu.ClaveMenuDuplicada, "menu:11"))));
        Assert.Contains(resultado.Comidas.SelectMany(c => c.Diagnosticos), d => d.Codigo == CodigoDiagnosticoMenu.ClaveComidaAusente);
        Assert.Contains(duplicada.Menus.SelectMany(m => m.Diagnosticos), d => d.Codigo == CodigoDiagnosticoMenu.ClaveMenuAusente);
    }

    [Fact]
    public void RangosDiariosSumanExtremosConObjetivosGuardadosSinProductosCartesianos()
    {
        var dieta = new Dieta
        {
            ObjetivoCalorias = 2000m,
            Comidas = [RangoComida(1, 500m, 600m), RangoComida(2, 700m, 800m), RangoComida(3, 600m, 750m)]
        };
        var resultado = CalculadoraComparacionMenus.Calcular(EntradaComparacionMenus.DesdeDieta(dieta));
        var calorias = resultado.RangoDiario.Calorias;

        Assert.Equal(1800m, calorias.Minimo.Valor);
        Assert.Equal(2150m, calorias.Maximo.Valor);
        Assert.Equal(-200m, calorias.Minimo.Diferencia);
        Assert.Equal(150m, calorias.Maximo.Diferencia);
        Assert.Equal(7.5m, calorias.Maximo.DiferenciaPorcentual);
        Assert.Equal(3, calorias.CantidadConDatos);
        Assert.Null(calorias.PromedioMenusBase);
    }

    [Fact]
    public void NoPublicaExtremosDeUnNutrienteSiAlgunaAlternativaCareceDelDato()
    {
        var plan = Plan(new(1000m), new("comida:1", 50m), new("comida:2", 50m));
        var primera = Comida(1, Menu(11, Item(400m, grasas: null)), Menu(12, Item(450m, grasas: 20m)));
        var resultado = Comparar(plan, primera, RangoComida(2, 450m, 500m));

        Assert.Equal(850m, resultado.RangoDiario.Calorias.Minimo.Valor);
        Assert.Equal(950m, resultado.RangoDiario.Calorias.Maximo.Valor);
        Assert.Null(resultado.Comidas[0].Rango.Grasas.Minimo.Valor);
        Assert.Null(resultado.Comidas[0].Rango.Grasas.PromedioMenusBase);
        Assert.Equal(1, resultado.Comidas[0].Rango.Grasas.CantidadConDatos);
        Assert.Equal(2, resultado.Comidas[0].Rango.Grasas.CantidadEvaluada);
        Assert.Equal(1, resultado.RangoDiario.Grasas.CantidadConDatos);
        Assert.Null(resultado.RangoDiario.Grasas.Maximo.Valor);
    }

    [Fact]
    public void BorradoresVaciosYUnidadesIncompatiblesNoSePublicanComoCeros()
    {
        var invalido = Item(400m);
        invalido.UnidadMedida = UnidadMedida.Unidad;
        var comida = Comida(1, Menu(11), Menu(12, invalido));
        comida.Secciones.Add(Seccion(2));
        var resultado = Comparar(null, comida, new Comida { Id = 2, Orden = 2 });

        Assert.All(resultado.Comidas[0].Menus, m => Assert.Equal(EstadoDatosMenu.Incompleto, m.Evaluacion.Estado));
        Assert.Contains(resultado.Comidas[0].Menus[0].Diagnosticos, d => d.Codigo == CodigoDiagnosticoMenu.MenuSinAlimentos);
        Assert.Contains(resultado.Comidas[0].Menus[1].Diagnosticos, d => d.Codigo == CodigoDiagnosticoMenu.AlimentoSinCalculo);
        Assert.Contains(resultado.Comidas[0].Diagnosticos, d => d.Codigo == CodigoDiagnosticoMenu.SeccionSinMenus);
        Assert.Contains(resultado.Comidas[1].Diagnosticos, d => d.Codigo == CodigoDiagnosticoMenu.ComidaSinSecciones);
        Assert.Null(resultado.RangoDiario.Calorias.Minimo.Valor);
        Assert.Null(Comparar(null).RangoDiario.Calorias.Minimo.Valor);
    }

    [Fact]
    public void RedondeaLasDiferenciasAlPublicarYConservaLaConvencionNutricionalDelItem()
    {
        var comida = Comida(1, Menu(11, Item(10.005m)));
        comida.ObjetivoCalorias = 10.005m;
        var comparacion = Comparar(null, comida).Comidas[0].Menus[0].Evaluacion.Nutrientes.Calorias;

        Assert.Equal(10m, comparacion.Valor);
        Assert.Equal(10.01m, comparacion.Objetivo);
        Assert.Equal(-.01m, comparacion.Diferencia);
        Assert.Equal(-.05m, comparacion.DiferenciaPorcentual);
        Assert.True(comparacion.DiferenciaReal);
    }

    [Fact]
    public void ValoresExtremosAislanDesbordamientosYConservanOtrosNutrientes()
    {
        var item = Item(decimal.MaxValue, 5m);
        item.Cantidad = 200m;
        var comida = Comida(1, Menu(11, item));
        comida.ObjetivoProteinas = .0000000000000000000000000001m;
        var otra = Comida(2, Menu(12, Item(100m, 10m)));
        var resultado = Comparar(null, comida, otra);
        var menu = resultado.Comidas[0].Menus[0];

        Assert.Contains(menu.Diagnosticos, d => d.Codigo == CodigoDiagnosticoMenu.DesbordamientoDecimal);
        Assert.Null(menu.Evaluacion.Nutrientes.Calorias.Valor);
        Assert.Equal(10m, menu.Evaluacion.Nutrientes.Proteinas.Valor);
        Assert.True(menu.Evaluacion.Nutrientes.Proteinas.PorcentajeNoRepresentable);
        Assert.Equal(20m, resultado.RangoDiario.Proteinas.Maximo.Valor);
        Assert.Null(resultado.RangoDiario.Calorias.Maximo.Valor);
    }

    [Fact]
    public void UnConteoDeCombinacionesNoRepresentableNoImpideCalcularExtremos()
    {
        var comida = Comida(1);
        comida.Secciones = Enumerable.Range(1, 64)
            .Select(id => Seccion(id, Menu(id * 2, Item(1m)), Menu(id * 2 + 1, Item(2m)))).ToArray();
        var resultado = Assert.Single(Comparar(null, comida).Comidas);

        Assert.Null(resultado.CantidadCombinacionesDeOpciones);
        Assert.Equal(128, resultado.Menus.Count);
        Assert.Equal(64m, resultado.Rango.Calorias.Minimo.Valor);
        Assert.Equal(128m, resultado.Rango.Calorias.Maximo.Valor);
    }

    [Fact]
    public void ElCalculoEsRepetibleYNoAlteraLasEntidadesNiLaPlanificacion()
    {
        var titular = Item(300m);
        titular.Alternativas = [Reemplazo(21, 2, 200m, 5m)];
        var comida = Comida(1, Menu(11, titular), Menu(12, Item(200m)));
        var plan = Plan(new(500m), new ConfiguracionDistribucionComida("comida:1", 100m));
        var entrada = new EntradaComparacionMenus([new(comida)], plan,
            new HashSet<(int, int)> { (7, 1), (7, 2) });
        var original = JsonSerializer.Serialize(entrada);
        var primera = CalculadoraComparacionMenus.Calcular(entrada);
        _ = Comparar(null);
        var segunda = CalculadoraComparacionMenus.Calcular(entrada);

        Assert.Equal(original, JsonSerializer.Serialize(entrada));
        Assert.Equal(JsonSerializer.Serialize(primera), JsonSerializer.Serialize(segunda));
    }

    private static ResultadoComparacionMenus Comparar(ResultadoDistribucionMacros? plan, params Comida[] comidas) =>
        CalculadoraComparacionMenus.Calcular(new(comidas.Select(c => new ComidaParaCompararMenus(c)).ToArray(), plan));

    private static ResultadoDistribucionMacros Plan(ObjetivosDiariosDistribucionMacros objetivos,
        params ConfiguracionDistribucionComida[] comidas) =>
        CalculadoraDistribucionMacros.Calcular(new(ModalidadDistribucionMacros.PorcentajeGeneral, comidas, objetivos));

    private static Comida RangoComida(int id, decimal min, decimal max) =>
        Comida(id, Menu(id * 10 + 1, Item(min)), Menu(id * 10 + 2, Item(max)));

    private static Comida Comida(int id, params OpcionSeccionComida[] menus) =>
        new() { Id = id, Orden = id, Secciones = [Seccion(1, menus)] };

    private static SeccionComida Seccion(int id, params OpcionSeccionComida[] menus)
    {
        for (var i = 0; i < menus.Length; i++)
        {
            menus[i].Orden = i + 1;
            menus[i].EsPredeterminada = i == 0;
        }
        return new() { Id = id, Orden = id, Opciones = menus };
    }

    private static OpcionSeccionComida Menu(int id, params ItemOpcionComida[] items) => new() { Id = id, Items = items };

    private static ItemOpcionComida Item(decimal kcal, decimal proteinas = 10m, decimal carbohidratos = 10m, decimal? grasas = 10m, int id = 1) =>
        new()
        {
            Id = id, AlimentoId = id, Cantidad = 100m, UnidadMedida = UnidadMedida.Gramos,
            Alimento = new Alimento
            {
                Id = id, CantidadBase = 100m, UnidadBase = UnidadMedida.Gramos,
                Calorias = kcal, Proteinas = proteinas, Carbohidratos = carbohidratos, Grasas = grasas
            }
        };

    private static AlternativaItemComida Reemplazo(int id, int alimentoId, decimal kcal, decimal proteinas, bool activa = true) =>
        new()
        {
            Id = id, AlimentoId = alimentoId, GrupoEquivalenciaId = 7, Activa = activa,
            GrupoEquivalencia = new GrupoEquivalencia { Id = 7, Activo = true, Criterio = CriterioEquivalencia.Proteinas },
            Alimento = new Alimento
            {
                Id = alimentoId, UnidadBase = UnidadMedida.Mililitros, CantidadBase = 100m,
                Calorias = kcal, Proteinas = proteinas, Carbohidratos = 10m, Grasas = 10m
            }
        };
}
