using NutriApi.Calculos;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using NutriApi.DTOs.Dietas;
using NutriApi.Services.Dietas;
using NutriApi.Tests.Infraestructura;
using NutriApp.Data;
using NutriApp.Enums;
using NutriApp.Models.Alimentos;
using NutriApp.Models.Dietas;
using NutriApp.Models.Usuarios;
using Xunit;

namespace NutriApi.Tests.Integracion.Dietas;

[Trait("Categoria", "Integracion")]
public class DietaServiceTests
{
    // ==========================================
    // LISTADO DE DIETAS
    // ==========================================

    [Fact]
    public async Task ObtenerTodasAsync_PacienteValido_OrdenaPorVersion()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        var escenario = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        var service = new DietaService(context);

        var resultado = await service.ObtenerTodasAsync(
            escenario.NutricionistaId,
            escenario.PacienteId
        );

        Assert.True(resultado.Exitoso);
        Assert.Equal(TipoErrorDieta.Ninguno, resultado.TipoError);
        Assert.NotNull(resultado.Datos);

        Assert.Equal(2, resultado.Datos!.Count);

        Assert.Equal(
            new[] { 2, 1 },
            resultado.Datos.Select(d => d.Version).ToArray()
        );

        Assert.Equal(
            escenario.DietaActivaId,
            resultado.Datos[0].Id
        );

        Assert.Equal("Activa", resultado.Datos[0].Estado);
        Assert.Equal("Archivada", resultado.Datos[1].Estado);

        Assert.Equal(1, resultado.Datos[0].CantidadComidas);
        Assert.Equal(0, resultado.Datos[1].CantidadComidas);

        Assert.Equal<decimal?>(
            260m,
            resultado.Datos[0].ObjetivoCalorias
        );

        Assert.DoesNotContain(resultado.Datos, d =>
            d.Id == escenario.DietaAjenaId
        );
    }

    [Fact]
    public async Task ObtenerTodasAsync_PacienteSinDietas_RetornaListaVacia()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        var escenario = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        var service = new DietaService(context);

        var resultado = await service.ObtenerTodasAsync(
            escenario.NutricionistaId,
            escenario.PacienteSinDietasId
        );

        Assert.True(resultado.Exitoso);
        Assert.NotNull(resultado.Datos);
        Assert.Empty(resultado.Datos!);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ObtenerTodasAsync_PacienteNoAutorizado_RechazaConsulta(
        bool pacienteExiste)
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        var escenario = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        var service = new DietaService(context);

        var resultado = await service.ObtenerTodasAsync(
            escenario.NutricionistaId,
            pacienteExiste
                ? escenario.PacienteAjenoId
                : int.MaxValue
        );

        VerificarNoEncontrado(
            resultado,
            "Paciente no encontrado."
        );
    }

    // ==========================================
    // DETALLE DE DIETA
    // ==========================================

    private sealed class LecturasDetalle : IMaterializationInterceptor
    {
        public List<OpcionSeccionComida> Opciones { get; } = [];
        public int Items { get; private set; }

        public object InitializedInstance(MaterializationInterceptionData datos, object entidad)
        {
            if (entidad is OpcionSeccionComida opcion)
                Opciones.Add(opcion);
            if (entidad is ItemOpcionComida)
                Items++;
            return entidad;
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ObtenerPorIdAsync_SoloCargaOpcionesPredeterminadasYConservaSecciones(
        bool conPredeterminada)
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();
        var e = await CrearEscenarioAsync(bd);
        await using var origen = bd.CrearContexto();
        if (!conPredeterminada)
        {
            var principal = await origen.OpcionesSeccionesComidas.SingleAsync(o => o.EsPredeterminada);
            principal.EsPredeterminada = false;
            await origen.SaveChangesAsync();
        }

        var lecturas = new LecturasDetalle();
        var opciones = new DbContextOptionsBuilder<NutriAppDbContext>(
            (DbContextOptions<NutriAppDbContext>)origen.GetService<IDbContextOptions>()
        ).AddInterceptors(lecturas).Options;
        await using var contexto = new NutriAppDbContext(opciones);
        var resultado = await new DietaService(contexto)
            .ObtenerPorIdAsync(e.NutricionistaId, e.PacienteId, e.DietaActivaId);

        Assert.NotNull(resultado.Datos);
        Assert.Equal(conPredeterminada ? 0 : 1, resultado.Datos.Totales.SeccionesSinOpcionPredeterminada);
        Assert.Equal(conPredeterminada ? 1 : 0, lecturas.Items);
        Assert.Equal(conPredeterminada ? 1 : 0, lecturas.Opciones.Count);
        Assert.All(lecturas.Opciones, o => Assert.True(o.EsPredeterminada));
    }

    [Fact]
    public async Task ObtenerPorIdAsync_DietaValida_RetornaDetalleYTotales()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        var escenario = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        var service = new DietaService(context);

        var resultado = await service.ObtenerPorIdAsync(
            escenario.NutricionistaId,
            escenario.PacienteId,
            escenario.DietaActivaId
        );

        Assert.True(resultado.Exitoso);
        Assert.NotNull(resultado.Datos);

        var dieta = resultado.Datos!;

        Assert.Equal(escenario.DietaActivaId, dieta.Id);
        Assert.Equal(escenario.PacienteId, dieta.PacienteId);
        Assert.Equal("Dieta activa", dieta.Nombre);
        Assert.Equal("Activa", dieta.Estado);
        Assert.Equal(2, dieta.Version);

        Assert.Equal(1, dieta.CantidadComidas);

        Assert.Equal<decimal?>(260m, dieta.ObjetivoCalorias);
        Assert.Equal<decimal?>(26m, dieta.ObjetivoProteinas);
        Assert.Equal<decimal?>(39m, dieta.ObjetivoCarbohidratos);
        Assert.Equal<decimal?>(13m, dieta.ObjetivoGrasas);

        Assert.Equal<decimal?>(200m, dieta.Totales.Calorias);
        Assert.Equal<decimal?>(20m, dieta.Totales.Proteinas);
        Assert.Equal<decimal?>(30m, dieta.Totales.Carbohidratos);
        Assert.Equal<decimal?>(10m, dieta.Totales.Grasas);

        Assert.Equal(1, dieta.Totales.CantidadItems);
        Assert.Equal(0, dieta.Totales.ItemsSinCalculo);
        Assert.True(dieta.Totales.EsCompleto);
    }

    [Fact]
    public async Task ObtenerEditorAsync_ProyectaMenusEnOrdenYUsaElPredeterminadoEnLosTotales()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();
        var e = await CrearEscenarioAsync(bd, borrador: true);
        await using var context = bd.CrearContexto();

        var comida = await context.Comidas
            .Include(c => c.Secciones)
                .ThenInclude(s => s.Opciones)
                    .ThenInclude(o => o.Items)
                        .ThenInclude(i => i.Alimento)
            .SingleAsync(c => c.Id == e.ComidaId);
        var seccion = Assert.Single(comida.Secciones);
        seccion.Tipo = TipoSeccionComida.General;
        seccion.Nombre = "Menú completo";
        seccion.Observaciones = "Elegir una opción";
        var principal = Assert.Single(seccion.Opciones, o => o.EsPredeterminada);
        var alternativo = Assert.Single(seccion.Opciones, o => !o.EsPredeterminada);
        principal.Orden = 2;
        alternativo.Orden = 1;
        var primerItem = Assert.Single(principal.Items);
        primerItem.Indicaciones = "Servir tibio";
        var itemAlternativo = Assert.Single(alternativo.Items);
        itemAlternativo.Alimento = new Alimento
        {
            NutricionistaId = e.NutricionistaId,
            CategoriaAlimentoId = primerItem.Alimento.CategoriaAlimentoId,
            Nombre = "Alimento con proteína desconocida",
            CantidadBase = 100m,
            UnidadBase = UnidadMedida.Gramos,
            Calorias = 140m,
            Carbohidratos = 0m,
            Grasas = 10m
        };

        var desayuno = new Comida
        {
            DietaId = e.DietaActivaId,
            Tipo = TipoComida.Desayuno,
            Nombre = "Desayuno",
            Orden = 0,
            Secciones =
            [
                new SeccionComida
                {
                    Tipo = TipoSeccionComida.General,
                    Opciones =
                    [
                        new OpcionSeccionComida
                        {
                            EsPredeterminada = true,
                            Items =
                            [
                                new ItemOpcionComida
                                {
                                    Alimento = primerItem.Alimento,
                                    Cantidad = 50.25m,
                                    UnidadMedida = UnidadMedida.Gramos
                                }
                            ]
                        }
                    ]
                }
            ]
        };
        var alternativa = new AlternativaItemComida
        {
            ItemOpcionComida = primerItem,
            Alimento = itemAlternativo.Alimento,
            GrupoEquivalencia = new GrupoEquivalencia { NutricionistaId = e.NutricionistaId },
            Activa = false
        };
        context.AddRange(
            desayuno,
            alternativa,
            new HidratacionDieta { DietaId = e.DietaActivaId, MililitrosDiarios = 2000 },
            new SuplementacionDieta
            {
                DietaId = e.DietaActivaId,
                Items = [new ItemSuplementacion { Nombre = "Suplemento de prueba" }]
            }
        );
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        var servicio = new DietaService(context);
        var resultado = await servicio.ObtenerEditorAsync(e.NutricionistaId, e.PacienteId, e.DietaActivaId);
        var detalle = await servicio.ObtenerPorIdAsync(e.NutricionistaId, e.PacienteId, e.DietaActivaId);

        Assert.True(resultado.Exitoso);
        var editor = Assert.IsType<DietaEditorDto>(resultado.Datos);
        Assert.Equal("Simple", editor.Modo);
        Assert.True(editor.Editable);
        Assert.Empty(editor.Incompatibilidades);
        Assert.Equal(new[] { desayuno.Id, comida.Id }, editor.Comidas.Select(c => c.Id));
        Assert.Equal(2000, editor.Hidratacion!.MililitrosDiarios);
        Assert.Equal("Suplemento de prueba", Assert.Single(editor.Suplementacion!.Items).Nombre);

        var almuerzo = editor.Comidas[1];
        Assert.Equal("Menú completo", almuerzo.NombreSeccion);
        Assert.Equal("Elegir una opción", almuerzo.ObservacionesSeccion);
        Assert.Equal(new[] { alternativo.Id, principal.Id }, almuerzo.Menus.Select(m => m.Id));
        Assert.Equal(200m, almuerzo.Totales.Calorias);
        Assert.False(almuerzo.Menus[0].EsPredeterminado);
        Assert.Equal(210m, almuerzo.Menus[0].Totales.Calorias);
        Assert.Null(almuerzo.Menus[0].Totales.Proteinas);
        Assert.False(almuerzo.Menus[0].Totales.EsCompleto);
        var nutricionAlternativa = Assert.Single(almuerzo.Menus[0].Items).Nutricion!;
        Assert.Null(nutricionAlternativa.Proteinas);
        Assert.Equal(0m, nutricionAlternativa.Carbohidratos);
        var item = Assert.Single(almuerzo.Menus[1].Items);
        Assert.Equal(primerItem.Id, item.Id);
        Assert.Equal("Alimento de prueba", item.Nombre);
        Assert.Equal("Gramos", item.UnidadMedida);
        Assert.Equal("Servir tibio", item.Indicaciones);
        var alternativaLeida = Assert.Single(item.Alternativas);
        Assert.Equal(alternativa.Id, alternativaLeida.Id);
        Assert.False(alternativaLeida.Activa);
        Assert.Equal(300.50m, editor.Dieta.Totales.Calorias);
        Assert.Equivalent(detalle.Datos!.Totales, editor.Dieta.Totales, strict: true);
        Assert.Empty(context.ChangeTracker.Entries());
    }

    [Theory]
    [InlineData("SeccionNoGeneral")]
    [InlineData("MultiplesSecciones")]
    [InlineData("ComidaSinSeccion")]
    [InlineData("ComidaSinMenus")]
    [InlineData("SinPredeterminado")]
    [InlineData("DosPredeterminados")]
    [InlineData("MenuSinAlimentos")]
    [InlineData("AlimentoIncompatible")]
    public async Task ObtenerEditorAsync_FormaIncompatible_RetornaModoAvanzado(string escenario)
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();
        var e = await CrearEscenarioAsync(bd, borrador: true);
        await using var context = bd.CrearContexto();
        var comida = await context.Comidas
            .Include(c => c.Secciones)
                .ThenInclude(s => s.Opciones)
                    .ThenInclude(o => o.Items)
            .SingleAsync(c => c.Id == e.ComidaId);
        var seccion = Assert.Single(comida.Secciones);
        seccion.Tipo = TipoSeccionComida.General;
        var principal = Assert.Single(seccion.Opciones, o => o.EsPredeterminada);
        var codigo = escenario;

        switch (escenario)
        {
            case "SeccionNoGeneral":
                seccion.Tipo = TipoSeccionComida.Proteina;
                break;
            case "MultiplesSecciones":
                comida.Secciones.Add(new SeccionComida { Nombre = "Guarnición", Tipo = TipoSeccionComida.Vegetales });
                break;
            case "ComidaSinSeccion":
                comida.Secciones.Clear();
                break;
            case "ComidaSinMenus":
                seccion.Opciones.Clear();
                break;
            case "SinPredeterminado":
                principal.EsPredeterminada = false;
                codigo = "MenuPredeterminadoInvalido";
                break;
            case "DosPredeterminados":
                Assert.Single(seccion.Opciones, o => o != principal).EsPredeterminada = true;
                codigo = "MenuPredeterminadoInvalido";
                break;
            case "MenuSinAlimentos":
                principal.Items.Clear();
                break;
            case "AlimentoIncompatible":
                Assert.Single(principal.Items).UnidadMedida = UnidadMedida.Mililitros;
                break;
        }

        await context.SaveChangesAsync();
        var servicio = new DietaService(context);

        var resultado = await servicio.ObtenerEditorAsync(e.NutricionistaId, e.PacienteId, e.DietaActivaId);
        var detalle = await servicio.ObtenerPorIdAsync(e.NutricionistaId, e.PacienteId, e.DietaActivaId);

        Assert.True(resultado.Exitoso);
        var editor = Assert.IsType<DietaEditorDto>(resultado.Datos);
        Assert.Equal("Avanzado", editor.Modo);
        Assert.False(editor.Editable);
        Assert.Empty(editor.Comidas);
        Assert.Equal(new IncompatibilidadDietaEditorDto(comida.Id, codigo), Assert.Single(editor.Incompatibilidades));
        Assert.Equivalent(detalle.Datos!.Totales, editor.Dieta.Totales, strict: true);
    }

    [Theory]
    [InlineData(EstadoDieta.Borrador, true)]
    [InlineData(EstadoDieta.Archivada, false)]
    public async Task ObtenerEditorAsync_DietaSinComidas_SePuedeLeer(EstadoDieta estado, bool editable)
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();
        var e = await CrearEscenarioAsync(bd);
        await using var context = bd.CrearContexto();
        var dieta = await context.Dietas.SingleAsync(d => d.PacienteId == e.PacienteId && d.Version == 1);
        dieta.Estado = estado;
        if (estado == EstadoDieta.Archivada) dieta.VersionSnapshotNutricional = 1;
        await context.SaveChangesAsync();
        var servicio = new DietaService(context);

        var resultado = await servicio.ObtenerEditorAsync(e.NutricionistaId, e.PacienteId, dieta.Id);

        Assert.True(resultado.Exitoso);
        var editor = Assert.IsType<DietaEditorDto>(resultado.Datos);
        Assert.Equal("Simple", editor.Modo);
        Assert.Equal(editable, editor.Editable);
        Assert.Empty(editor.Comidas);
    }

    [Theory]
    [InlineData("Alimento")]
    [InlineData("Alternativa")]
    [InlineData("Grupo")]
    public async Task ObtenerEditorAsync_ReferenciaAOtroCatalogo_NoDevuelveDatos(string referencia)
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();
        var e = await CrearEscenarioAsync(bd);
        await using var context = bd.CrearContexto();
        var item = await context.ItemsOpcionesComidas.Include(i => i.Alimento)
            .FirstAsync(i => i.OpcionSeccionComida.SeccionComida.ComidaId == e.ComidaId);
        var ajeno = new Alimento
        {
            NutricionistaId = e.NutricionistaAjenoId,
            Categoria = new CategoriaAlimento { NutricionistaId = e.NutricionistaAjenoId },
            Nombre = "Alimento ajeno"
        };

        if (referencia == "Alimento")
        {
            item.Alimento = ajeno;
        }
        else
        {
            context.Add(new AlternativaItemComida
            {
                ItemOpcionComida = item,
                Alimento = referencia == "Alternativa" ? ajeno : item.Alimento,
                GrupoEquivalencia = new GrupoEquivalencia
                {
                    NutricionistaId = referencia == "Grupo" ? e.NutricionistaAjenoId : e.NutricionistaId
                },
                Activa = false
            });
        }

        await context.SaveChangesAsync();
        var servicio = new DietaService(context);

        var resultado = await servicio.ObtenerEditorAsync(e.NutricionistaId, e.PacienteId, e.DietaActivaId);

        Assert.False(resultado.Exitoso);
        Assert.Null(resultado.Datos);
        Assert.Equal(TipoErrorDieta.NoEncontrado, resultado.TipoError);
    }

    // ==========================================
    // ANALISIS NUTRICIONALES
    // ==========================================

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task AjustesPorciones_SoloCargaPredeterminadasYConservaCriterioDeCadaVersion(
        int cantidad)
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();
        var e = await CrearEscenarioAsync(bd);
        await using var origen = bd.CrearContexto();
        var menus = await origen.OpcionesSeccionesComidas.OrderBy(o => o.Orden).ToListAsync();
        for (var i = 0; i < menus.Count; i++)
            menus[i].EsPredeterminada = i < cantidad;
        await origen.SaveChangesAsync();

        var lecturas = new LecturasDetalle();
        var opciones = new DbContextOptionsBuilder<NutriAppDbContext>(
            (DbContextOptions<NutriAppDbContext>)origen.GetService<IDbContextOptions>()
        ).AddInterceptors(lecturas).Options;
        await using var contexto = new NutriAppDbContext(opciones);
        var servicio = new DietaService(contexto);

        var v1 = await servicio.ObtenerSugerenciasAjustePorcionesAsync(
            e.NutricionistaId, e.PacienteId, e.DietaActivaId, e.ComidaId);
        Assert.NotNull(v1.Datos);
        Assert.Equal(cantidad > 0, v1.Datos.EsCalculable);
        if (cantidad > 0)
            Assert.Equal(100m, Assert.Single(v1.Datos.Propuestas).CantidadActual);
        Assert.Equal(cantidad, lecturas.Items);
        Assert.Equal(cantidad, lecturas.Opciones.Count);

        var v2 = await servicio.ObtenerSugerenciasAjustePorcionesV2Async(
            e.NutricionistaId, e.PacienteId, e.DietaActivaId, e.ComidaId,
            PrioridadAjusteNutricional.Proteinas);
        Assert.NotNull(v2.Datos);
        Assert.Equal(cantidad == 1, v2.Datos.EsCalculable);
        Assert.Equal(2 * cantidad, lecturas.Items);
        Assert.Equal(2 * cantidad, lecturas.Opciones.Count);
        Assert.All(lecturas.Opciones, o => Assert.True(o.EsPredeterminada));
    }

    [Theory]
    [InlineData("Balance")]
    [InlineData("Distribucion")]
    [InlineData("Comparacion")]
    [InlineData("AjustesV1")]
    [InlineData("AjustesV2")]
    public async Task AnalisisNutricional_DietaValida_RetornaResultados(
        string operacion)
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        var service = new DietaService(context);

        switch (operacion)
        {
            case "Balance":
                {
                    var resultado =
                        await service.ObtenerBalanceNutricionalDiarioAsync(
                            e.NutricionistaId,
                            e.PacienteId,
                            e.DietaActivaId
                        );

                    Assert.True(resultado.Exitoso);
                    Assert.NotNull(resultado.Datos);

                    var balance = resultado.Datos!;

                    Assert.True(balance.CalculoCompleto);
                    Assert.True(balance.ObjetivosCompletos);

                    Assert.Equal<bool?>(
                        true,
                        balance.CumpleTolerancias
                    );

                    Assert.Equal<decimal?>(
                        -60m,
                        balance.Calorias.Diferencia
                    );

                    Assert.Empty(balance.Advertencias);

                    break;
                }

            case "Distribucion":
                {
                    var resultado =
                        await service.ObtenerDistribucionNutricionalAsync(
                            e.NutricionistaId,
                            e.PacienteId,
                            e.DietaActivaId
                        );

                    Assert.True(resultado.Exitoso);
                    Assert.NotNull(resultado.Datos);

                    Assert.True(resultado.Datos!.DistribucionCompleta);
                    Assert.False(resultado.Datos.TieneExcesos);

                    Assert.Equal(
                        260m,
                        resultado.Datos.Calorias.TotalAsignado
                    );

                    Assert.Equal<decimal?>(
                        0m,
                        resultado.Datos.Calorias.Diferencia
                    );

                    break;
                }

            case "Comparacion":
                {
                    var resultado =
                        await service.ObtenerComparacionCaloricaPorSeccionAsync(
                            e.NutricionistaId,
                            e.PacienteId,
                            e.DietaActivaId
                        );

                    Assert.True(resultado.Exitoso);
                    Assert.NotNull(resultado.Datos);

                    Assert.Equal(1, resultado.Datos!.SeccionesComparadas);

                    Assert.Equal<bool?>(
                        true,
                        resultado.Datos.CumpleTolerancia
                    );

                    var seccion = Assert.Single(
                        resultado.Datos.Secciones
                    );

                    Assert.Equal(2, seccion.CantidadOpciones);

                    Assert.Equal<decimal?>(
                        100m,
                        seccion.DiferenciaCalorias
                    );

                    Assert.Equal("DentroDeRango", seccion.Estado);

                    break;
                }

            case "AjustesV1":
                {
                    var resultado =
                        await service.ObtenerSugerenciasAjustePorcionesAsync(
                            e.NutricionistaId,
                            e.PacienteId,
                            e.DietaActivaId,
                            e.ComidaId
                        );

                    Assert.True(resultado.Exitoso);
                    Assert.NotNull(resultado.Datos);
                    Assert.True(resultado.Datos!.EsCalculable);

                    var propuesta = Assert.Single(
                        resultado.Datos.Propuestas
                    );

                    Assert.Equal(100m, propuesta.CantidadActual);
                    Assert.Equal(130m, propuesta.CantidadSugerida);

                    Assert.Equal(
                        260m,
                        propuesta.TotalesSimulados.Calorias
                    );

                    break;
                }

            case "AjustesV2":
                {
                    var resultado =
                        await service.ObtenerSugerenciasAjustePorcionesV2Async(
                            e.NutricionistaId,
                            e.PacienteId,
                            e.DietaActivaId,
                            e.ComidaId,
                            PrioridadAjusteNutricional.Proteinas
                        );

                    Assert.True(resultado.Exitoso);
                    Assert.NotNull(resultado.Datos);
                    Assert.True(resultado.Datos!.EsCalculable);

                    Assert.Equal(
                        "Proteinas",
                        resultado.Datos.PrioridadAplicada
                    );

                    var propuesta = Assert.Single(
                        resultado.Datos.Propuestas
                    );

                    Assert.Equal(130m, propuesta.CantidadSugerida);

                    Assert.Equal(
                        26m,
                        propuesta.TotalesSimulados.Proteinas
                    );

                    Assert.True(propuesta.MejoraPuntaje > 0m);

                    break;
                }

            default:
                throw new ArgumentException(nameof(operacion));
        }
    }

    // ==========================================
    // AISLAMIENTO DE CONSULTAS
    // ==========================================

    [Theory]
    [InlineData("Detalle", true)]
    [InlineData("Detalle", false)]
    [InlineData("Balance", true)]
    [InlineData("Balance", false)]
    [InlineData("Distribucion", true)]
    [InlineData("Distribucion", false)]
    [InlineData("Comparacion", true)]
    [InlineData("Comparacion", false)]
    [InlineData("AjustesV1", true)]
    [InlineData("AjustesV1", false)]
    [InlineData("AjustesV2", true)]
    [InlineData("AjustesV2", false)]
    public async Task ConsultasNutricionales_PertenenciaIncorrecta_NoDevuelvenDatos(
        string operacion,
        bool nutricionistaAjeno)
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        var service = new DietaService(context);

        int nutricionistaId = nutricionistaAjeno
            ? e.NutricionistaAjenoId
            : e.NutricionistaId;

        int pacienteId = nutricionistaAjeno
            ? e.PacienteId
            : e.PacienteSinDietasId;

        switch (operacion)
        {
            case "Detalle":
                VerificarNoEncontrado(
                    await service.ObtenerPorIdAsync(
                        nutricionistaId,
                        pacienteId,
                        e.DietaActivaId
                    )
                );
                break;

            case "Balance":
                VerificarNoEncontrado(
                    await service.ObtenerBalanceNutricionalDiarioAsync(
                        nutricionistaId,
                        pacienteId,
                        e.DietaActivaId
                    )
                );
                break;

            case "Distribucion":
                VerificarNoEncontrado(
                    await service.ObtenerDistribucionNutricionalAsync(
                        nutricionistaId,
                        pacienteId,
                        e.DietaActivaId
                    )
                );
                break;

            case "Comparacion":
                VerificarNoEncontrado(
                    await service.ObtenerComparacionCaloricaPorSeccionAsync(
                        nutricionistaId,
                        pacienteId,
                        e.DietaActivaId
                    )
                );
                break;

            case "AjustesV1":
                VerificarNoEncontrado(
                    await service.ObtenerSugerenciasAjustePorcionesAsync(
                        nutricionistaId,
                        pacienteId,
                        e.DietaActivaId,
                        e.ComidaId
                    ),
                    "Comida no encontrada."
                );
                break;

            case "AjustesV2":
                VerificarNoEncontrado(
                    await service.ObtenerSugerenciasAjustePorcionesV2Async(
                        nutricionistaId,
                        pacienteId,
                        e.DietaActivaId,
                        e.ComidaId,
                        PrioridadAjusteNutricional.Equilibrado
                    ),
                    "Comida no encontrada."
                );
                break;

            default:
                throw new ArgumentException(nameof(operacion));
        }
    }

    // ==========================================
    // PRIORIDAD INVALIDA
    // ==========================================

    [Fact]
    public async Task ObtenerSugerenciasV2_PrioridadInvalida_RechazaSolicitud()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        await using var context = bd.CrearContexto();

        var service = new DietaService(context);

        var resultado =
            await service.ObtenerSugerenciasAjustePorcionesV2Async(
                1,
                1,
                1,
                1,
                (PrioridadAjusteNutricional)999
            );

        Assert.False(resultado.Exitoso);

        Assert.Equal(
            TipoErrorDieta.Validacion,
            resultado.TipoError
        );

        Assert.Equal(
            "La prioridad nutricional no es válida.",
            resultado.Error
        );

        Assert.Null(resultado.Datos);
    }

    // ==========================================
    // VALIDACIONES DE CREACION
    // ==========================================

    [Fact]
    public async Task CrearAsync_FechaFinAnteriorAlInicio_RechazaDieta()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        var service = new DietaService(context);

        var dto = new CrearDietaDto
        {
            Nombre = "Nueva dieta",
            FechaInicio = new DateOnly(2026, 12, 10),
            FechaFin = new DateOnly(2026, 12, 9)
        };

        var resultado = await service.CrearAsync(
            e.NutricionistaId,
            e.PacienteId,
            dto
        );

        Assert.False(resultado.Exitoso);
        Assert.Equal(TipoErrorDieta.Validacion, resultado.TipoError);

        Assert.Equal(
            "La fecha de fin no puede ser anterior a la fecha de inicio.",
            resultado.Error
        );

        Assert.Null(resultado.Datos);
        Assert.Equal(3, context.Dietas.Count());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CrearAsync_PacienteNoAutorizado_RechazaDieta(
        bool pacienteExiste)
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        var service = new DietaService(context);

        var dto = new CrearDietaDto
        {
            Nombre = "Nueva dieta",
            FechaInicio = new DateOnly(2026, 12, 10)
        };

        var resultado = await service.CrearAsync(
            e.NutricionistaId,
            pacienteExiste
                ? e.PacienteAjenoId
                : int.MaxValue,
            dto
        );

        VerificarNoEncontrado(
            resultado,
            "Paciente no encontrado."
        );

        Assert.Equal(3, context.Dietas.Count());
    }

    // ==========================================
    // VALIDACION DE COPIA
    // ==========================================

    [Fact]
    public async Task CopiarAOtroPacienteAsync_MismoPaciente_RechazaOperacion()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        var service = new DietaService(context);

        var resultado = await service.CopiarAOtroPacienteAsync(
            e.NutricionistaId,
            e.PacienteId,
            e.DietaActivaId,
            e.PacienteId
        );

        Assert.False(resultado.Exitoso);
        Assert.Equal(TipoErrorDieta.Validacion, resultado.TipoError);

        Assert.Equal(
            "Para el mismo paciente utilizá la opción de duplicar dieta.",
            resultado.Error
        );

        Assert.Null(resultado.Datos);
        Assert.Equal(3, context.Dietas.Count());
    }

    // ==========================================
    // METODOS AUXILIARES
    // ==========================================

    private static void VerificarNoEncontrado<T>(
        ResultadoDieta<T> resultado,
        string mensaje = "Dieta no encontrada.")
    {
        Assert.False(resultado.Exitoso);

        Assert.Equal(
            TipoErrorDieta.NoEncontrado,
            resultado.TipoError
        );

        Assert.Equal(mensaje, resultado.Error);
        Assert.Null(resultado.Datos);
    }

    private static async Task<EscenarioPrueba> CrearEscenarioAsync(
        BaseDatosPruebas bd, bool borrador = false)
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

        var paciente = CrearPaciente(
            nutricionista,
            "Paciente A",
            "paciente.a@test.local"
        );

        var pacienteSinDietas = CrearPaciente(
            nutricionista,
            "Paciente sin dietas",
            "paciente.vacio@test.local"
        );

        var pacienteAjeno = CrearPaciente(
            nutricionistaAjeno,
            "Paciente B",
            "paciente.b@test.local"
        );

        var categoria = new CategoriaAlimento
        {
            Nombre = "Proteinas",
            Nutricionista = nutricionista
        };

        var alimento = new Alimento
        {
            Nombre = "Alimento de prueba",
            Nutricionista = nutricionista,
            Categoria = categoria,

            CantidadBase = 100m,
            UnidadBase = UnidadMedida.Gramos,

            Calorias = 200m,
            Proteinas = 20m,
            Carbohidratos = 30m,
            Grasas = 10m
        };

        var dietaArchivada = new Dieta
        {
            Nombre = "Dieta archivada",
            Paciente = paciente,
            Version = 1,
            Estado = EstadoDieta.Archivada,

            FechaInicio = new DateOnly(2026, 11, 1),
            FechaFin = new DateOnly(2026, 11, 30)
        };

        var dietaActiva = new Dieta
        {
            Nombre = "Dieta activa",
            Paciente = paciente,
            Version = 2,
            Estado = borrador ? EstadoDieta.Borrador : EstadoDieta.Activa,

            FechaInicio = new DateOnly(2026, 12, 1),

            ObjetivoCalorias = 260m,
            ObjetivoProteinas = 26m,
            ObjetivoCarbohidratos = 39m,
            ObjetivoGrasas = 13m
        };

        var dietaAjena = new Dieta
        {
            Nombre = "Dieta ajena",
            Paciente = pacienteAjeno,
            Version = 1,
            Estado = EstadoDieta.Activa,

            FechaInicio = new DateOnly(2026, 12, 1)
        };

        var comida = new Comida
        {
            Nombre = "Almuerzo",
            Dieta = dietaActiva,
            Tipo = TipoComida.Almuerzo,
            Orden = 1,

            ObjetivoCalorias = 260m,
            ObjetivoProteinas = 26m,
            ObjetivoCarbohidratos = 39m,
            ObjetivoGrasas = 13m
        };

        var seccion = new SeccionComida
        {
            Nombre = "Proteinas",
            Comida = comida,
            Tipo = TipoSeccionComida.Proteina,
            Orden = 1
        };

        var opcionPrincipal = new OpcionSeccionComida
        {
            Nombre = "Opcion principal",
            SeccionComida = seccion,
            EsPredeterminada = true,
            Orden = 1
        };

        var opcionAlternativa = new OpcionSeccionComida
        {
            Nombre = "Opcion alternativa",
            SeccionComida = seccion,
            EsPredeterminada = false,
            Orden = 2
        };

        var itemPrincipal = new ItemOpcionComida
        {
            OpcionSeccionComida = opcionPrincipal,
            Alimento = alimento,
            Cantidad = 100m,
            UnidadMedida = UnidadMedida.Gramos,
            Orden = 1
        };

        var itemAlternativo = new ItemOpcionComida
        {
            OpcionSeccionComida = opcionAlternativa,
            Alimento = alimento,
            Cantidad = 150m,
            UnidadMedida = UnidadMedida.Gramos,
            Orden = 1
        };

        context.AddRange(
            nutricionista,
            nutricionistaAjeno,
            paciente,
            pacienteSinDietas,
            pacienteAjeno,
            categoria,
            alimento,
            dietaArchivada,
            dietaActiva,
            dietaAjena,
            comida,
            seccion,
            opcionPrincipal,
            opcionAlternativa,
            itemPrincipal,
            itemAlternativo
        );

        await context.SaveChangesAsync();
        if (!borrador)
            await new SnapshotNutricionalDietaService(context, TimeProvider.System)
                .CapturarAsync(nutricionista.Id, paciente.Id, dietaActiva.Id);
        await context.SaveChangesAsync();

        return new EscenarioPrueba(
            nutricionista.Id,
            nutricionistaAjeno.Id,
            paciente.Id,
            pacienteSinDietas.Id,
            pacienteAjeno.Id,
            dietaActiva.Id,
            dietaAjena.Id,
            comida.Id
        );
    }

    private static Paciente CrearPaciente(
        Nutricionista nutricionista,
        string nombre,
        string usuario)
    {
        return new Paciente
        {
            Nombre = nombre,
            Apellido = "Prueba",
            Nutricionista = nutricionista,
            UserName = usuario,
            NormalizedUserName = usuario.ToUpperInvariant()
        };
    }

    private sealed record EscenarioPrueba(
        int NutricionistaId,
        int NutricionistaAjenoId,
        int PacienteId,
        int PacienteSinDietasId,
        int PacienteAjenoId,
        int DietaActivaId,
        int DietaAjenaId,
        int ComidaId
    );
}
