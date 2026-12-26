using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using NutriApi.DTOs.PlanPaciente;
using NutriApi.Services.PlanPaciente;
using NutriApi.Services.Dietas;
using NutriApi.Tests.Infraestructura;
using NutriApp.Data;
using NutriApp.Enums;
using NutriApp.Enums.Alimentos;
using NutriApp.Models.Alimentos;
using NutriApp.Models.Dietas;
using NutriApp.Models.Usuarios;
using Xunit;

namespace NutriApi.Tests.Integracion.Dietas;

[Trait("Categoria", "Integracion")]
public class PlanPacienteServiceTests
{
    private sealed class LecturasAlternativas : IMaterializationInterceptor
    {
        public int Cantidad { get; private set; }

        public object InitializedInstance(MaterializationInterceptionData datos, object entidad)
        {
            if (entidad is AlternativaItemComida)
                Cantidad++;
            return entidad;
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ObtenerPlanPorDietaAsync_CargaSoloAlternativasActivasYConservaMenus(bool activa)
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();
        await CrearEscenarioAsync(bd);
        await using var origen = bd.CrearContexto();
        var alternativa = await origen.AlternativasItemsComidas.SingleAsync();
        alternativa.Activa = activa;
        await origen.SaveChangesAsync();

        var lecturas = new LecturasAlternativas();
        var opciones = new DbContextOptionsBuilder<NutriAppDbContext>(
            (DbContextOptions<NutriAppDbContext>)origen.GetService<IDbContextOptions>()
        ).AddInterceptors(lecturas).Options;
        await using var contexto = new NutriAppDbContext(opciones);
        var plan = await new PlanPacienteService(contexto).ObtenerPlanPorDietaAsync(1, 3, 2);

        Assert.NotNull(plan);
        Assert.Equal(activa ? 1 : 0, lecturas.Cantidad);
        Assert.Equal(activa ? 1 : 0, ObtenerItemPrincipal(plan).Alternativas.Count);
        Assert.Equal(2, Assert.Single(plan.Comidas.Last().Secciones).Opciones.Count);
        Assert.Equal(200m, plan.Totales.Calorias);
        Assert.Equal(activa, await origen.AlternativasItemsComidas.Select(a => a.Activa).SingleAsync());
    }

    [Fact]
    public void PlanActivo_NpgsqlFiltraAlternativasSinTraerLaCuentaDelPaciente()
    {
        var opciones = new DbContextOptionsBuilder<NutriAppDbContext>()
            .UseNpgsql("Host=localhost;Database=prueba")
            .Options;
        using var contexto = new NutriAppDbContext(opciones);
        var sql = new PlanPacienteService(contexto)
            .ConsultarPlanActivo(3)
            .Take(1)
            .ToQueryString();

        Assert.Contains("NutricionistaId", sql);
        Assert.DoesNotContain("PasswordHash", sql);
        Assert.DoesNotContain("SecurityStamp", sql);
        Assert.DoesNotContain("NormalizedEmail", sql);
        Assert.Matches(@"WHERE\s+\w+\.""Activa""", sql);
    }

    // ==========================================
    // PLAN COMPLETO
    // ==========================================

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ObtenerPlan_DietaValida_RetornaContenidoCompleto(
        bool consultaProfesional)
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        IPlanPacienteService service = new PlanPacienteService(context);

        var plan = consultaProfesional
            ? await service.ObtenerPlanPorDietaAsync(1, 3, 2)
            : await service.ObtenerMiPlanAsync(3);

        Assert.NotNull(plan);

        Assert.Equal(2, plan!.Id);
        Assert.Equal("Dieta actual", plan.Nombre);
        Assert.Equal("Activa", plan.Estado);
        Assert.Equal(2, plan.Version);
        Assert.Equal("Descripcion de prueba", plan.Descripcion);
        Assert.Equal("Indicaciones generales", plan.ObservacionesGenerales);

        Assert.Equal<decimal?>(200m, plan.Totales.Calorias);
        Assert.Equal<decimal?>(20m, plan.Totales.Proteinas);
        Assert.Equal<decimal?>(30m, plan.Totales.Carbohidratos);
        Assert.Equal<decimal?>(10m, plan.Totales.Grasas);

        Assert.Equal(1, plan.Totales.CantidadItems);
        Assert.True(plan.Totales.EsCompleto);

        Assert.Equal(
            new[] { "Desayuno", "Almuerzo" },
            plan.Comidas.Select(c => c.Nombre).ToArray()
        );

        var desayuno = plan.Comidas.First();

        Assert.Empty(desayuno.Secciones);
        Assert.Equal<decimal?>(0m, desayuno.Totales.Calorias);

        var almuerzo = plan.Comidas.Last();

        Assert.Equal("Almuerzo", almuerzo.Tipo);
        Assert.Equal<decimal?>(200m, almuerzo.Totales.Calorias);

        var seccion = Assert.Single(almuerzo.Secciones);

        Assert.Equal("Proteinas", seccion.Nombre);
        Assert.Equal(2, seccion.Opciones.Count);

        var principal = seccion.Opciones[0];
        var alternativa = seccion.Opciones[1];

        Assert.True(principal.EsPredeterminada);
        Assert.False(alternativa.EsPredeterminada);

        Assert.Equal<decimal?>(200m, principal.Totales.Calorias);
        Assert.Equal<decimal?>(300m, alternativa.Totales.Calorias);

        var item = Assert.Single(principal.Items);

        Assert.Equal(1, item.AlimentoId);
        Assert.Equal("Alimento origen", item.Alimento);
        Assert.Equal(100m, item.Cantidad);
        Assert.Equal("Gramos", item.UnidadMedida);
        Assert.Equal("Indicaciones del alimento", item.Indicaciones);

        Assert.NotNull(item.Nutricion);
        Assert.Equal<decimal?>(200m, item.Nutricion!.Calorias);

        var sustituto = Assert.Single(item.Alternativas);

        Assert.Equal(2, sustituto.AlimentoId);
        Assert.Equal("Alimento destino", sustituto.Alimento);
        Assert.Equal(1, sustituto.GrupoEquivalenciaId);
        Assert.Equal("Grupo de proteinas", sustituto.GrupoEquivalencia);

        Assert.Equal(200m, sustituto.CantidadCalculada);
        Assert.Equal("Gramos", sustituto.UnidadMedida);

        Assert.NotNull(sustituto.Nutricion);
        Assert.Equal<decimal?>(20m, sustituto.Nutricion!.Proteinas);
        Assert.Equal<decimal?>(200m, sustituto.Nutricion.Calorias);

        Assert.NotNull(plan.Hidratacion);

        Assert.Equal<int?>(2500, plan.Hidratacion!.MililitrosDiarios);
        Assert.Equal<int?>(10, plan.Hidratacion.VasosDiarios);
        Assert.Equal("Observaciones de hidratacion", plan.Hidratacion.Observaciones);

        Assert.NotNull(plan.Suplementacion);

        Assert.Equal(
            "Observaciones de suplementacion",
            plan.Suplementacion!.ObservacionesGenerales
        );

        Assert.Equal(
            new[] { "Suplemento A", "Suplemento B" },
            plan.Suplementacion.Items.Select(i => i.Nombre).ToArray()
        );

        var suplemento = plan.Suplementacion.Items.First();

        Assert.Equal<decimal?>(5m, suplemento.Cantidad);
        Assert.Equal("Gramos", suplemento.Unidad);
        Assert.Equal("Almuerzo", suplemento.Momento);
        Assert.Equal("Indicaciones de suplemento", suplemento.Indicaciones);

        Assert.Null(plan.Suplementacion.Items[1].Cantidad);
    }

    // ==========================================
    // AUSENCIA DE DIETA ACTIVA
    // ==========================================

    [Theory]
    [InlineData("DestinoAjeno", false)]
    [InlineData("DestinoAjeno", true)]
    [InlineData("GrupoAjeno", false)]
    [InlineData("GrupoAjeno", true)]
    [InlineData("MismoAlimento", false)]
    [InlineData("MismoAlimento", true)]
    [InlineData("CantidadCero", false)]
    [InlineData("CantidadCero", true)]
    [InlineData("CantidadNegativa", false)]
    [InlineData("CantidadNegativa", true)]
    [InlineData("EquivalenciaRedondeadaACero", false)]
    [InlineData("EquivalenciaRedondeadaACero", true)]
    public async Task ObtenerPlan_AlternativaInconsistente_NoLaExpone(
    string escenario,
    bool consultaProfesional)
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        await CrearEscenarioAsync(bd);

        await using (var context = bd.CrearContexto())
        {
            var destino = await context.Alimentos
                .SingleAsync(a => a.Id == 2);

            var grupo = await context.GruposEquivalencias
                .SingleAsync();

            var item = await context.ItemsOpcionesComidas
                .SingleAsync(i => i.Id == 1);

            var alternativa = await context.AlternativasItemsComidas
                .SingleAsync();

            switch (escenario)
            {
                case "DestinoAjeno":
                    destino.NutricionistaId = 2;
                    break;

                case "GrupoAjeno":
                    grupo.NutricionistaId = 2;
                    break;

                case "MismoAlimento":
                    alternativa.AlimentoId = item.AlimentoId;
                    break;

                case "CantidadCero":
                    item.Cantidad = 0m;
                    break;

                case "CantidadNegativa":
                    item.Cantidad = -100m;
                    break;

                case "EquivalenciaRedondeadaACero":
                    item.Cantidad = 0.001m;
                    destino.Proteinas = 100m;
                    break;

                default:
                    throw new ArgumentException(nameof(escenario));
            }

            await context.SaveChangesAsync();
        }

        await using var consulta = bd.CrearContexto();

        IPlanPacienteService service =
            new PlanPacienteService(consulta);

        if (escenario == "MismoAlimento")
        {
            await Assert.ThrowsAsync<SnapshotNutricionalInvalidoException>(() => consultaProfesional
                ? service.ObtenerPlanPorDietaAsync(1, 3, 2)
                : service.ObtenerMiPlanAsync(3));
            return;
        }

        var plan = consultaProfesional
            ? await service.ObtenerPlanPorDietaAsync(1, 3, 2)
            : await service.ObtenerMiPlanAsync(3);

        Assert.NotNull(plan);

        var itemOriginal = ObtenerItemPrincipal(plan!);

        Assert.Empty(itemOriginal.Alternativas);

        Assert.Equal(1, itemOriginal.AlimentoId);

        if (escenario is "CantidadCero" or "CantidadNegativa")
        {
            Assert.Null(itemOriginal.Nutricion);
            Assert.False(plan!.Totales.EsCompleto);
            Assert.Null(plan.Totales.Calorias);
        }

        Assert.Equal(
            1,
            await consulta.AlternativasItemsComidas.CountAsync()
        );
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task ObtenerPlan_AlimentoPrincipalAjeno_RechazaPlan(
    bool opcionNoPredeterminada,
    bool consultaProfesional)
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        await CrearEscenarioAsync(bd);

        await using (var context = bd.CrearContexto())
        {
            if (opcionNoPredeterminada)
            {
                var destino = await context.Alimentos
                    .SingleAsync(a => a.Id == 2);

                destino.NutricionistaId = 2;

                var item = await context.ItemsOpcionesComidas
                    .SingleAsync(i => i.Id == 2);

                item.AlimentoId = destino.Id;
            }
            else
            {
                var origen = await context.Alimentos
                    .SingleAsync(a => a.Id == 1);

                origen.NutricionistaId = 2;
            }

            await context.SaveChangesAsync();
        }

        await using var consulta = bd.CrearContexto();

        IPlanPacienteService service =
            new PlanPacienteService(consulta);

        var plan = consultaProfesional
            ? await service.ObtenerPlanPorDietaAsync(1, 3, 2)
            : await service.ObtenerMiPlanAsync(3);

        Assert.Null(plan);

        Assert.Equal(
            4,
            await consulta.Dietas.CountAsync()
        );

        Assert.Equal(
            2,
            await consulta.ItemsOpcionesComidas.CountAsync()
        );
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ObtenerPlan_AlimentoPropioInactivo_ConservaContenido(
    bool consultaProfesional)
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        await CrearEscenarioAsync(bd);

        await using (var context = bd.CrearContexto())
        {
            var alimento = await context.Alimentos
                .SingleAsync(a => a.Id == 1);

            alimento.Activo = false;

            await context.SaveChangesAsync();
        }

        await using var consulta = bd.CrearContexto();

        IPlanPacienteService service =
            new PlanPacienteService(consulta);

        var plan = consultaProfesional
            ? await service.ObtenerPlanPorDietaAsync(1, 3, 2)
            : await service.ObtenerMiPlanAsync(3);

        Assert.NotNull(plan);

        var item = ObtenerItemPrincipal(plan!);

        Assert.Equal(1, item.AlimentoId);
        Assert.Equal("Alimento origen", item.Alimento);
        Assert.Equal(100m, item.Cantidad);

        Assert.NotNull(item.Nutricion);

        Assert.Equal<decimal?>(
            200m,
            item.Nutricion!.Calorias
        );

        Assert.Equal<decimal?>(
            200m,
            plan!.Totales.Calorias
        );

        Assert.True(plan.Totales.EsCompleto);

        Assert.Empty(item.Alternativas);
    }

    [Theory]
    [InlineData("Archivada")]
    [InlineData("Borrador")]
    [InlineData("PacienteInexistente")]
    public async Task ObtenerMiPlanAsync_SinDietaActiva_RetornaNull(
        string escenario)
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        await CrearEscenarioAsync(bd);

        int pacienteId = 3;

        if (escenario == "PacienteInexistente")
        {
            pacienteId = int.MaxValue;
        }
        else
        {
            await using var modificacion = bd.CrearContexto();

            var dieta = await modificacion.Dietas
                .SingleAsync(d => d.Id == 2);

            dieta.Estado = Enum.Parse<EstadoDieta>(escenario);

            await modificacion.SaveChangesAsync();
        }

        await using var context = bd.CrearContexto();

        IPlanPacienteService service = new PlanPacienteService(context);

        var plan = await service.ObtenerMiPlanAsync(pacienteId);

        Assert.Null(plan);
    }

    // ==========================================
    // AISLAMIENTO ENTRE NUTRICIONISTAS
    // ==========================================

    [Theory]
    [InlineData(2, 3, 2)]
    [InlineData(1, 4, 2)]
    [InlineData(1, 3, 999)]
    public async Task ObtenerPlanPorDietaAsync_PertenenciaIncorrecta_RetornaNull(
        int nutricionistaId,
        int pacienteId,
        int dietaId)
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        IPlanPacienteService service = new PlanPacienteService(context);

        var plan = await service.ObtenerPlanPorDietaAsync(
            nutricionistaId,
            pacienteId,
            dietaId
        );

        Assert.Null(plan);
    }

    // ==========================================
    // CONSULTA PROFESIONAL DE OTRAS DIETAS
    // ==========================================

    [Theory]
    [InlineData(1, "Archivada")]
    [InlineData(3, "Borrador")]
    public async Task ObtenerPlanPorDietaAsync_DietaNoActiva_PermiteConsulta(
        int dietaId,
        string estado)
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        IPlanPacienteService service = new PlanPacienteService(context);

        var plan = await service.ObtenerPlanPorDietaAsync(1, 3, dietaId);

        Assert.NotNull(plan);
        Assert.Equal(dietaId, plan!.Id);
        Assert.Equal(estado, plan.Estado);

        Assert.Empty(plan.Comidas);

        Assert.Null(plan.Hidratacion);
        Assert.Null(plan.Suplementacion);

        Assert.Equal<decimal?>(0m, plan.Totales.Calorias);
        Assert.Equal(0, plan.Totales.CantidadItems);
    }

    // ==========================================
    // AISLAMIENTO ENTRE PACIENTES
    // ==========================================

    [Fact]
    public async Task ObtenerMiPlanAsync_OtroPaciente_RetornaSuPropiaDieta()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();
        await CrearEscenarioAsync(bd);
        await using var context = bd.CrearContexto();
        var comida = new Comida { DietaId = 4, Nombre = "Comida propia" };
        var seccion = new SeccionComida { Comida = comida, Nombre = "Principal" };
        var opcion = new OpcionSeccionComida { SeccionComida = seccion, Nombre = "Menú", EsPredeterminada = true };
        var profesional = (await context.Pacientes.SingleAsync(p => p.Id == 4)).NutricionistaId;
        var propio = new Alimento
        {
            Nombre = "Alimento propio", NutricionistaId = profesional,
            UnidadBase = UnidadMedida.Gramos, CantidadBase = 100m, Calorias = 123m
        };
        context.Add(new ItemOpcionComida
        {
            OpcionSeccionComida = opcion, Alimento = propio, Cantidad = 100m, UnidadMedida = UnidadMedida.Gramos
        });
        await context.SaveChangesAsync();
        await new SnapshotNutricionalDietaService(context, TimeProvider.System).CapturarAsync(profesional, 4, 4);
        await context.SaveChangesAsync();
        var plan = await new PlanPacienteService(context).ObtenerMiPlanAsync(4);
        Assert.NotNull(plan);
        Assert.Equal(4, plan.Id);
        Assert.Equal("Dieta de otro paciente", plan.Nombre);
        Assert.Equal(123m, plan.Totales.Calorias);
        Assert.Null(plan.Hidratacion);
        Assert.Null(plan.Suplementacion);
    }

    [Fact]
    public async Task ObtenerMiPlanAsync_OtroPacienteSinCaptura_NoEntregaUnaDieta()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        IPlanPacienteService service = new PlanPacienteService(context);

        await Assert.ThrowsAsync<SnapshotNutricionalInvalidoException>(() => service.ObtenerMiPlanAsync(4));
    }

    // ==========================================
    // FILTRADO DE ALTERNATIVAS
    // ==========================================

    [Theory]
    [InlineData("AlternativaInactiva")]
    [InlineData("OrigenInactivo")]
    [InlineData("DestinoInactivo")]
    [InlineData("GrupoInactivo")]
    [InlineData("CriterioInvalido")]
    [InlineData("MembresiaOrigenInactiva")]
    [InlineData("MembresiaDestinoInactiva")]
    [InlineData("BaseDestinoInvalida")]
    [InlineData("CriterioDestinoCero")]
    [InlineData("UnidadIncompatible")]
    public async Task ObtenerMiPlanAsync_AlternativaUsaCapturaYDisponibilidadVigente(
        string escenario)
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        await CrearEscenarioAsync(bd);

        await using (var context = bd.CrearContexto())
        {
            var origen = await context.Alimentos
                .SingleAsync(a => a.Id == 1);

            var destino = await context.Alimentos
                .SingleAsync(a => a.Id == 2);

            var grupo = await context.GruposEquivalencias
                .SingleAsync();

            var alternativa = await context.AlternativasItemsComidas
                .SingleAsync();

            var item = await context.ItemsOpcionesComidas
                .SingleAsync(i => i.Id == 1);

            switch (escenario)
            {
                case "AlternativaInactiva":
                    alternativa.Activa = false;
                    break;

                case "OrigenInactivo":
                    origen.Activo = false;
                    break;

                case "DestinoInactivo":
                    destino.Activo = false;
                    break;

                case "GrupoInactivo":
                    grupo.Activo = false;
                    break;

                case "CriterioInvalido":
                    grupo.Criterio = (CriterioEquivalencia)999;
                    break;

                case "MembresiaOrigenInactiva":
                    {
                        var membresia = await context.EquivalenciasAlimentos
                            .SingleAsync(e => e.AlimentoId == 1);

                        membresia.Activa = false;
                        break;
                    }

                case "MembresiaDestinoInactiva":
                    {
                        var membresia = await context.EquivalenciasAlimentos
                            .SingleAsync(e => e.AlimentoId == 2);

                        membresia.Activa = false;
                        break;
                    }

                case "BaseDestinoInvalida":
                    destino.CantidadBase = 0m;
                    break;

                case "CriterioDestinoCero":
                    destino.Proteinas = 0m;
                    break;

                case "UnidadIncompatible":
                    item.UnidadMedida = UnidadMedida.Mililitros;
                    break;

                default:
                    throw new ArgumentException(nameof(escenario));
            }

            await context.SaveChangesAsync();
        }

        await using var consulta = bd.CrearContexto();

        IPlanPacienteService service = new PlanPacienteService(consulta);

        if (escenario == "UnidadIncompatible")
        {
            await Assert.ThrowsAsync<SnapshotNutricionalInvalidoException>(() => service.ObtenerMiPlanAsync(3));
            return;
        }

        var plan = await service.ObtenerMiPlanAsync(3);

        Assert.NotNull(plan);

        var itemOriginal = ObtenerItemPrincipal(plan!);

        if (escenario is "BaseDestinoInvalida" or "CriterioDestinoCero" or "CriterioInvalido")
            Assert.Single(itemOriginal.Alternativas);
        else
            Assert.Empty(itemOriginal.Alternativas);

        // El alimento original permanece dentro de la dieta.

        Assert.Equal(1, itemOriginal.AlimentoId);
        Assert.Equal(100m, itemOriginal.Cantidad);

        // Consultar el plan no elimina las alternativas almacenadas.

        Assert.Equal(
            1,
            await consulta.AlternativasItemsComidas.CountAsync()
        );
    }

    // ==========================================
    // NUTRICION INCOMPLETA
    // ==========================================

    [Theory]
    [InlineData("NutrienteNulo")]
    [InlineData("UnidadIncompatible")]
    public async Task ObtenerMiPlanAsync_ConservaNutrientesCapturadosYRechazaUnidadIncompatible(
        string escenario)
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        await CrearEscenarioAsync(bd);

        await using (var context = bd.CrearContexto())
        {
            if (escenario == "NutrienteNulo")
            {
                var alimento = await context.Alimentos
                    .SingleAsync(a => a.Id == 1);

                alimento.Proteinas = null;
            }
            else
            {
                var item = await context.ItemsOpcionesComidas
                    .SingleAsync(i => i.Id == 1);

                item.UnidadMedida = UnidadMedida.Mililitros;
            }

            await context.SaveChangesAsync();
        }

        await using var consulta = bd.CrearContexto();

        IPlanPacienteService service = new PlanPacienteService(consulta);

        if (escenario == "UnidadIncompatible")
        {
            await Assert.ThrowsAsync<SnapshotNutricionalInvalidoException>(() => service.ObtenerMiPlanAsync(3));
            return;
        }

        var plan = await service.ObtenerMiPlanAsync(3);
        Assert.NotNull(plan);
        Assert.Equal(20m, plan.Totales.Proteinas);
        Assert.Equal(20m, ObtenerItemPrincipal(plan).Nutricion!.Proteinas);

    }

    // ==========================================
    // METODOS AUXILIARES
    // ==========================================

    private static MiPlanItemDto ObtenerItemPrincipal(MiPlanDto plan)
    {
        return plan.Comidas
            .Single(c => c.Nombre == "Almuerzo")
            .Secciones.Single()
            .Opciones.Single(o => o.EsPredeterminada)
            .Items.Single();
    }

    // ==========================================
    // DATOS DE PRUEBA
    // ==========================================

    private static async Task CrearEscenarioAsync(
        BaseDatosPruebas bd)
    {
        await using var context = bd.CrearContexto();

        var nutricionista = new Nutricionista
        {
            Id = 1,
            Nombre = "Nutricionista A",
            Apellido = "Prueba",
            UserName = "nutri.a@test.local",
            NormalizedUserName = "NUTRI.A@TEST.LOCAL"
        };

        var otroNutricionista = new Nutricionista
        {
            Id = 2,
            Nombre = "Nutricionista B",
            Apellido = "Prueba",
            UserName = "nutri.b@test.local",
            NormalizedUserName = "NUTRI.B@TEST.LOCAL"
        };

        var paciente = new Paciente
        {
            Id = 3,
            Nombre = "Paciente A",
            Apellido = "Prueba",
            UserName = "paciente.a@test.local",
            NormalizedUserName = "PACIENTE.A@TEST.LOCAL",
            Nutricionista = nutricionista
        };

        var otroPaciente = new Paciente
        {
            Id = 4,
            Nombre = "Paciente B",
            Apellido = "Prueba",
            UserName = "paciente.b@test.local",
            NormalizedUserName = "PACIENTE.B@TEST.LOCAL",
            Nutricionista = otroNutricionista
        };

        var dietaArchivada = new Dieta
        {
            Id = 1,
            Nombre = "Dieta anterior",
            Paciente = paciente,
            Version = 1,
            Estado = EstadoDieta.Archivada,
            FechaInicio = new DateOnly(2026, 11, 1),
            FechaFin = new DateOnly(2026, 11, 30)
        };

        var dietaActiva = new Dieta
        {
            Id = 2,
            Nombre = "Dieta actual",
            Descripcion = "Descripcion de prueba",
            ObservacionesGenerales = "Indicaciones generales",
            Paciente = paciente,
            Version = 2,
            Estado = EstadoDieta.Activa,
            FechaInicio = new DateOnly(2026, 12, 1)
        };

        var dietaBorrador = new Dieta
        {
            Id = 3,
            Nombre = "Dieta futura",
            Paciente = paciente,
            Version = 3,
            Estado = EstadoDieta.Borrador,
            FechaInicio = new DateOnly(2026, 12, 15)
        };

        var dietaAjena = new Dieta
        {
            Id = 4,
            Nombre = "Dieta de otro paciente",
            Paciente = otroPaciente,
            Version = 1,
            Estado = EstadoDieta.Activa,
            FechaInicio = new DateOnly(2026, 12, 1)
        };

        var categoria = new CategoriaAlimento
        {
            Id = 1,
            Nombre = "Proteinas",
            Nutricionista = nutricionista
        };

        var origen = new Alimento
        {
            Id = 1,
            Nombre = "Alimento origen",
            Nutricionista = nutricionista,
            Categoria = categoria,
            CantidadBase = 100m,
            UnidadBase = UnidadMedida.Gramos,
            Calorias = 200m,
            Proteinas = 20m,
            Carbohidratos = 30m,
            Grasas = 10m,
            Activo = true
        };

        var destino = new Alimento
        {
            Id = 2,
            Nombre = "Alimento destino",
            Nutricionista = nutricionista,
            Categoria = categoria,
            CantidadBase = 100m,
            UnidadBase = UnidadMedida.Gramos,
            Calorias = 100m,
            Proteinas = 10m,
            Carbohidratos = 15m,
            Grasas = 5m,
            Activo = true
        };

        var grupo = new GrupoEquivalencia
        {
            Id = 1,
            Nombre = "Grupo de proteinas",
            Nutricionista = nutricionista,
            Criterio = CriterioEquivalencia.Proteinas,
            Activo = true
        };

        var membresiaOrigen = new EquivalenciaAlimento
        {
            GrupoEquivalencia = grupo,
            Alimento = origen,
            Activa = true
        };

        var membresiaDestino = new EquivalenciaAlimento
        {
            GrupoEquivalencia = grupo,
            Alimento = destino,
            Activa = true
        };

        var desayuno = new Comida
        {
            Dieta = dietaActiva,
            Nombre = "Desayuno",
            Tipo = TipoComida.Desayuno,
            Orden = 1
        };

        var almuerzo = new Comida
        {
            Dieta = dietaActiva,
            Nombre = "Almuerzo",
            Tipo = TipoComida.Almuerzo,
            Orden = 2
        };

        var seccion = new SeccionComida
        {
            Comida = almuerzo,
            Nombre = "Proteinas",
            Tipo = TipoSeccionComida.Proteina,
            Orden = 1
        };

        var opcionPrincipal = new OpcionSeccionComida
        {
            SeccionComida = seccion,
            Nombre = "Opcion principal",
            Orden = 1,
            EsPredeterminada = true
        };

        var opcionAlternativa = new OpcionSeccionComida
        {
            SeccionComida = seccion,
            Nombre = "Opcion alternativa",
            Orden = 2,
            EsPredeterminada = false
        };

        var itemPrincipal = new ItemOpcionComida
        {
            Id = 1,
            OpcionSeccionComida = opcionPrincipal,
            Alimento = origen,
            Cantidad = 100m,
            UnidadMedida = UnidadMedida.Gramos,
            Indicaciones = "Indicaciones del alimento",
            Orden = 1
        };

        var itemAlternativo = new ItemOpcionComida
        {
            Id = 2,
            OpcionSeccionComida = opcionAlternativa,
            Alimento = origen,
            Cantidad = 150m,
            UnidadMedida = UnidadMedida.Gramos,
            Orden = 1
        };

        var alternativa = new AlternativaItemComida
        {
            ItemOpcionComida = itemPrincipal,
            Alimento = destino,
            GrupoEquivalencia = grupo,
            Activa = true
        };

        var hidratacion = new HidratacionDieta
        {
            Dieta = dietaActiva,
            MililitrosDiarios = 2500,
            VasosDiarios = 10,
            Observaciones = "Observaciones de hidratacion"
        };

        var suplementacion = new SuplementacionDieta
        {
            Dieta = dietaActiva,
            ObservacionesGenerales = "Observaciones de suplementacion"
        };

        var suplementoA = new ItemSuplementacion
        {
            SuplementacionDieta = suplementacion,
            Nombre = "Suplemento A",
            Cantidad = 5m,
            Unidad = "Gramos",
            Momento = "Almuerzo",
            Indicaciones = "Indicaciones de suplemento",
            Orden = 1
        };

        var suplementoB = new ItemSuplementacion
        {
            SuplementacionDieta = suplementacion,
            Nombre = "Suplemento B",
            Cantidad = null,
            Orden = 2
        };

        context.AddRange(
            nutricionista,
            otroNutricionista,
            paciente,
            otroPaciente,
            dietaArchivada,
            dietaActiva,
            dietaBorrador,
            dietaAjena,
            categoria,
            origen,
            destino,
            grupo,
            membresiaOrigen,
            membresiaDestino,
            almuerzo,
            desayuno,
            seccion,
            opcionAlternativa,
            opcionPrincipal,
            itemPrincipal,
            itemAlternativo,
            alternativa,
            hidratacion,
            suplementacion,
            suplementoB,
            suplementoA
        );

        await context.SaveChangesAsync();
        var capturas = new SnapshotNutricionalDietaService(context, TimeProvider.System);
        await capturas.CapturarAsync(1, 3, 1);
        await capturas.CapturarAsync(1, 3, 2);
        await context.SaveChangesAsync();
    }
}