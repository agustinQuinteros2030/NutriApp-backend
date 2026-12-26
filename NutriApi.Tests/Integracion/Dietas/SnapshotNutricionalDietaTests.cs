using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using NutriApi.Services.Dietas;
using NutriApi.Tests.Infraestructura;
using NutriApp.Data;
using NutriApp.Enums;
using NutriApp.Enums.Alimentos;
using NutriApp.Models.Alimentos;
using NutriApp.Models.Dietas;
using NutriApp.Models.Usuarios;

namespace NutriApi.Tests.Integracion.Dietas;

public class SnapshotNutricionalDietaTests
{
    [Fact]
    public void Migracion_GeneraReconstruccionYReversionSinConexion()
    {
        using var db = new NutriAppDbContext(new DbContextOptionsBuilder<NutriAppDbContext>()
            .UseNpgsql("Host=127.0.0.1;Port=1;Database=offline").Options);
        const string anterior = "20261226130205_UnicidadNombresCatalogo";
        const string actual = "20261226193411_InstantaneasNutricionalesDieta";
        var migrador = db.GetService<IMigrator>();
        var alta = migrador.GenerateScript(anterior, actual);
        var baja = migrador.GenerateScript(actual, anterior);
        Assert.False(db.Database.HasPendingModelChanges());
        Assert.Contains("PRIMARY KEY (\"DietaId\", \"AlimentoId\")", alta);
        Assert.Contains("FOREIGN KEY (\"DietaId\", \"AlimentoOrigenId\")", alta);
        Assert.Contains("FOREIGN KEY (\"DietaId\", \"AlimentoDestinoId\")", alta);
        Assert.Contains("WHERE d.\"Estado\" IN (2, 3)", alta);
        Assert.Contains("CURRENT_TIMESTAMP, 2, 1", alta);
        Assert.Contains("RAISE EXCEPTION", alta);
        Assert.Contains("INSERT INTO \"DietasAlimentosSnapshot\"", alta);
        Assert.Contains("INSERT INTO \"DietasAlternativasSnapshot\"", alta);
        Assert.Contains("UPDATE \"Dietas\" SET \"VersionSnapshotNutricional\" = 1 WHERE \"Estado\" IN (2, 3)", alta);
        Assert.DoesNotContain("DELETE FROM", alta);
        Assert.Contains("DROP TABLE \"DietasAlternativasSnapshot\"", baja);
        Assert.Contains("DROP TABLE \"DietasAlimentosSnapshot\"", baja);
        Assert.Equal(System.Data.ConnectionState.Closed, db.Database.GetDbConnection().State);
    }

    [Theory]
    [InlineData(UnidadMedida.Gramos, EstadoDieta.Activa)]
    [InlineData(UnidadMedida.Mililitros, EstadoDieta.Archivada)]
    [InlineData(UnidadMedida.Unidad, EstadoDieta.Activa)]
    [InlineData(UnidadMedida.Porcion, EstadoDieta.Archivada)]
    public async Task Captura_DeduplicaYConservaComposicionYCriterio(UnidadMedida unidad, EstadoDieta estado)
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();
        await using var db = bd.CrearContexto();
        var e = await PrepararAsync(db, unidad, estado);
        var servicio = new SnapshotNutricionalDietaService(db, TimeProvider.System);
        var primera = await servicio.CapturarAsync(e.Profesional, e.Paciente, e.Dieta);
        Assert.Equal(2, primera.Alimentos.Count);
        Assert.Single(primera.Alternativas);
        var origen = await db.Alimentos.SingleAsync(a => a.Id == e.Origen);
        origen.Calorias = 999m;
        origen.Nombre = "Nuevo";
        origen.CantidadBase = 17;
        (await db.GruposEquivalencias.SingleAsync()).Criterio = CriterioEquivalencia.Grasas;
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        await servicio.CapturarAsync(e.Profesional, e.Paciente, e.Dieta);
        var lectura = await servicio.ObtenerAsync(e.Profesional, e.Paciente, e.Dieta);
        var copia = lectura!.Alimentos[e.Origen];
        Assert.Equal("Original", copia.Nombre);
        Assert.Equal(unidad, copia.UnidadBase);
        Assert.Equal(1.25m, copia.CantidadBase);
        Assert.Equal(72.35m, copia.Calorias);
        Assert.Equal(0m, copia.Carbohidratos);
        Assert.Null(copia.Grasas);
        Assert.Equal(OrigenCapturaNutricional.Original, copia.OrigenCaptura);
        Assert.Equal(primera.Alimentos[e.Origen].FechaCapturaUtc, copia.FechaCapturaUtc);
        Assert.Equal(CriterioEquivalencia.Calorias, Assert.Single(lectura.Alternativas).Value.Criterio);
    }

    [Fact]
    public async Task Borrador_NoCapturaNiExponeOtrasDietas()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();
        await using var db = bd.CrearContexto();
        var e = await PrepararAsync(db, estado: EstadoDieta.Borrador);
        var servicio = new SnapshotNutricionalDietaService(db, TimeProvider.System);
        Assert.Null(await servicio.ObtenerAsync(e.Profesional, e.Paciente, e.Dieta));
        await Assert.ThrowsAsync<InvalidOperationException>(() => servicio.CapturarAsync(e.Profesional, e.Paciente, e.Dieta));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => servicio.ObtenerAsync(e.Profesional + 1, e.Paciente, e.Dieta));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => servicio.CapturarAsync(e.Profesional, e.Paciente + 1, e.Dieta));
        Assert.Empty(await db.DietasAlimentosSnapshot.ToListAsync());
    }

    [Fact]
    public async Task Sincronizar_IncorporaSoloReferenciasNuevasYEliminaLasQueDejanDeUsarse()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();
        await using var db = bd.CrearContexto();
        var e = await PrepararAsync(db);
        var servicio = new SnapshotNutricionalDietaService(db, TimeProvider.System);
        var previa = await servicio.CapturarAsync(e.Profesional, e.Paciente, e.Dieta);
        var origen = await db.Alimentos.SingleAsync(a => a.Id == e.Origen);
        origen.Calorias = 333m;
        var nuevo = new Alimento { NutricionistaId = e.Profesional, CategoriaAlimentoId = origen.CategoriaAlimentoId,
            Nombre = "Agregado", CantidadBase = 2, UnidadBase = UnidadMedida.Unidad, Calorias = 114m };
        var item = new ItemOpcionComida { Alimento = nuevo, UnidadMedida = nuevo.UnidadBase, Cantidad = 1,
            OpcionSeccionComidaId = (await db.ItemsOpcionesComidas.FirstAsync()).OpcionSeccionComidaId };
        db.ItemsOpcionesComidas.Add(item);
        await db.SaveChangesAsync();
        var actual = await servicio.SincronizarAsync(e.Profesional, e.Paciente, e.Dieta, previa);
        Assert.Equal(72.35m, actual.Alimentos[e.Origen].Calorias);
        Assert.Equal(114m, actual.Alimentos[nuevo.Id].Calorias);
        db.Remove(item);
        await db.SaveChangesAsync();
        await servicio.SincronizarAsync(e.Profesional, e.Paciente, e.Dieta, actual);
        Assert.Equal(2, await db.DietasAlimentosSnapshot.CountAsync());
    }

    [Fact]
    public async Task Sustitucion_ConservaCriterioHastaElegirOtroGrupo()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();
        await using var db = bd.CrearContexto();
        var e = await PrepararAsync(db);
        var servicio = new SnapshotNutricionalDietaService(db, TimeProvider.System);
        var previa = await servicio.CapturarAsync(e.Profesional, e.Paciente, e.Dieta);
        var referencia = await db.AlternativasItemsComidas.Include(a => a.ItemOpcionComida)
            .Include(a => a.GrupoEquivalencia).SingleAsync();
        referencia.GrupoEquivalencia.Criterio = CriterioEquivalencia.Grasas;
        referencia.ItemOpcionComida.AlimentoId = referencia.AlimentoId;
        await db.SaveChangesAsync();
        var cambio = await servicio.SincronizarAsync(e.Profesional, e.Paciente, e.Dieta, previa);
        Assert.Equal(referencia.AlimentoId, cambio.Alternativas[referencia.Id].AlimentoOrigenId);
        Assert.Equal(CriterioEquivalencia.Calorias, cambio.Alternativas[referencia.Id].Criterio);

        referencia.GrupoEquivalencia = new GrupoEquivalencia { NutricionistaId = e.Profesional,
            Nombre = "Nuevo grupo", Criterio = CriterioEquivalencia.Proteinas };
        await db.SaveChangesAsync();
        await servicio.SincronizarAsync(e.Profesional, e.Paciente, e.Dieta, cambio);
        db.ChangeTracker.Clear();
        var lectura = await servicio.ObtenerAsync(e.Profesional, e.Paciente, e.Dieta);
        Assert.Equal(CriterioEquivalencia.Proteinas, lectura!.Alternativas[referencia.Id].Criterio);
        Assert.Equal("Nuevo grupo", lectura.Alternativas[referencia.Id].NombreGrupo);
    }

    [Theory]
    [InlineData("grupo")]
    [InlineData("alimento")]
    [InlineData("unidad")]
    [InlineData("base")]
    public async Task Captura_RechazaReferenciasAjenasOBasesInvalidasSinEscrituraParcial(string caso)
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();
        await using var db = bd.CrearContexto();
        var e = await PrepararAsync(db);
        var origen = await db.Alimentos.SingleAsync(a => a.Id == e.Origen);
        switch (caso)
        {
            case "grupo": (await db.GruposEquivalencias.SingleAsync()).NutricionistaId = 999; break;
            case "alimento": (await db.Alimentos.SingleAsync(a => a.Id != e.Origen)).NutricionistaId = 999; break;
            case "unidad": origen.UnidadBase = UnidadMedida.Porcion; break;
            case "base": origen.CantidadBase = 0; break;
        }
        await db.SaveChangesAsync();
        var servicio = new SnapshotNutricionalDietaService(db, TimeProvider.System);
        await Assert.ThrowsAsync<SnapshotNutricionalInvalidoException>(() => servicio.CapturarAsync(e.Profesional, e.Paciente, e.Dieta));
        Assert.False(db.ChangeTracker.HasChanges());
        Assert.Null((await db.Dietas.SingleAsync()).VersionSnapshotNutricional);
        Assert.Empty(await db.DietasAlimentosSnapshot.ToListAsync());
        Assert.Empty(await db.DietasAlternativasSnapshot.ToListAsync());
    }

    [Theory]
    [InlineData(EstadoDieta.Activa)]
    [InlineData(EstadoDieta.Archivada)]
    public async Task SinVersion_NoConsultaElCatalogoNiReconstruyeAlEditar(EstadoDieta estado)
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();
        await using var db = bd.CrearContexto();
        var e = await PrepararAsync(db, estado: estado);
        var dietas = new DietaService(db);
        var planes = new NutriApi.Services.PlanPaciente.PlanPacienteService(db);
        await Assert.ThrowsAsync<SnapshotNutricionalInvalidoException>(() =>
            dietas.ObtenerPorIdAsync(e.Profesional, e.Paciente, e.Dieta));
        await Assert.ThrowsAsync<SnapshotNutricionalInvalidoException>(() =>
            dietas.ObtenerEditorAsync(e.Profesional, e.Paciente, e.Dieta));
        await Assert.ThrowsAsync<SnapshotNutricionalInvalidoException>(() =>
            planes.ObtenerPlanPorDietaAsync(e.Profesional, e.Paciente, e.Dieta));
        if (estado == EstadoDieta.Activa)
        {
            await Assert.ThrowsAsync<SnapshotNutricionalInvalidoException>(() =>
                planes.ObtenerMiPlanAsync(e.Paciente));
            var servicio = new SnapshotNutricionalDietaService(db, TimeProvider.System);
            await Assert.ThrowsAsync<SnapshotNutricionalInvalidoException>(() =>
                servicio.AntesDeEditarAsync(e.Profesional, e.Paciente, e.Dieta));
            await Assert.ThrowsAsync<SnapshotNutricionalInvalidoException>(() =>
                dietas.ArchivarAsync(e.Profesional, e.Paciente, e.Dieta));
            Assert.Equal(EstadoDieta.Activa, (await db.Dietas.SingleAsync()).Estado);
        }
        Assert.DoesNotContain(db.ChangeTracker.Entries(), x => x.State == EntityState.Added);
        Assert.Null((await db.Dietas.SingleAsync()).VersionSnapshotNutricional);
    }

    [Fact]
    public async Task CapturaIncompleta_NoSeRellenaDesdeElCatalogo()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();
        await using var db = bd.CrearContexto();
        var e = await PrepararAsync(db);
        var servicio = new SnapshotNutricionalDietaService(db, TimeProvider.System);
        var previa = await servicio.CapturarAsync(e.Profesional, e.Paciente, e.Dieta);
        db.Remove(await db.DietasAlternativasSnapshot.SingleAsync());
        await db.SaveChangesAsync();
        await Assert.ThrowsAsync<SnapshotNutricionalInvalidoException>(() => servicio.ObtenerAsync(e.Profesional, e.Paciente, e.Dieta));
        await Assert.ThrowsAsync<SnapshotNutricionalInvalidoException>(() => servicio.CapturarAsync(e.Profesional, e.Paciente, e.Dieta));
        await Assert.ThrowsAsync<SnapshotNutricionalInvalidoException>(() => servicio.SincronizarAsync(e.Profesional, e.Paciente, e.Dieta, previa));
    }

    private static async Task<(int Profesional, int Paciente, int Dieta, int Origen)> PrepararAsync(
        NutriAppDbContext db, UnidadMedida unidad = UnidadMedida.Gramos, EstadoDieta estado = EstadoDieta.Activa)
    {
        var profesional = new Nutricionista { UserName = "nutri" };
        var paciente = new Paciente { Nutricionista = profesional, UserName = "paciente" };
        var dieta = new Dieta { Nombre = "Plan", Paciente = paciente, Estado = estado };
        var comida = new Comida { Dieta = dieta, Nombre = "Almuerzo", Tipo = TipoComida.Almuerzo };
        var seccion = new SeccionComida { Comida = comida, Nombre = "Base", Tipo = TipoSeccionComida.General };
        var opcion = new OpcionSeccionComida { SeccionComida = seccion, Nombre = "Menú" };
        var categoria = new CategoriaAlimento { Nutricionista = profesional, Nombre = "Catálogo" };
        var origen = new Alimento { Nutricionista = profesional, Categoria = categoria, Nombre = "Original",
            CantidadBase = 1.25m, UnidadBase = unidad, Calorias = 72.35m, Carbohidratos = 0, Grasas = null };
        var destino = new Alimento { Nutricionista = profesional, Categoria = categoria, Nombre = "Destino",
            CantidadBase = 100, UnidadBase = UnidadMedida.Gramos, Calorias = 100, Activo = false };
        var grupo = new GrupoEquivalencia { Nutricionista = profesional, Nombre = "Grupo", Criterio = CriterioEquivalencia.Calorias };
        ItemOpcionComida Item(int orden) => new() { OpcionSeccionComida = opcion, Alimento = origen,
            UnidadMedida = unidad, Cantidad = 2, Orden = orden };
        db.AddRange(new AlternativaItemComida { ItemOpcionComida = Item(1), Alimento = destino,
            GrupoEquivalencia = grupo, Activa = false }, Item(2));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        return (profesional.Id, paciente.Id, dieta.Id, origen.Id);
    }
}
