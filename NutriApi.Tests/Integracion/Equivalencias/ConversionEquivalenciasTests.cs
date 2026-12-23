using Microsoft.EntityFrameworkCore;
using NutriApi.Services.Equivalencias;
using NutriApi.Tests.Infraestructura;
using NutriApp.Data;
using NutriApp.Enums;
using NutriApp.Enums.Alimentos;
using NutriApp.Models.Alimentos;
using Xunit;

namespace NutriApi.Tests.Integracion.Equivalencias;

public class ConversionEquivalenciasTests
{
    [Fact]
    public void NpgsqlFiltraEquivalenciasYAlimentosAntesDeMaterializarlos()
    {
        var opciones = new DbContextOptionsBuilder<NutriAppDbContext>()
            .UseNpgsql("Host=localhost;Database=prueba")
            .Options;
        using var contexto = new NutriAppDbContext(opciones);
        var sql = new EquivalenciaService(contexto)
            .ConsultarGrupoParaConversion(10, 1).Take(1).ToQueryString();

        Assert.Matches(@"WHERE\s+\w+\.""Activa""\s+AND\s+\w+\.""Activo""\s+AND\s+\w+\.""NutricionistaId""", sql);
    }

    [Fact]
    public async Task ConvertirAsync_SoloCargaMiembrosActivosPropiosYOrdenaLosDestinos()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();
        await using var contexto = bd.CrearContexto();
        await SembrarAsync(contexto);
        var servicio = new EquivalenciaService(contexto);
        var grupo = await servicio.ConsultarGrupoParaConversion(10, 1).SingleAsync();
        Assert.Equal(new[] { 1, 2, 3 }, grupo.Equivalencias.Select(e => e.AlimentoId).Order());

        var resultado = await servicio.ConvertirAsync(10, 1, 1, 100m);
        Assert.True(resultado.Exitoso);
        Assert.NotNull(resultado.Datos);
        Assert.Equal(new[] { "Arroz", "Papa" }, resultado.Datos.Select(d => d.Alimento));
        Assert.Equal(new[] { 50m, 200m }, resultado.Datos.Select(d => d.Cantidad));
    }

    [Theory]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public async Task ConvertirAsync_OrigenExcluidoConservaElErrorDeValidacion(int origen)
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();
        await using var contexto = bd.CrearContexto();
        await SembrarAsync(contexto);
        var resultado = await new EquivalenciaService(contexto).ConvertirAsync(10, 1, origen, 100m);
        Assert.Equal(TipoErrorEquivalencia.Validacion, resultado.TipoError);
        Assert.Equal("El alimento origen no pertenece al grupo.", resultado.Error);
    }

    [Fact]
    public async Task ConvertirAsync_DistingueGrupoInactivoDeGrupoAjeno()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();
        await using var contexto = bd.CrearContexto();
        contexto.GruposEquivalencias.Add(new GrupoEquivalencia
        {
            Id = 1, NutricionistaId = 10, Activo = false
        });
        await contexto.SaveChangesAsync();
        var servicio = new EquivalenciaService(contexto);
        var inactivo = await servicio.ConvertirAsync(10, 1, 1, 100m);
        Assert.Equal(TipoErrorEquivalencia.Validacion, inactivo.TipoError);
        Assert.Equal("El grupo de equivalencias está inactivo.", inactivo.Error);
        var ajeno = await servicio.ConvertirAsync(20, 1, 1, 100m);
        Assert.Equal(TipoErrorEquivalencia.NoEncontrado, ajeno.TipoError);
    }

    private static async Task SembrarAsync(NutriAppDbContext contexto)
    {
        var grupo = new GrupoEquivalencia
        {
            Id = 1, NutricionistaId = 10, Criterio = CriterioEquivalencia.Carbohidratos
        };
        void Agregar(int id, string nombre, decimal carbohidratos, bool activa = true,
            bool alimentoActivo = true, int propietario = 10)
        {
            grupo.Equivalencias.Add(new EquivalenciaAlimento
            {
                Activa = activa,
                Alimento = new Alimento
                {
                    Id = id, Nombre = nombre, NutricionistaId = propietario, Activo = alimentoActivo,
                    CantidadBase = 100m, UnidadBase = UnidadMedida.Gramos, Carbohidratos = carbohidratos
                }
            });
        }
        Agregar(1, "Origen", 20m);
        Agregar(2, "Papa", 10m);
        Agregar(3, "Arroz", 40m);
        Agregar(4, "Equivalencia inactiva", 20m, activa: false);
        Agregar(5, "Alimento inactivo", 20m, alimentoActivo: false);
        Agregar(6, "Ajeno", 20m, propietario: 20);
        contexto.GruposEquivalencias.Add(grupo);
        await contexto.SaveChangesAsync();
        contexto.ChangeTracker.Clear();
    }
}
