using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NutriApi.Services.InteligenciaArtificial;
using NutriApi.Tests.Infraestructura;
using NutriApp.Enums;
using NutriApp.Models.Alimentos;
using NutriApp.Models.Usuarios;
using Xunit;

namespace NutriApi.Tests.Integracion.InteligenciaArtificial;

[Trait("Categoria", "Integracion")]
public sealed class ConstructorContextoNutricionalTests
{
    [Fact]
    public async Task ConstruirAsync_SoloIncluyeAlimentosCompatibles()
    {
        await using var bd =
            await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        var constructor =
            new ConstructorContextoNutricional(context);

        var resultado = await constructor.ConstruirAsync(
            e.NutricionistaId
        );

        Assert.True(resultado.Exitoso, resultado.Error);

        var alimentos = resultado.Contexto!.Alimentos;

        Assert.Equal(2, alimentos.Count);

        Assert.Contains(alimentos, a =>
            a.AlimentoId == e.ArrozId);

        Assert.Contains(alimentos, a =>
            a.AlimentoId == e.PolloId);

        Assert.DoesNotContain(alimentos, a =>
            a.AlimentoId == e.AjenoId);

        Assert.DoesNotContain(alimentos, a =>
            a.AlimentoId == e.InactivoId);

        Assert.DoesNotContain(alimentos, a =>
            a.AlimentoId == e.IncompletoId);

        Assert.DoesNotContain(alimentos, a =>
            a.AlimentoId == e.CategoriaInactivaId);

        Assert.Equal(
            alimentos.Count,
            alimentos.Select(a => a.Referencia)
                .Distinct()
                .Count()
        );

        Assert.Empty(context.ChangeTracker.Entries());

        Assert.Equal(
            0,
            await context.PlantillasDietas.CountAsync()
        );

        Assert.Equal(
            0,
            await context.Dietas.CountAsync()
        );
    }

    [Fact]
    public async Task ConstruirAsync_ObligatoriosYExcluidos_RespetaSeleccion()
    {
        await using var bd =
            await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        var constructor =
            new ConstructorContextoNutricional(context);

        var resultado = await constructor.ConstruirAsync(
            e.NutricionistaId,

            alimentosObligatoriosIds: [e.PolloId],

            alimentosExcluidosIds: [e.ArrozId]
        );

        Assert.True(resultado.Exitoso, resultado.Error);

        var alimento = Assert.Single(
            resultado.Contexto!.Alimentos
        );

        Assert.Equal(e.PolloId, alimento.AlimentoId);

        Assert.True(alimento.EsObligatorio);

        Assert.Equal("A001", alimento.Referencia);

        Assert.Equal(
            alimento,
            resultado.Contexto.ResolverReferencia("A001")
        );

        Assert.Null(
            resultado.Contexto.ResolverReferencia("A999")
        );
    }

    [Theory]
    [InlineData("Ajeno")]
    [InlineData("Inactivo")]
    [InlineData("Incompleto")]
    [InlineData("CategoriaInactiva")]
    [InlineData("Inexistente")]
    public async Task ConstruirAsync_ObligatorioInvalido_Rechaza(
        string escenario
    )
    {
        await using var bd =
            await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        var constructor =
            new ConstructorContextoNutricional(context);

        var alimentoId = escenario switch
        {
            "Ajeno" => e.AjenoId,

            "Inactivo" => e.InactivoId,

            "Incompleto" => e.IncompletoId,

            "CategoriaInactiva" => e.CategoriaInactivaId,

            "Inexistente" => int.MaxValue,

            _ => throw new ArgumentException(
                nameof(escenario)
            )
        };

        var resultado = await constructor.ConstruirAsync(
            e.NutricionistaId,
            alimentosObligatoriosIds: [alimentoId]
        );

        Assert.False(resultado.Exitoso);

        Assert.Null(resultado.Contexto);

        Assert.NotNull(resultado.Error);
    }

    [Fact]
    public async Task ConstruirAsync_RestriccionesContradictorias_Rechaza()
    {
        await using var bd =
            await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        var constructor =
            new ConstructorContextoNutricional(context);

        var resultado = await constructor.ConstruirAsync(
            e.NutricionistaId,

            alimentosObligatoriosIds: [e.ArrozId],

            alimentosExcluidosIds: [e.ArrozId]
        );

        Assert.False(resultado.Exitoso);

        Assert.Null(resultado.Contexto);
    }

    [Fact]
    public async Task ConstruirAsync_Permitidos_LimitaCatalogo()
    {
        await using var bd =
            await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        var constructor =
            new ConstructorContextoNutricional(context);

        var resultado = await constructor.ConstruirAsync(
            e.NutricionistaId,
            alimentosPermitidosIds: [e.ArrozId]
        );

        Assert.True(resultado.Exitoso, resultado.Error);

        var alimento = Assert.Single(
            resultado.Contexto!.Alimentos
        );

        Assert.Equal(e.ArrozId, alimento.AlimentoId);
    }

    [Fact]
    public async Task CrearJsonProveedor_NoExponeIdentificadoresInternos()
    {
        await using var bd =
            await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        var constructor =
            new ConstructorContextoNutricional(context);

        var resultado = await constructor.ConstruirAsync(
            e.NutricionistaId
        );

        Assert.True(resultado.Exitoso, resultado.Error);

        var json = resultado.Contexto!
            .CrearJsonProveedor();

        using var documento =
            JsonDocument.Parse(json);

        var propiedadesPermitidas = new[]
        {
            "referencia",
            "nombre",
            "cantidadBase",
            "unidadBase",
            "calorias",
            "proteinas",
            "carbohidratos",
            "grasas",
            "obligatorio"
        };

        foreach (var alimento in
            documento.RootElement.EnumerateArray())
        {
            Assert.Equal(
                propiedadesPermitidas
                    .OrderBy(x => x)
                    .ToArray(),

                alimento.EnumerateObject()
                    .Select(p => p.Name)
                    .OrderBy(x => x)
                    .ToArray()
            );
        }
    }

    [Fact]
    public async Task ConstruirAsync_SolicitudCancelada_PropagaCancelacion()
    {
        await using var bd =
            await BaseDatosPruebas.CrearAsync();

        await using var context = bd.CrearContexto();

        var constructor =
            new ConstructorContextoNutricional(context);

        using var cts = new CancellationTokenSource();

        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => constructor.ConstruirAsync(
                1,
                cancellationToken: cts.Token
            )
        );
    }

    [Fact]
    public async Task ConstruirAsync_CatalogoAmplio_RespetaMaximoYPrioridad()
    {
        await using var bd =
            await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        int obligatorioId;

        await using (var escritura = bd.CrearContexto())
        {
            var categoria = await escritura.CategoriasAlimentos
                .FirstAsync(c =>
                    c.NutricionistaId == e.NutricionistaId
                    && c.Activa
                );

            var alimentos = Enumerable.Range(1, 70)
                .Select(i => new Alimento
                {
                    NutricionistaId = e.NutricionistaId,

                    CategoriaAlimentoId = categoria.Id,

                    Nombre = $"Alimento adicional {i}",

                    CantidadBase = 100m,

                    UnidadBase = UnidadMedida.Gramos,

                    Calorias = 200m,

                    Proteinas = 10m,

                    Carbohidratos = 30m,

                    Grasas = 4m,

                    Activo = true
                })
                .ToList();

            escritura.Alimentos.AddRange(alimentos);

            await escritura.SaveChangesAsync();

            obligatorioId = alimentos.Last().Id;
        }

        await using var context = bd.CrearContexto();

        var constructor =
            new ConstructorContextoNutricional(context);

        var resultado = await constructor.ConstruirAsync(
            e.NutricionistaId,
            alimentosObligatoriosIds: [obligatorioId]
        );

        Assert.True(resultado.Exitoso, resultado.Error);

        var seleccion = resultado.Contexto!.Alimentos;

        Assert.Equal(
            ConstructorContextoNutricional.MaxAlimentos,
            seleccion.Count
        );

        Assert.Equal(
            obligatorioId,
            seleccion[0].AlimentoId
        );

        Assert.True(seleccion[0].EsObligatorio);

        Assert.Equal(
            seleccion.Count,
            seleccion.Select(a => a.AlimentoId)
                .Distinct()
                .Count()
        );
    }

    private static async Task<Escenario> CrearEscenarioAsync(
        BaseDatosPruebas bd
    )
    {
        await using var context = bd.CrearContexto();

        var nutricionista = new Nutricionista
        {
            Nombre = "Nutricionista",
            Apellido = "Prueba A",
            UserName = "nutri.a@test.local",
            NormalizedUserName = "NUTRI.A@TEST.LOCAL"
        };

        var nutricionistaAjeno = new Nutricionista
        {
            Nombre = "Nutricionista",
            Apellido = "Prueba B",
            UserName = "nutri.b@test.local",
            NormalizedUserName = "NUTRI.B@TEST.LOCAL"
        };

        var categoria = new CategoriaAlimento
        {
            Nombre = "Alimentos",
            Nutricionista = nutricionista,
            Activa = true
        };

        var categoriaAjena = new CategoriaAlimento
        {
            Nombre = "Alimentos ajenos",
            Nutricionista = nutricionistaAjeno,
            Activa = true
        };

        var categoriaInactiva = new CategoriaAlimento
        {
            Nombre = "Categoría inactiva",
            Nutricionista = nutricionista,
            Activa = false
        };

        var arroz = CrearAlimento(
            "Arroz",
            nutricionista,
            categoria
        );

        var pollo = CrearAlimento(
            "Pollo",
            nutricionista,
            categoria
        );

        var ajeno = CrearAlimento(
            "Alimento ajeno",
            nutricionistaAjeno,
            categoriaAjena
        );

        var inactivo = CrearAlimento(
            "Alimento inactivo",
            nutricionista,
            categoria
        );

        inactivo.Activo = false;

        var incompleto = CrearAlimento(
            "Alimento incompleto",
            nutricionista,
            categoria
        );

        incompleto.Proteinas = null;

        var alimentoCategoriaInactiva = CrearAlimento(
            "Alimento de categoría inactiva",
            nutricionista,
            categoriaInactiva
        );

        context.AddRange(
            nutricionista,
            nutricionistaAjeno,
            categoria,
            categoriaAjena,
            categoriaInactiva,
            arroz,
            pollo,
            ajeno,
            inactivo,
            incompleto,
            alimentoCategoriaInactiva
        );

        await context.SaveChangesAsync();

        return new Escenario(
            nutricionista.Id,
            arroz.Id,
            pollo.Id,
            ajeno.Id,
            inactivo.Id,
            incompleto.Id,
            alimentoCategoriaInactiva.Id
        );
    }

    private static Alimento CrearAlimento(
        string nombre,
        Nutricionista nutricionista,
        CategoriaAlimento categoria
    )
    {
        return new Alimento
        {
            Nombre = nombre,

            Nutricionista = nutricionista,

            Categoria = categoria,

            CantidadBase = 100m,

            UnidadBase = UnidadMedida.Gramos,

            Calorias = 200m,

            Proteinas = 20m,

            Carbohidratos = 25m,

            Grasas = 2.22m,

            Activo = true
        };
    }

    private sealed record Escenario(
        int NutricionistaId,
        int ArrozId,
        int PolloId,
        int AjenoId,
        int InactivoId,
        int IncompletoId,
        int CategoriaInactivaId
    );
}