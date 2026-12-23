using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using NutriApi.DTOs.Dietas;
using NutriApi.Services.Dietas;
using NutriApp.Data;
using NutriApp.Enums;
using NutriApp.Models.Alimentos;
using NutriApp.Models.Usuarios;

namespace NutriApi.Tests.Integracion.Dietas;

public sealed class PlanificacionGuardadaPostgreSqlTests
{
    [PostgreSqlTemporal]
    public async Task PlanificacionGuardadaPostgreSql_MigracionClavesJsonbConcurrenciaYRollback()
    {
        var opciones = new DbContextOptionsBuilder<NutriAppDbContext>()
            .UseNpgsql(new NpgsqlConnectionStringBuilder
            {
                Host = "127.0.0.1", Port = int.Parse(Environment.GetEnvironmentVariable("THRESH_6253_PG_PORT")!),
                Username = "thresh_test", Database = $"thresh_6253_{Guid.NewGuid():N}", Timeout = 5
            }.ConnectionString, npgsql => npgsql.EnableRetryOnFailure()).Options;
        await using var db = new NutriAppDbContext(opciones);
        Assert.False(await db.GetService<IRelationalDatabaseCreator>().ExistsAsync());
        try
        {
            await db.Database.MigrateAsync();
            Assert.Empty(await db.Database.GetPendingMigrationsAsync());
            var profesional = new Nutricionista { UserName = "nutri-pg-test", Nombre = "Profesional" };
            var paciente = new Paciente { UserName = "paciente-pg-test", Nombre = "Paciente", Nutricionista = profesional };
            var alimento = new Alimento
            {
                Nutricionista = profesional, Nombre = "Alimento de prueba",
                Categoria = new CategoriaAlimento { Nutricionista = profesional, Nombre = "Categoría de prueba" },
                CantidadBase = 100m, UnidadBase = UnidadMedida.Gramos, Calorias = 100m, Proteinas = 10m, Carbohidratos = 10m, Grasas = 2m
            };
            db.AddRange(paciente, alimento);
            await db.SaveChangesAsync();
            var servicio = new DietaService(db);
            var entrada = Solicitud(alimento.Id);
            var inicial = await servicio.GuardarEditorAsync(profesional.Id, paciente.Id, null, entrada, null);
            var editor = Assert.IsType<DietaEditorDto>(inicial.Datos);
            var id = editor.Dieta.Id;
            var idComida = Assert.Single(editor.Comidas).Id;
            var plan = Assert.IsType<PlanificacionNutricionalGuardadaDto>(editor.PlanificacionNutricional);
            Assert.Equal(idComida, Assert.Single(plan.Comidas).ComidaId);
            Assert.Equal(1800m, editor.Comidas[0].ObjetivoCalorias);
            var tipoJson = await db.Database.SqlQueryRaw<string>("""
                SELECT pg_typeof("ContenidoJson")::text AS "Value" FROM "PlanificacionesNutricionalesDietas"
                """).SingleAsync();
            Assert.Equal("jsonb", tipoJson);

            var manual = await servicio.GuardarEditorAsync(profesional.Id, paciente.Id, null,
                entrada with { PlanificacionNutricional = null }, null);
            var comidaAjena = Assert.Single(manual.Datos!.Comidas).Id;
            await ProbarRechazo(db, PostgresErrorCodes.ForeignKeyViolation, $$"""
                INSERT INTO "PlanificacionesNutricionalesComidas" ("DietaId", "ComidaId", "ContenidoJson")
                VALUES ({{id}}, {{comidaAjena}}, '{}'::jsonb)
                """);
            await ProbarRechazo(db, PostgresErrorCodes.UniqueViolation, $"""
                INSERT INTO "PlanificacionesNutricionalesDietas"
                SELECT * FROM "PlanificacionesNutricionalesDietas" WHERE "DietaId" = {id}
                """);

            var actualizar = UsarIds(entrada, editor);
            await using var otro = new NutriAppDbContext(opciones);
            var concurrentes = await Task.WhenAll(
                servicio.GuardarEditorAsync(profesional.Id, paciente.Id, id, actualizar, editor.ETag),
                new DietaService(otro).GuardarEditorAsync(profesional.Id, paciente.Id, id, actualizar, editor.ETag));
            var confirmada = Assert.Single(concurrentes, r => r.Datos is not null).Datos!;
            Assert.Single(concurrentes, r => r.TipoError == TipoErrorDieta.PrecondicionFallida);
            Assert.NotEqual(plan.Revision, confirmada.PlanificacionNutricional!.Revision);

            var cambiarComida = entrada with { EliminacionesConfirmadas = [new("Comida", idComida)] };
            var cambio = await servicio.GuardarEditorAsync(profesional.Id, paciente.Id, id, cambiarComida, confirmada.ETag);
            confirmada = Assert.IsType<DietaEditorDto>(cambio.Datos);
            Assert.NotEqual(idComida, Assert.Single(confirmada.Comidas).Id);
            Assert.Equal(confirmada.Comidas[0].Id, Assert.Single(confirmada.PlanificacionNutricional!.Comidas).ComidaId);
            actualizar = UsarIds(entrada, confirmada);

            // Fuerza un fallo después de que EF preparó las escrituras de todo el agregado.
            await db.Database.ExecuteSqlRawAsync("""
                ALTER TABLE "PlanificacionesNutricionalesDietas"
                ADD CONSTRAINT "CK_PruebaRollback6253" CHECK (false) NOT VALID
                """);
            var revision = confirmada.PlanificacionNutricional.Revision;
            var estado = actualizar with { Nombre = "No debe guardarse", PlanificacionNutricional = actualizar.PlanificacionNutricional! with
            {
                Distribucion = actualizar.PlanificacionNutricional.Distribucion! with { Objetivos = new(Calorias: 2500m, Proteinas: 120m, Carbohidratos: 220m, Grasas: 60m) }
            } };
            var errorEdicion = await Assert.ThrowsAsync<DbUpdateException>(() =>
                servicio.GuardarEditorAsync(profesional.Id, paciente.Id, id, estado, confirmada.ETag));
            Assert.Equal(PostgresErrorCodes.CheckViolation, Assert.IsType<PostgresException>(errorEdicion.InnerException).SqlState);
            await Assert.ThrowsAsync<DbUpdateException>(() =>
                servicio.GuardarEditorAsync(profesional.Id, paciente.Id, null, entrada, null));

            await using var verifica = new NutriAppDbContext(opciones);
            var recuperada = (await new DietaService(verifica).ObtenerEditorAsync(profesional.Id, paciente.Id, id)).Datos!;
            Assert.Equal(revision, recuperada.PlanificacionNutricional!.Revision);
            Assert.Equal(1800m, recuperada.Dieta.ObjetivoCalorias);
            Assert.Equal(1800m, recuperada.Comidas[0].ObjetivoCalorias);
            Assert.Equal(2, await verifica.Dietas.CountAsync());
            Assert.Equal(2, await verifica.Comidas.CountAsync());
            Assert.Single(await verifica.PlanificacionesNutricionalesComidas.ToArrayAsync());

            var eliminado = await new DietaService(verifica).EliminarAsync(profesional.Id, paciente.Id, id);
            Assert.True(eliminado.Exitoso);
            Assert.Empty(await verifica.PlanificacionesNutricionalesDietas.ToArrayAsync());
            Assert.Empty(await verifica.PlanificacionesNutricionalesComidas.ToArrayAsync());
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }

    private static async Task ProbarRechazo(NutriAppDbContext db, string codigo, FormattableString instruccion)
    {
        var error = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync(instruccion));
        Assert.Equal(codigo, error.SqlState);
    }

    private static GuardarDietaEditorDto UsarIds(GuardarDietaEditorDto entrada, DietaEditorDto editor)
    {
        var comidaGuardada = Assert.Single(editor.Comidas);
        var menuGuardado = Assert.Single(comidaGuardada.Menus);
        var comida = entrada.Comidas![0]!;
        var menu = comida.Menus![0]!;
        return entrada with
        {
            Comidas = [comida with { Id = comidaGuardada.Id, ClaveBorrador = null, Menus =
                [menu with { Id = menuGuardado.Id, Items = [menu.Items![0]! with { Id = menuGuardado.Items[0].Id }] }] }],
            PlanificacionNutricional = editor.PlanificacionNutricional!.Configuracion
        };
    }

    private static GuardarDietaEditorDto Solicitud(int alimento) => new("Plan PG", null, new(2026, 12, 15), null, null, null,
        [new(null, "Desayuno", "Desayuno", 1, null, null,
            [new(null, "Menú", 1, true, null, [new(null, alimento, 100m, "Gramos", 1, null)])])
        { ClaveBorrador = "borrador:desayuno" }], [])
    {
        PlanificacionNutricional = new(Distribucion: new("equitativa", [new("borrador:desayuno")], new(1800m, 120m, 220m, 60m)))
    };

    private sealed class PostgreSqlTemporalAttribute : FactAttribute
    {
        public PostgreSqlTemporalAttribute()
        {
            if (!int.TryParse(Environment.GetEnvironmentVariable("THRESH_6253_PG_PORT"), out var puerto) || puerto is < 49152 or > 65535)
                Skip = "Requiere THRESH_6253_PG_PORT de una instancia PostgreSQL temporal en loopback.";
        }
    }
}
