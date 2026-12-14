using Microsoft.EntityFrameworkCore;
using NutriApi.DTOs.Dietas;
using NutriApi.DTOs.InteligenciaArtificial;
using NutriApi.DTOs.PlantillasDietas;
using NutriApi.Services.InteligenciaArtificial;
using NutriApi.Tests.Infraestructura;
using NutriApp.Enums;
using NutriApp.Models.Alimentos;
using NutriApp.Models.Usuarios;
using Xunit;

namespace NutriApi.Tests.Integracion.InteligenciaArtificial;

[Trait("Categoria", "Integracion")]
public sealed class EvaluadorNutricionalIATests
{
    // ==========================================
    // TOTALES PREDETERMINADOS
    // ==========================================

    [Fact]
    public async Task EvaluarAsync_CalculaSoloMenusPredeterminados()
    {
        await using var bd =
            await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        var dieta = CrearDieta(e.AlimentoId);

        var resultado =
            await EvaluadorNutricionalIA.EvaluarAsync(
                context,

                e.NutricionistaId,

                dieta,

                e.Contexto
            );

        Assert.NotNull(resultado);

        var totales = resultado!.TotalesPredeterminados;

        Assert.Equal(300m, totales.Calorias);

        Assert.Equal(30m, totales.Proteinas);

        Assert.Equal(30m, totales.Carbohidratos);

        Assert.Equal(6m, totales.Grasas);

        Assert.Equal(2, totales.CantidadItems);

        Assert.True(totales.EsCompleto);

        Assert.True(
            resultado.CumpleObjetivosConfigurados
        );

        Assert.Equal(4, resultado.Menus.Count);

        Assert.False(
            context.ChangeTracker.HasChanges()
        );

        Assert.Equal(
            0,

            await context.Dietas.CountAsync()
        );

        Assert.Equal(
            0,

            await context.PlantillasDietas.CountAsync()
        );
    }

    // ==========================================
    // RANGOS DE MENUS ALTERNATIVOS
    // ==========================================

    [Fact]
    public async Task EvaluarAsync_Alternativas_CalculaRangos()
    {
        await using var bd =
            await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        var resultado =
            await EvaluadorNutricionalIA.EvaluarAsync(
                context,

                e.NutricionistaId,

                CrearDieta(e.AlimentoId),

                e.Contexto
            );

        Assert.NotNull(resultado);

        var rangos = resultado!.RangosDiarios;

        Assert.Equal(300m, rangos.Calorias.Minimo);

        Assert.Equal(600m, rangos.Calorias.Maximo);

        Assert.Equal(30m, rangos.Proteinas.Minimo);

        Assert.Equal(60m, rangos.Proteinas.Maximo);

        Assert.Equal(30m, rangos.Carbohidratos.Minimo);

        Assert.Equal(60m, rangos.Carbohidratos.Maximo);

        Assert.Equal(6m, rangos.Grasas.Minimo);

        Assert.Equal(12m, rangos.Grasas.Maximo);

        Assert.False(
            resultado
                .TodasLasCombinacionesCumplenObjetivosConfigurados
        );

        Assert.NotEmpty(resultado.Advertencias);
    }

    // ==========================================
    // OBJETIVOS OPCIONALES
    // ==========================================

    [Fact]
    public async Task EvaluarAsync_SinObjetivosMacros_NoLosConsideraIncumplidos()
    {
        await using var bd =
            await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        var dieta = CrearDieta(e.AlimentoId);

        dieta.Contenido!.ObjetivoProteinas = null;

        dieta.Contenido.ObjetivoCarbohidratos = null;

        dieta.Contenido.ObjetivoGrasas = null;

        var resultado =
            await EvaluadorNutricionalIA.EvaluarAsync(
                context,

                e.NutricionistaId,

                dieta,

                e.Contexto
            );

        Assert.NotNull(resultado);

        Assert.True(
            resultado!.CumpleObjetivosConfigurados
        );

        Assert.Equal(
            "SinObjetivo",

            resultado.Balance.Proteinas.Estado
        );

        Assert.Null(
            resultado.RangosDiarios.Proteinas
                .TodasLasCombinacionesDentroDeRango
        );

        Assert.Null(
            resultado.RangosDiarios.Carbohidratos
                .TodasLasCombinacionesDentroDeRango
        );

        Assert.Null(
            resultado.RangosDiarios.Grasas
                .TodasLasCombinacionesDentroDeRango
        );
    }

    // ==========================================
    // CATALOGO MODIFICADO
    // ==========================================

    [Theory]
    [InlineData("Calorias")]
    [InlineData("Proteinas")]
    [InlineData("CantidadBase")]
    [InlineData("Unidad")]
    [InlineData("Inactivo")]
    [InlineData("CategoriaInactiva")]
    public async Task EvaluarAsync_CatalogoModificado_Rechaza(
        string cambio
    )
    {
        await using var bd =
            await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using (var escritura = bd.CrearContexto())
        {
            var alimento = await escritura.Alimentos
                .Include(a => a.Categoria)
                .SingleAsync(a => a.Id == e.AlimentoId);

            switch (cambio)
            {
                case "Calorias":

                    alimento.Calorias = 500m;

                    break;

                case "Proteinas":

                    alimento.Proteinas = null;

                    break;

                case "CantidadBase":

                    alimento.CantidadBase = 200m;

                    break;

                case "Unidad":

                    alimento.UnidadBase =
                        UnidadMedida.Unidad;

                    break;

                case "Inactivo":

                    alimento.Activo = false;

                    break;

                case "CategoriaInactiva":

                    alimento.Categoria.Activa = false;

                    break;
            }

            await escritura.SaveChangesAsync();
        }

        await using var context = bd.CrearContexto();

        var resultado =
            await EvaluadorNutricionalIA.EvaluarAsync(
                context,

                e.NutricionistaId,

                CrearDieta(e.AlimentoId),

                e.Contexto
            );

        Assert.Null(resultado);
    }

    // ==========================================
    // ESTRUCTURA INVALIDA
    // ==========================================

    [Theory]
    [InlineData("MenuVacio")]
    [InlineData("SinPredeterminado")]
    [InlineData("DosPredeterminados")]
    [InlineData("UnidadIncorrecta")]
    public async Task EvaluarAsync_EstructuraInvalida_Rechaza(
        string caso
    )
    {
        await using var bd =
            await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        var dieta = CrearDieta(e.AlimentoId);

        var opciones = dieta.Contenido!
            .Comidas[0]
            .Secciones[0]
            .Opciones;

        switch (caso)
        {
            case "MenuVacio":

                opciones[1].Items.Clear();

                break;

            case "SinPredeterminado":

                opciones[0].EsPredeterminada = false;

                break;

            case "DosPredeterminados":

                opciones[1].EsPredeterminada = true;

                break;

            case "UnidadIncorrecta":

                opciones[1].Items[0].UnidadMedida =
                    (int)UnidadMedida.Unidad;

                break;
        }

        var resultado =
            await EvaluadorNutricionalIA.EvaluarAsync(
                context,

                e.NutricionistaId,

                dieta,

                e.Contexto
            );

        Assert.Null(resultado);
    }

    // ==========================================
    // CANCELACION
    // ==========================================

    [Fact]
    public async Task EvaluarAsync_Cancelada_PropagaCancelacion()
    {
        await using var bd =
            await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        using var cts =
            new CancellationTokenSource();

        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => EvaluadorNutricionalIA.EvaluarAsync(
                context,

                e.NutricionistaId,

                CrearDieta(e.AlimentoId),

                e.Contexto,

                cts.Token
            )
        );
    }

    // ==========================================
    // CREAR DIETA DE PRUEBA
    // ==========================================

    private static CrearDietaDesdeContenidoDto CrearDieta(
        int alimentoId
    )
    {
        return new CrearDietaDesdeContenidoDto
        {
            Nombre = "Dieta IA prueba",

            FechaInicio = new DateOnly(2026, 12, 13),

            Contenido = new PlantillaDietaContenidoDto
            {
                ObjetivoCalorias = 300m,

                ObjetivoProteinas = 30m,

                ObjetivoCarbohidratos = 30m,

                ObjetivoGrasas = 6m,

                Comidas =
                [
                    CrearComida(
                        alimentoId,
                        TipoComida.Almuerzo,
                        1,
                        100m,
                        300m
                    ),

                    CrearComida(
                        alimentoId,
                        TipoComida.Cena,
                        2,
                        200m,
                        300m
                    )
                ]
            }
        };
    }

    private static PlantillaComidaDto CrearComida(
        int alimentoId,

        TipoComida tipo,

        int orden,

        decimal cantidadPrincipal,

        decimal cantidadAlternativa
    )
    {
        return new PlantillaComidaDto
        {
            Nombre = tipo.ToString(),

            Tipo = (int)tipo,

            Orden = orden,

            Secciones =
            [
                new PlantillaSeccionDto
                {
                    Nombre = "General",

                    Tipo = (int)TipoSeccionComida.General,

                    Orden = 1,

                    Opciones =
                    [
                        CrearMenu(
                            alimentoId,
                            cantidadPrincipal,
                            1,
                            true
                        ),

                        CrearMenu(
                            alimentoId,
                            cantidadAlternativa,
                            2,
                            false
                        )
                    ]
                }
            ]
        };
    }

    private static PlantillaOpcionDto CrearMenu(
        int alimentoId,

        decimal cantidad,

        int orden,

        bool predeterminado
    )
    {
        return new PlantillaOpcionDto
        {
            Nombre = $"Menú {orden}",

            Orden = orden,

            EsPredeterminada = predeterminado,

            Items =
            [
                new PlantillaItemDto
                {
                    AlimentoId = alimentoId,

                    Cantidad = cantidad,

                    UnidadMedida =
                        (int)UnidadMedida.Gramos,

                    Orden = 1
                }
            ]
        };
    }

    // ==========================================
    // CREAR ESCENARIO
    // ==========================================

    private static async Task<Escenario> CrearEscenarioAsync(
        BaseDatosPruebas bd
    )
    {
        await using var context = bd.CrearContexto();

        var nutricionista = new Nutricionista
        {
            Nombre = "Nutricionista",

            Apellido = "Prueba",

            UserName = "nutri@test.local",

            NormalizedUserName = "NUTRI@TEST.LOCAL"
        };

        var categoria = new CategoriaAlimento
        {
            Nombre = "Categoría prueba",

            Nutricionista = nutricionista,

            Activa = true
        };

        var alimento = new Alimento
        {
            Nombre = "Alimento prueba",

            Nutricionista = nutricionista,

            Categoria = categoria,

            CantidadBase = 100m,

            UnidadBase = UnidadMedida.Gramos,

            Calorias = 100m,

            Proteinas = 10m,

            Carbohidratos = 10m,

            Grasas = 2m,

            Activo = true
        };

        context.AddRange(
            nutricionista,

            categoria,

            alimento
        );

        await context.SaveChangesAsync();

        var constructor =
            new ConstructorContextoNutricional(context);

        var resultado =
            await constructor.ConstruirAsync(
                nutricionista.Id,

                alimentosPermitidosIds: [alimento.Id]
            );

        Assert.True(
            resultado.Exitoso,

            resultado.Error
        );

        return new Escenario(
            nutricionista.Id,

            alimento.Id,

            resultado.Contexto!
        );
    }

    private sealed record Escenario(
        int NutricionistaId,

        int AlimentoId,

        ContextoNutricionalIA Contexto
    );
}