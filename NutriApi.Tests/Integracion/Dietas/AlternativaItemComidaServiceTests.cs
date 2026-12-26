using Microsoft.EntityFrameworkCore;
using NutriApi.DTOs.Dietas;
using NutriApi.Services.Dietas;
using NutriApi.Services.Equivalencias;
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
public class AlternativaItemComidaServiceTests
{
    [Fact]
    public void Criterio_NpgsqlAgrupaPorParYCalculaMinimoEnPostgreSql()
    {
        using var db = new NutriAppDbContext(new DbContextOptionsBuilder<NutriAppDbContext>()
            .UseNpgsql("Host=127.0.0.1;Port=1;Database=offline").Options);
        var sql = new EquivalenciaService(db).ConsultarConversiones(7).ToQueryString();
        Assert.Contains("GROUP BY", sql);
        Assert.Contains("min(", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("GrupoEquivalenciaId", sql);
    }

    [Theory]
    [InlineData("origen")]
    [InlineData("destino")]
    [InlineData("inactiva")]
    [InlineData("redondeo")]
    public async Task Criterio_RechazaConversionInvalidaSinCambiosParciales(string caso)
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();
        var e = await CrearEscenarioAsync(bd);
        await using var db = bd.CrearContexto();
        var origen = await db.Alimentos.SingleAsync(a => a.Id == e.AlimentoOrigenId);
        var destino = await db.Alimentos.SingleAsync(a => a.Id == e.AlimentoDestinoId);
        switch (caso)
        {
            case "origen": origen.Grasas = null; break;
            case "destino": destino.Grasas = 0m; break;
            case "inactiva":
                (await db.Alimentos.SingleAsync(a => a.Id == e.OtroAlimentoId)).Grasas = null;
                break;
            case "redondeo":
                origen.Grasas = 0.01m;
                destino.Grasas = 999m;
                break;
        }
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var resultado = await new EquivalenciaService(db).EditarGrupoAsync(e.NutricionistaId, e.GrupoId,
            new() { Nombre = "Otro nombre", Descripcion = "Cambio", Criterio = CriterioEquivalencia.Grasas });

        Assert.False(resultado.Exitoso);
        Assert.Equal(TipoErrorEquivalencia.Validacion, resultado.TipoError);
        Assert.Contains("alternativa", resultado.Error);
        Assert.False(db.ChangeTracker.HasChanges());
        var grupo = await db.GruposEquivalencias.AsNoTracking().SingleAsync(g => g.Id == e.GrupoId);
        Assert.Equal(CriterioEquivalencia.Proteinas, grupo.Criterio);
        Assert.Equal("Grupo de proteinas", grupo.Nombre);
        Assert.Equal(2, await db.AlternativasItemsComidas.CountAsync(a => a.GrupoEquivalenciaId == e.GrupoId));
    }

    [Theory]
    [InlineData(CriterioEquivalencia.Calorias)]
    [InlineData(CriterioEquivalencia.Proteinas)]
    public async Task Criterio_PermiteEdicionCompatibleYConservaAlternativas(CriterioEquivalencia criterio)
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();
        var e = await CrearEscenarioAsync(bd);
        await using var db = bd.CrearContexto();
        var servicio = new EquivalenciaService(db);
        var dto = new EditarGrupoEquivalenciaDto { Nombre = "Cambio", Criterio = criterio };
        var ajeno = await servicio.EditarGrupoAsync(e.NutricionistaAjenoId, e.GrupoId, dto);
        Assert.Equal(TipoErrorEquivalencia.NoEncontrado, ajeno.TipoError);
        var resultado = await servicio.EditarGrupoAsync(e.NutricionistaId, e.GrupoId, dto);
        Assert.True(resultado.Exitoso, resultado.Error);
        var grupo = await db.GruposEquivalencias.AsNoTracking().SingleAsync(g => g.Id == e.GrupoId);
        Assert.Equal(criterio, grupo.Criterio);
        Assert.Equal(dto.Nombre, grupo.Nombre);
        Assert.True(await db.AlternativasItemsComidas.AnyAsync(a => a.Id == e.AlternativaActivaId && a.Activa));
        Assert.True(await db.AlternativasItemsComidas.AnyAsync(a => a.Id == e.AlternativaInactivaId && !a.Activa));
    }

    // ==========================================
    // LISTADO DE ALTERNATIVAS
    // ==========================================

    [Fact]
    public void Listado_NpgsqlVerificaAmbasMembresiasSinCargarElGrupoCompleto()
    {
        var opciones = new DbContextOptionsBuilder<NutriAppDbContext>()
            .UseNpgsql("Host=localhost;Database=prueba")
            .Options;
        using var contexto = new NutriAppDbContext(opciones);
        var sql = new AlternativaItemComidaService(contexto)
            .ConsultarAlternativas(1, 2, 3, false).ToQueryString();

        Assert.Equal(2, sql.Split("EXISTS (").Length - 1);
        Assert.DoesNotContain("Descripcion", sql);
    }

    [Fact]
    public async Task DietaArchivada_ConservaListadoYBloqueaAmbasModificaciones()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();
        var e = await CrearEscenarioAsync(bd);
        await using var contexto = bd.CrearContexto();
        var dieta = await contexto.Dietas.SingleAsync(d => d.Id == e.DietaId);
        dieta.Estado = EstadoDieta.Archivada;
        await contexto.SaveChangesAsync();
        await new SnapshotNutricionalDietaService(contexto, TimeProvider.System)
            .CapturarAsync(e.NutricionistaId, e.PacienteId, dieta.Id);
        await contexto.SaveChangesAsync();
        contexto.ChangeTracker.Clear();

        var servicio = new AlternativaItemComidaService(contexto);
        var listado = await ListarAsync(servicio, e, true);
        Assert.Equal(2, listado.Datos!.Count);
        var alta = await servicio.AgregarAsync(
            e.NutricionistaId, e.PacienteId, e.DietaId, e.ComidaId, e.SeccionId, e.OpcionId, e.ItemId,
            new AgregarAlternativaItemComidaDto { AlimentoId = e.AlimentoDestinoId, GrupoEquivalenciaId = e.GrupoId });
        var baja = await servicio.CambiarEstadoAsync(
            e.NutricionistaId, e.PacienteId, e.DietaId, e.ComidaId, e.SeccionId, e.OpcionId, e.ItemId,
            e.AlternativaActivaId, false);

        Assert.Equal("No se puede modificar una dieta archivada.", alta.Error);
        Assert.Equal("No se puede modificar una dieta archivada.", baja.Error);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ObtenerTodasAsync_AlternativasValidas_FiltraPorEstado(
        bool incluirInactivas)
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        IAlternativaItemComidaService service =
            new AlternativaItemComidaService(context);

        var resultado = await ListarAsync(
            service,
            e,
            incluirInactivas
        );

        Assert.True(resultado.Exitoso);
        Assert.Equal(TipoErrorDieta.Ninguno, resultado.TipoError);
        Assert.NotNull(resultado.Datos);
        Assert.Empty(context.ChangeTracker.Entries());

        if (incluirInactivas)
        {
            Assert.Equal(2, resultado.Datos!.Count);

            Assert.Equal(
                new[] { "Alfa", "Zeta" },
                resultado.Datos.Select(a => a.Alimento).ToArray()
            );

            Assert.False(resultado.Datos[0].Activa);
            Assert.True(resultado.Datos[1].Activa);
        }
        else
        {
            var alternativa = Assert.Single(resultado.Datos!);

            Assert.Equal(e.AlternativaActivaId, alternativa.Id);
            Assert.Equal("Zeta", alternativa.Alimento);
            Assert.True(alternativa.Activa);
        }
    }

    // ==========================================
    // AUSENCIA DE ALTERNATIVAS
    // ==========================================

    [Fact]
    public async Task ObtenerTodasAsync_SinAlternativas_RetornaListaVacia()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using (var context = bd.CrearContexto())
        {
            context.AlternativasItemsComidas.RemoveRange(
                await context.AlternativasItemsComidas.ToListAsync()
            );

            await context.SaveChangesAsync();
        }

        await using var consulta = bd.CrearContexto();

        IAlternativaItemComidaService service =
            new AlternativaItemComidaService(consulta);

        var resultado = await ListarAsync(service, e, true);

        Assert.True(resultado.Exitoso);
        Assert.NotNull(resultado.Datos);
        Assert.Empty(resultado.Datos!);
    }

    // ==========================================
    // CALCULO DE EQUIVALENCIAS
    // ==========================================

    [Fact]
    public async Task ObtenerTodasAsync_AlternativaValida_CalculaEquivalencia()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        IAlternativaItemComidaService service =
            new AlternativaItemComidaService(context);

        var resultado = await ListarAsync(service, e, false);

        Assert.True(resultado.Exitoso);
        Assert.NotNull(resultado.Datos);

        var alternativa = Assert.Single(resultado.Datos!);

        Assert.Equal(e.AlternativaActivaId, alternativa.Id);
        Assert.Equal(e.AlimentoDestinoId, alternativa.AlimentoId);
        Assert.Equal("Zeta", alternativa.Alimento);

        Assert.Equal(e.GrupoId, alternativa.GrupoEquivalenciaId);
        Assert.Equal("Grupo de proteinas", alternativa.GrupoEquivalencia);

        Assert.Equal(62.5m, alternativa.CantidadCalculada);
        Assert.Equal("Gramos", alternativa.UnidadMedida);

        Assert.True(alternativa.Activa);
        Assert.NotNull(alternativa.Nutricion);

        Assert.Equal<decimal?>(
            125m,
            alternativa.Nutricion!.Calorias
        );

        Assert.Equal<decimal?>(
            20m,
            alternativa.Nutricion.Proteinas
        );

        Assert.Equal<decimal?>(
            12.5m,
            alternativa.Nutricion.Carbohidratos
        );

        Assert.Equal<decimal?>(
            5m,
            alternativa.Nutricion.Grasas
        );

        await using var verificacion = bd.CrearContexto();

        var item = await verificacion.ItemsOpcionesComidas
            .SingleAsync(i => i.Id == e.ItemId);

        Assert.Equal(100m, item.Cantidad);
        Assert.Equal(e.AlimentoOrigenId, item.AlimentoId);
    }

    // ==========================================
    // NUTRIENTES PARCIALMENTE DESCONOCIDOS
    // ==========================================

    [Fact]
    public async Task ObtenerTodasAsync_NutrienteNoEsencialNulo_ConservaAlternativa()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using (var context = bd.CrearContexto())
        {
            var alimento = await context.Alimentos
                .SingleAsync(a => a.Id == e.AlimentoDestinoId);

            alimento.Grasas = null;

            await context.SaveChangesAsync();
        }

        await using var consulta = bd.CrearContexto();

        IAlternativaItemComidaService service =
            new AlternativaItemComidaService(consulta);

        var resultado = await ListarAsync(service, e, false);

        Assert.True(resultado.Exitoso);
        Assert.NotNull(resultado.Datos);

        var alternativa = Assert.Single(resultado.Datos!);

        Assert.Equal(62.5m, alternativa.CantidadCalculada);
        Assert.NotNull(alternativa.Nutricion);

        Assert.Equal<decimal?>(
            20m,
            alternativa.Nutricion!.Proteinas
        );

        Assert.Null(alternativa.Nutricion.Grasas);
    }

    // ==========================================
    // FILTRADO DE ALTERNATIVAS INVALIDAS
    // ==========================================

    [Theory]
    [InlineData("GrupoInactivo", 0)]
    [InlineData("CriterioInvalido", 0)]
    [InlineData("MembresiaOrigenInactiva", 0)]
    [InlineData("MembresiaDestinoInactiva", 1)]
    [InlineData("DestinoInactivo", 1)]
    [InlineData("DestinoAjeno", 1)]
    [InlineData("GrupoAjeno", 0)]
    [InlineData("MismoAlimento", 1)]
    [InlineData("UnidadIncompatible", 0)]
    [InlineData("BaseOrigenInvalida", 0)]
    [InlineData("BaseDestinoInvalida", 1)]
    [InlineData("CriterioOrigenNulo", 0)]
    [InlineData("CriterioDestinoCero", 1)]
    [InlineData("OrigenInactivo", 0)]
    [InlineData("CantidadCero", 0)]
    [InlineData("CantidadNegativa", 0)]
    [InlineData("EquivalenciaCero", 0)]
    public async Task ObtenerTodasAsync_DatosInvalidos_ExcluyeAlternativas(
        string escenario,
        int cantidadEsperada)
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using (var context = bd.CrearContexto())
        {
            var grupo = await context.GruposEquivalencias
                .SingleAsync(g => g.Id == e.GrupoId);

            var origen = await context.Alimentos
                .SingleAsync(a => a.Id == e.AlimentoOrigenId);

            var destino = await context.Alimentos
                .SingleAsync(a => a.Id == e.AlimentoDestinoId);

            var item = await context.ItemsOpcionesComidas
                .SingleAsync(i => i.Id == e.ItemId);

            var alternativa = await context.AlternativasItemsComidas
                .SingleAsync(a => a.Id == e.AlternativaActivaId);

            switch (escenario)
            {
                case "GrupoInactivo":
                    grupo.Activo = false;
                    break;

                case "CriterioInvalido":
                    grupo.Criterio = (CriterioEquivalencia)999;
                    break;

                case "MembresiaOrigenInactiva":
                    {
                        var membresia = await context.EquivalenciasAlimentos
                            .SingleAsync(x =>
                                x.GrupoEquivalenciaId == e.GrupoId
                                && x.AlimentoId == e.AlimentoOrigenId
                            );

                        membresia.Activa = false;
                        break;
                    }

                case "MembresiaDestinoInactiva":
                    {
                        var membresia = await context.EquivalenciasAlimentos
                            .SingleAsync(x =>
                                x.GrupoEquivalenciaId == e.GrupoId
                                && x.AlimentoId == e.AlimentoDestinoId
                            );

                        membresia.Activa = false;
                        break;
                    }

                case "DestinoInactivo":
                    destino.Activo = false;
                    break;

                case "DestinoAjeno":
                    destino.NutricionistaId = e.NutricionistaAjenoId;
                    break;

                case "GrupoAjeno":
                    grupo.NutricionistaId = e.NutricionistaAjenoId;
                    break;

                case "MismoAlimento":
                    alternativa.AlimentoId = e.AlimentoOrigenId;
                    break;

                case "UnidadIncompatible":
                    item.UnidadMedida = UnidadMedida.Mililitros;
                    break;

                case "BaseOrigenInvalida":
                    origen.CantidadBase = 0m;
                    break;

                case "BaseDestinoInvalida":
                    destino.CantidadBase = 0m;
                    break;

                case "CriterioOrigenNulo":
                    origen.Proteinas = null;
                    break;

                case "CriterioDestinoCero":
                    destino.Proteinas = 0m;
                    break;

                case "OrigenInactivo":
                    origen.Activo = false;
                    break;

                case "CantidadCero":
                    item.Cantidad = 0m;
                    break;

                case "CantidadNegativa":
                    item.Cantidad = -100m;
                    break;

                case "EquivalenciaCero":
                    item.Cantidad = 0.01m;
                    origen.Proteinas = 0.01m;
                    break;

                default:
                    throw new ArgumentException(nameof(escenario));
            }

            await context.SaveChangesAsync();
        }

        await using var consulta = bd.CrearContexto();

        IAlternativaItemComidaService service =
            new AlternativaItemComidaService(consulta);

        var resultado = await ListarAsync(service, e, true);

        Assert.True(resultado.Exitoso);
        Assert.Equal(TipoErrorDieta.Ninguno, resultado.TipoError);
        Assert.NotNull(resultado.Datos);

        Assert.Equal(
            cantidadEsperada,
            resultado.Datos!.Count
        );

        Assert.DoesNotContain(resultado.Datos, a =>
            a.Id == e.AlternativaActivaId
        );

        if (cantidadEsperada == 1)
        {
            var restante = Assert.Single(resultado.Datos);

            Assert.Equal(e.AlternativaInactivaId, restante.Id);
            Assert.Equal("Alfa", restante.Alimento);
            Assert.False(restante.Activa);
        }
    }

    // ==========================================
    // VALIDACIONES DE PERTENENCIA
    // ==========================================

    [Theory]
    [InlineData("NutricionistaAjeno")]
    [InlineData("PacienteIncorrecto")]
    [InlineData("DietaIncorrecta")]
    [InlineData("ComidaIncorrecta")]
    [InlineData("SeccionIncorrecta")]
    [InlineData("OpcionIncorrecta")]
    [InlineData("ItemInexistente")]
    [InlineData("AlimentoOrigenAjeno")]
    public async Task ObtenerTodasAsync_PertenenciaIncorrecta_RechazaConsulta(
        string escenario)
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        int n = e.NutricionistaId;
        int p = e.PacienteId;
        int d = e.DietaId;
        int c = e.ComidaId;
        int s = e.SeccionId;
        int o = e.OpcionId;
        int i = e.ItemId;

        switch (escenario)
        {
            case "NutricionistaAjeno":
                n = e.NutricionistaAjenoId;
                break;

            case "PacienteIncorrecto":
                p = e.OtroPacienteId;
                break;

            case "DietaIncorrecta":
                d = int.MaxValue;
                break;

            case "ComidaIncorrecta":
                c = int.MaxValue;
                break;

            case "SeccionIncorrecta":
                s = int.MaxValue;
                break;

            case "OpcionIncorrecta":
                o = int.MaxValue;
                break;

            case "ItemInexistente":
                i = int.MaxValue;
                break;

            case "AlimentoOrigenAjeno":
                {
                    await using var modificacion = bd.CrearContexto();

                    var alimento = await modificacion.Alimentos
                        .SingleAsync(a => a.Id == e.AlimentoOrigenId);

                    alimento.NutricionistaId = e.NutricionistaAjenoId;

                    await modificacion.SaveChangesAsync();
                    break;
                }

            default:
                throw new ArgumentException(nameof(escenario));
        }

        await using var context = bd.CrearContexto();

        IAlternativaItemComidaService service =
            new AlternativaItemComidaService(context);

        var resultado = await service.ObtenerTodasAsync(
            n, p, d, c, s, o, i, true
        );

        Assert.False(resultado.Exitoso);
        Assert.Equal(TipoErrorDieta.NoEncontrado, resultado.TipoError);
        Assert.Equal("Ítem no encontrado.", resultado.Error);
        Assert.Null(resultado.Datos);
    }

    // ==========================================
    // MODIFICACIONES NO AUTORIZADAS
    // ==========================================

    [Theory]
    [InlineData("Agregar", true)]
    [InlineData("Agregar", false)]
    [InlineData("Activar", true)]
    [InlineData("Activar", false)]
    [InlineData("Desactivar", true)]
    [InlineData("Desactivar", false)]
    public async Task Modificaciones_PacienteNoAutorizado_RechazaOperacion(
        string operacion,
        bool nutricionistaAjeno)
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        IAlternativaItemComidaService service =
            new AlternativaItemComidaService(context);

        int n = nutricionistaAjeno
            ? e.NutricionistaAjenoId
            : e.NutricionistaId;

        int p = nutricionistaAjeno
            ? e.PacienteId
            : int.MaxValue;

        int d = e.DietaId;
        int c = e.ComidaId;
        int s = e.SeccionId;
        int o = e.OpcionId;
        int i = e.ItemId;

        if (operacion == "Agregar")
        {
            var resultado = await service.AgregarAsync(
                n, p, d, c, s, o, i,
                new AgregarAlternativaItemComidaDto
                {
                    AlimentoId = e.AlimentoDestinoId,
                    GrupoEquivalenciaId = e.GrupoId
                }
            );

            VerificarNoEncontrado(resultado);
            Assert.Null(resultado.Datos);
        }
        else
        {
            bool activar = operacion == "Activar";

            int alternativaId = activar
                ? e.AlternativaInactivaId
                : e.AlternativaActivaId;

            var resultado = await service.CambiarEstadoAsync(
                n, p, d, c, s, o, i,
                alternativaId,
                activar
            );

            VerificarNoEncontrado(resultado);
            Assert.False(resultado.Datos);
        }

        await using var verificacion = bd.CrearContexto();

        var alternativas = await verificacion.AlternativasItemsComidas
            .ToListAsync();

        Assert.Equal(2, alternativas.Count);

        var activa = Assert.Single(alternativas.Where(a =>
            a.Id == e.AlternativaActivaId
        ));

        var inactiva = Assert.Single(alternativas.Where(a =>
            a.Id == e.AlternativaInactivaId
        ));

        Assert.True(activa.Activa);
        Assert.False(inactiva.Activa);

        Assert.Equal(e.AlimentoDestinoId, activa.AlimentoId);
        Assert.Equal(e.OtroAlimentoId, inactiva.AlimentoId);

        Assert.Equal(e.GrupoId, activa.GrupoEquivalenciaId);
        Assert.Equal(e.GrupoId, inactiva.GrupoEquivalenciaId);

        Assert.All(alternativas, alternativa =>
            Assert.Equal(e.ItemId, alternativa.ItemOpcionComidaId)
        );

        var item = await verificacion.ItemsOpcionesComidas
            .SingleAsync(x => x.Id == e.ItemId);

        Assert.Equal(100m, item.Cantidad);
        Assert.Equal(e.AlimentoOrigenId, item.AlimentoId);
    }

    // ==========================================
    // METODOS AUXILIARES
    // ==========================================

    private static void VerificarNoEncontrado<T>(
        ResultadoDieta<T> resultado)
    {
        Assert.False(resultado.Exitoso);
        Assert.Equal(TipoErrorDieta.NoEncontrado, resultado.TipoError);
        Assert.Equal("Ítem no encontrado.", resultado.Error);
    }

    private static Task<ResultadoDieta<List<AlternativaItemComidaDto>>>
        ListarAsync(
            IAlternativaItemComidaService service,
            EscenarioPrueba e,
            bool incluirInactivas)
    {
        return service.ObtenerTodasAsync(
            e.NutricionistaId,
            e.PacienteId,
            e.DietaId,
            e.ComidaId,
            e.SeccionId,
            e.OpcionId,
            e.ItemId,
            incluirInactivas
        );
    }

    // ==========================================
    // DATOS DE PRUEBA
    // ==========================================

    private static async Task<EscenarioPrueba> CrearEscenarioAsync(
        BaseDatosPruebas bd)
    {
        await using var context = bd.CrearContexto();

        var nutricionista = new Nutricionista
        {
            Nombre = "Nutricionista A",
            Apellido = "Prueba",
            UserName = "nutri.a@test.local",
            NormalizedUserName = "NUTRI.A@TEST.LOCAL"
        };

        var nutricionistaAjeno = new Nutricionista
        {
            Nombre = "Nutricionista B",
            Apellido = "Prueba",
            UserName = "nutri.b@test.local",
            NormalizedUserName = "NUTRI.B@TEST.LOCAL"
        };

        var paciente = new Paciente
        {
            Nombre = "Paciente A",
            Apellido = "Prueba",
            UserName = "paciente.a@test.local",
            NormalizedUserName = "PACIENTE.A@TEST.LOCAL",
            Nutricionista = nutricionista
        };

        var otroPaciente = new Paciente
        {
            Nombre = "Paciente B",
            Apellido = "Prueba",
            UserName = "paciente.b@test.local",
            NormalizedUserName = "PACIENTE.B@TEST.LOCAL",
            Nutricionista = nutricionista
        };

        var dieta = new Dieta
        {
            Paciente = paciente,
            Nombre = "Dieta de prueba",
            Estado = EstadoDieta.Borrador,
            Version = 1,
            FechaInicio = new DateOnly(2026, 12, 1)
        };

        var comida = new Comida
        {
            Dieta = dieta,
            Nombre = "Almuerzo",
            Tipo = TipoComida.Almuerzo,
            Orden = 1
        };

        var seccion = new SeccionComida
        {
            Comida = comida,
            Nombre = "Proteinas",
            Tipo = TipoSeccionComida.Proteina,
            Orden = 1
        };

        var opcion = new OpcionSeccionComida
        {
            SeccionComida = seccion,
            Nombre = "Opcion principal",
            EsPredeterminada = true,
            Orden = 1
        };

        var categoria = new CategoriaAlimento
        {
            Nutricionista = nutricionista,
            Nombre = "Proteinas"
        };

        var origen = CrearAlimento(
            nutricionista,
            categoria,
            "Alimento origen",
            20m
        );

        var destino = CrearAlimento(
            nutricionista,
            categoria,
            "Zeta",
            32m
        );

        var otroAlimento = CrearAlimento(
            nutricionista,
            categoria,
            "Alfa",
            10m
        );

        var grupo = new GrupoEquivalencia
        {
            Nutricionista = nutricionista,
            Nombre = "Grupo de proteinas",
            Criterio = CriterioEquivalencia.Proteinas,
            Activo = true
        };

        var equivalencias = new[]
        {
            new EquivalenciaAlimento
            {
                GrupoEquivalencia = grupo,
                Alimento = origen,
                Activa = true
            },

            new EquivalenciaAlimento
            {
                GrupoEquivalencia = grupo,
                Alimento = destino,
                Activa = true
            },

            new EquivalenciaAlimento
            {
                GrupoEquivalencia = grupo,
                Alimento = otroAlimento,
                Activa = true
            }
        };

        var item = new ItemOpcionComida
        {
            OpcionSeccionComida = opcion,
            Alimento = origen,
            Cantidad = 100m,
            UnidadMedida = UnidadMedida.Gramos,
            Orden = 1
        };

        var alternativaActiva = new AlternativaItemComida
        {
            ItemOpcionComida = item,
            Alimento = destino,
            GrupoEquivalencia = grupo,
            Activa = true
        };

        var alternativaInactiva = new AlternativaItemComida
        {
            ItemOpcionComida = item,
            Alimento = otroAlimento,
            GrupoEquivalencia = grupo,
            Activa = false
        };

        context.AddRange(
            nutricionista,
            nutricionistaAjeno,
            paciente,
            otroPaciente,
            dieta,
            comida,
            seccion,
            opcion,
            categoria,
            origen,
            destino,
            otroAlimento,
            grupo,
            item,
            alternativaActiva,
            alternativaInactiva
        );

        context.EquivalenciasAlimentos.AddRange(equivalencias);

        await context.SaveChangesAsync();

        return new EscenarioPrueba(
            nutricionista.Id,
            nutricionistaAjeno.Id,
            paciente.Id,
            otroPaciente.Id,
            dieta.Id,
            comida.Id,
            seccion.Id,
            opcion.Id,
            item.Id,
            origen.Id,
            destino.Id,
            otroAlimento.Id,
            grupo.Id,
            alternativaActiva.Id,
            alternativaInactiva.Id
        );
    }

    private static Alimento CrearAlimento(
        Nutricionista nutricionista,
        CategoriaAlimento categoria,
        string nombre,
        decimal proteinas)
    {
        return new Alimento
        {
            Nutricionista = nutricionista,
            Categoria = categoria,
            Nombre = nombre,

            CantidadBase = 100m,
            UnidadBase = UnidadMedida.Gramos,

            Calorias = 200m,
            Proteinas = proteinas,
            Carbohidratos = 20m,
            Grasas = 8m,

            Activo = true
        };
    }

    private sealed record EscenarioPrueba(
        int NutricionistaId,
        int NutricionistaAjenoId,
        int PacienteId,
        int OtroPacienteId,
        int DietaId,
        int ComidaId,
        int SeccionId,
        int OpcionId,
        int ItemId,
        int AlimentoOrigenId,
        int AlimentoDestinoId,
        int OtroAlimentoId,
        int GrupoId,
        int AlternativaActivaId,
        int AlternativaInactivaId
    );
}
