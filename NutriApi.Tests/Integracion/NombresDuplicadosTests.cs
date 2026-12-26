using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using NutriApi.Services.Alimentos;
using NutriApi.Services.Equivalencias;
using NutriApp.Enums.Alimentos;
using NutriApp.Models.Alimentos;
using NutriApi.Utilidades;
using NutriApp.Data;
using Xunit;

namespace NutriApi.Tests.Integracion;

public class NombresDuplicadosTests
{
    [Fact]
    public void Migracion_ProtegeLosTresNombresPorProfesionalSinCambiarDatos()
    {
        using var db = new NutriAppDbContext(new DbContextOptionsBuilder<NutriAppDbContext>()
            .UseNpgsql("Host=127.0.0.1;Port=1;Database=offline").Options);
        var migrador = db.GetService<IMigrator>();
        const string anterior = "20261223175743_OptimizarActivacionesYHistorialPagos";
        const string actual = "20261226130205_UnicidadNombresCatalogo";
        var alta = migrador.GenerateScript(anterior, actual);
        var baja = migrador.GenerateScript(actual, anterior);
        foreach (var tabla in new[] { "Alimentos", "CategoriasAlimentos", "GruposEquivalencias" })
        {
            var indice = $"UX_{tabla}_Nutricionista_NombreNormalizado";
            Assert.Contains($"CREATE UNIQUE INDEX \"{indice}\"", alta);
            Assert.Contains($"ON \"{tabla}\" (\"NutricionistaId\", lower(btrim(\"Nombre\")))", alta);
            Assert.Contains($"DROP INDEX \"{indice}\"", baja);
        }
        Assert.Equal(3, alta.Split("HAVING count(*) > 1").Length - 1);
        Assert.DoesNotContain("UPDATE ", alta);
        Assert.DoesNotContain("DELETE ", alta);
        Assert.False(db.Database.HasPendingModelChanges());
    }

    private static DbUpdateException Conflicto(string indice, string codigo = PostgresErrorCodes.UniqueViolation) =>
        new("Conflicto simulado", new PostgresException("Duplicado", "ERROR", "ERROR", codigo, constraintName: indice));

    [Fact]
    public void Duplicado_SoloReconoceLasRestriccionesDeNombre()
    {
        const string indice = "IX_Alimentos_NutricionistaId_Nombre";
        Assert.True(UnicidadNombreCatalogo.EsDuplicado(Conflicto(indice)));
        Assert.True(UnicidadNombreCatalogo.EsDuplicado(Conflicto("IX_CategoriasAlimentos_NutricionistaId_Nombre")));
        Assert.False(UnicidadNombreCatalogo.EsDuplicado(Conflicto(indice, PostgresErrorCodes.ForeignKeyViolation)));
        Assert.False(UnicidadNombreCatalogo.EsDuplicado(Conflicto("PK_Alimentos")));
    }

    [Theory]
    [InlineData("Alimentos", false)]
    [InlineData("CategoriasAlimentos", false)]
    [InlineData("GruposEquivalencias", false)]
    [InlineData("Alimentos", true)]
    [InlineData("CategoriasAlimentos", true)]
    [InlineData("GruposEquivalencias", true)]
    public async Task Guardar_DevuelveValidacionSiOtraSolicitudGuardoPrimero(string tabla, bool editar)
    {
        using var db = new NutriAppDbContext(new DbContextOptionsBuilder<NutriAppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        if (tabla == "Alimentos" || editar)
            db.CategoriasAlimentos.Add(new CategoriaAlimento { Id = 1, NutricionistaId = 7, Nombre = "Base" });
        if (editar)
        {
            db.Alimentos.Add(new Alimento { Id = 1, NutricionistaId = 7, CategoriaAlimentoId = 1,
                Nombre = "Original", UnidadBase = NutriApp.Enums.UnidadMedida.Gramos, CantidadBase = 100 });
            db.GruposEquivalencias.Add(new GrupoEquivalencia { Id = 1, NutricionistaId = 7,
                Nombre = "Original", Criterio = CriterioEquivalencia.Calorias });
        }
        await db.SaveChangesAsync();
        var intento = false;
        db.SavingChanges += (_, _) =>
        {
            intento = true;
            throw Conflicto($"UX_{tabla}_Nutricionista_NombreNormalizado");
        };
        const string nombre = "Yogur_0%!";
        var mensaje = tabla switch
        {
            "Alimentos" when editar => (await new AlimentoService(db).EditarAsync(7, 1, new()
            {
                Nombre = nombre, CategoriaAlimentoId = 1, CantidadBase = 100, UnidadBase = NutriApp.Enums.UnidadMedida.Gramos
            })).Error,
            "CategoriasAlimentos" when editar => (await new CategoriaAlimentoService(db).EditarAsync(7, 1,
                new() { Nombre = nombre })).Error,
            "GruposEquivalencias" when editar => (await new EquivalenciaService(db).EditarGrupoAsync(7, 1,
                new() { Nombre = nombre, Criterio = CriterioEquivalencia.Calorias })).Error,
            "Alimentos" => (await new AlimentoService(db).CrearAsync(7, new()
            {
                Nombre = nombre, CategoriaAlimentoId = 1, CantidadBase = 100, UnidadBase = NutriApp.Enums.UnidadMedida.Gramos
            })).Error,
            "CategoriasAlimentos" => (await new CategoriaAlimentoService(db).CrearAsync(7, new() { Nombre = nombre })).Error,
            _ => (await new EquivalenciaService(db).CrearGrupoAsync(7,
                new() { Nombre = nombre, Criterio = CriterioEquivalencia.Calorias })).Error
        };
        Assert.True(intento);
        Assert.StartsWith("Ya existe", mensaje);
    }

    [Theory]
    [InlineData("Yogur 0% grasa", "Yogur 0!% grasa")]
    [InlineData("Grupo_A", "Grupo!_A")]
    [InlineData("¡Nuevo!", "¡Nuevo!!")]
    [InlineData("!%_!", "!!!%!_!!")]
    [InlineData(@"A\B", @"A\B")]
    [InlineData("Lácteos", "Lácteos")]
    public void Escapar_ConservaElNombreLiteral(string nombre, string esperado)
    {
        Assert.Equal(esperado, PatronesBusqueda.Escapar(nombre));
    }

    [Fact]
    public void Npgsql_TraduceComparacionConEscapeExplicito()
    {
        using var db = new NutriAppDbContext(new DbContextOptionsBuilder<NutriAppDbContext>()
            .UseNpgsql("Host=127.0.0.1;Port=1;Database=offline").Options);
        var patron = PatronesBusqueda.Escapar("Yogur_0%!");
        var sql = db.Alimentos.Where(a => EF.Functions.ILike(a.Nombre, patron, "!")).ToQueryString();
        Assert.Contains("ILIKE", sql);
        Assert.Contains("ESCAPE '!'", sql);
        Assert.Contains("Yogur!_0!%!!", sql);
    }
}
