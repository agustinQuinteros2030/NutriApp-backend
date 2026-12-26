using Microsoft.EntityFrameworkCore;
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
public class ComidaServiceTests
{
    // ==========================================
    // LISTADO DE COMIDAS
    // ==========================================

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Listados_NpgsqlIncluyePertenenciaColeccionYConteoEnLaMismaConsulta(bool secciones)
    {
        var opciones = new DbContextOptionsBuilder<NutriAppDbContext>()
            .UseNpgsql("Host=localhost;Database=prueba")
            .Options;
        using var contexto = new NutriAppDbContext(opciones);
        var servicio = new ComidaService(contexto);
        var sql = secciones
            ? servicio.ConsultarSecciones(1, 2, 3, 4).Take(2).ToQueryString()
            : servicio.ConsultarComidas(1, 2, 3).Take(2).ToQueryString();

        Assert.Contains("NutricionistaId", sql);
        Assert.Contains("PacienteId", sql);
        Assert.Contains("LEFT JOIN", sql);
        Assert.Contains("count(", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("ORDER BY", sql);
    }

    [Fact]
    public async Task ObtenerComidasAsync_DietaValida_OrdenaComidas()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        IComidaService service = new ComidaService(context);

        var resultado = await service.ObtenerComidasAsync(
            e.NutricionistaId,
            e.PacienteId,
            e.DietaId
        );

        Assert.True(resultado.Exitoso);
        Assert.Equal(TipoErrorDieta.Ninguno, resultado.TipoError);
        Assert.NotNull(resultado.Datos);

        Assert.Equal(3, resultado.Datos!.Count);

        Assert.Equal(
            new[] { 1, 1, 2 },
            resultado.Datos.Select(c => c.Orden).ToArray()
        );

        Assert.Equal(
            new[]
            {
                Math.Min(e.DesayunoId, e.MeriendaId),
                Math.Max(e.DesayunoId, e.MeriendaId),
                e.ComidaId
            },
            resultado.Datos.Select(c => c.Id).ToArray()
        );

        var almuerzo = resultado.Datos.Last();

        Assert.Equal("Almuerzo", almuerzo.Nombre);
        Assert.Equal("Almuerzo", almuerzo.Tipo);
        Assert.Equal(2, almuerzo.CantidadSecciones);
    }

    [Fact]
    public async Task ObtenerComidasAsync_DietaVacia_RetornaListaVacia()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        IComidaService service = new ComidaService(context);

        var resultado = await service.ObtenerComidasAsync(
            e.NutricionistaId,
            e.PacienteId,
            e.DietaVaciaId
        );

        Assert.True(resultado.Exitoso);
        Assert.NotNull(resultado.Datos);
        Assert.Empty(resultado.Datos!);
    }

    // ==========================================
    // COMIDA SIN SECCIONES
    // ==========================================

    [Fact]
    public async Task ObtenerComidaAsync_SinSecciones_RetornaTotalesEnCero()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        IComidaService service = new ComidaService(context);

        var resultado = await service.ObtenerComidaAsync(
            e.NutricionistaId,
            e.PacienteId,
            e.DietaId,
            e.DesayunoId
        );

        Assert.True(resultado.Exitoso);
        Assert.NotNull(resultado.Datos);

        Assert.Empty(resultado.Datos!.Secciones);

        Assert.Equal<decimal?>(0m, resultado.Datos.Totales.Calorias);
        Assert.Equal<decimal?>(0m, resultado.Datos.Totales.Proteinas);
        Assert.Equal<decimal?>(0m, resultado.Datos.Totales.Carbohidratos);
        Assert.Equal<decimal?>(0m, resultado.Datos.Totales.Grasas);

        Assert.Equal(0, resultado.Datos.Totales.CantidadItems);
        Assert.True(resultado.Datos.Totales.EsCompleto);

        var secciones = await service.ObtenerSeccionesAsync(
            e.NutricionistaId,
            e.PacienteId,
            e.DietaId,
            e.DesayunoId
        );

        Assert.True(secciones.Exitoso);
        Assert.NotNull(secciones.Datos);
        Assert.Empty(secciones.Datos!);
    }

    // ==========================================
    // DETALLE Y TOTALES NUTRICIONALES
    // ==========================================

    [Fact]
    public void ObtenerComidaAsync_NpgsqlFiltraLosItemsEnSql()
    {
        var opciones = new DbContextOptionsBuilder<NutriAppDbContext>()
            .UseNpgsql("Host=localhost;Database=prueba")
            .Options;
        using var contexto = new NutriAppDbContext(opciones);
        // ToQueryString solo muestra la primera sentencia en modo dividido.
        var sql = new ComidaService(contexto).ConsultarDetalle(1, 2, 3, 4)
            .AsSingleQuery().ToQueryString();

        Assert.Contains("EsPredeterminada", sql);
        Assert.Contains("IN (", sql);
        Assert.True(sql.Contains("ROW_NUMBER()") || sql.Contains("LIMIT 1"), sql);
    }

    [Theory]
    [InlineData(false, false, 1, 2)]
    [InlineData(false, true, 1, 2)]
    [InlineData(true, true, 1, 1)]
    [InlineData(true, true, 2, 1)]
    public async Task ObtenerComidaAsync_CargaItemsSoloDeLaOpcionQueIntervieneEnLosTotales(
        bool primera, bool segunda, int ordenPrimera, int ordenSegunda)
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();
        var e = await CrearEscenarioAsync(bd);
        await using var contexto = bd.CrearContexto();
        var opciones = await contexto.OpcionesSeccionesComidas
            .Where(o => o.SeccionComidaId == e.SeccionPrincipalId)
            .OrderBy(o => o.Id).ToListAsync();
        opciones[0].EsPredeterminada = primera;
        opciones[0].Orden = ordenPrimera;
        opciones[1].EsPredeterminada = segunda;
        opciones[1].Orden = ordenSegunda;
        await contexto.SaveChangesAsync();
        contexto.ChangeTracker.Clear();

        var servicio = new ComidaService(contexto);
        var comida = await servicio.ConsultarDetalle(e.NutricionistaId, e.PacienteId, e.DietaId, e.ComidaId)
            .SingleAsync();
        var seccion = Assert.Single(comida.Secciones, s => s.Id == e.SeccionPrincipalId);
        Assert.Equal(2, seccion.Opciones.Count);
        var seleccionada = primera && ordenPrimera <= ordenSegunda ? opciones[0] : segunda ? opciones[1] : null;
        foreach (var opcion in seccion.Opciones)
        {
            if (opcion.Id == seleccionada?.Id)
                Assert.NotNull(Assert.Single(opcion.Items).Alimento);
            else
                Assert.Empty(opcion.Items);
        }
        Assert.NotNull(Assert.Single(Assert.Single(comida.Secciones,
            s => s.Id == e.SeccionSecundariaId).Opciones.Single().Items).Alimento);
    }

    [Fact]
    public async Task ObtenerComidaAsync_ComidaValida_RetornaDetalleYTotales()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        IComidaService service = new ComidaService(context);

        var resultado = await service.ObtenerComidaAsync(
            e.NutricionistaId,
            e.PacienteId,
            e.DietaId,
            e.ComidaId
        );

        Assert.True(resultado.Exitoso);
        Assert.NotNull(resultado.Datos);

        var comida = resultado.Datos!;

        Assert.Equal(e.ComidaId, comida.Id);
        Assert.Equal(e.DietaId, comida.DietaId);
        Assert.Equal("Almuerzo", comida.Nombre);
        Assert.Equal("Almuerzo", comida.Tipo);
        Assert.Equal("Observaciones de prueba", comida.Observaciones);

        Assert.Equal<decimal?>(350m, comida.ObjetivoCalorias);
        Assert.Equal<decimal?>(35m, comida.ObjetivoProteinas);
        Assert.Equal<decimal?>(50m, comida.ObjetivoCarbohidratos);
        Assert.Equal<decimal?>(20m, comida.ObjetivoGrasas);

        Assert.Equal<decimal?>(300m, comida.Totales.Calorias);
        Assert.Equal<decimal?>(30m, comida.Totales.Proteinas);
        Assert.Equal<decimal?>(45m, comida.Totales.Carbohidratos);
        Assert.Equal<decimal?>(15m, comida.Totales.Grasas);

        Assert.Equal(2, comida.Totales.CantidadItems);
        Assert.Equal(0, comida.Totales.ItemsSinCalculo);
        Assert.Equal(0, comida.Totales.SeccionesSinOpcionPredeterminada);

        Assert.True(comida.Totales.EsCompleto);

        Assert.Equal(
            new[] { e.SeccionSecundariaId, e.SeccionPrincipalId },
            comida.Secciones.Select(s => s.Id).ToArray()
        );

        Assert.Equal(1, comida.Secciones[0].CantidadOpciones);
        Assert.Equal(2, comida.Secciones[1].CantidadOpciones);

        var secciones = await service.ObtenerSeccionesAsync(
            e.NutricionistaId,
            e.PacienteId,
            e.DietaId,
            e.ComidaId
        );

        Assert.True(secciones.Exitoso);
        Assert.NotNull(secciones.Datos);

        Assert.Equal(
            new[] { e.SeccionSecundariaId, e.SeccionPrincipalId },
            secciones.Datos!.Select(s => s.Id).ToArray()
        );

        Assert.Equal("Proteina", secciones.Datos[1].Tipo);

        Assert.Equal(
            "Observaciones de seccion",
            secciones.Datos[1].Observaciones
        );

        Assert.Equal(2, secciones.Datos[1].CantidadOpciones);
    }

    // ==========================================
    // OPCION PREDETERMINADA AUSENTE
    // ==========================================

    [Fact]
    public async Task ObtenerComidaAsync_SinPredeterminada_MarcaTotalesIncompletos()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using (var context = bd.CrearContexto())
        {
            var opcion = await context.OpcionesSeccionesComidas
                .SingleAsync(o =>
                    o.SeccionComidaId == e.SeccionPrincipalId
                    && o.EsPredeterminada
                );

            opcion.EsPredeterminada = false;

            await context.SaveChangesAsync();
        }

        await using var contextoConsulta = bd.CrearContexto();

        IComidaService service =
            new ComidaService(contextoConsulta);

        var resultado = await service.ObtenerComidaAsync(
            e.NutricionistaId,
            e.PacienteId,
            e.DietaId,
            e.ComidaId
        );

        Assert.True(resultado.Exitoso);
        Assert.NotNull(resultado.Datos);

        var totales = resultado.Datos!.Totales;

        Assert.False(totales.EsCompleto);

        Assert.Equal(1, totales.SeccionesSinOpcionPredeterminada);
        Assert.Equal(1, totales.CantidadItems);

        Assert.Equal<decimal?>(100m, totales.Calorias);
        Assert.Equal<decimal?>(10m, totales.Proteinas);
    }

    // ==========================================
    // DATOS NUTRICIONALES INCOMPLETOS
    // ==========================================

    [Fact]
    public async Task ObtenerComidaAsync_NutrienteNulo_NoPresentaTotalIncorrecto()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using (var context = bd.CrearContexto())
        {
            var alimento = await context.Alimentos.SingleAsync();

            alimento.Proteinas = null;

            await context.SaveChangesAsync();
        }

        await using var contextoConsulta = bd.CrearContexto();

        IComidaService service =
            new ComidaService(contextoConsulta);

        var resultado = await service.ObtenerComidaAsync(
            e.NutricionistaId,
            e.PacienteId,
            e.DietaId,
            e.ComidaId
        );

        Assert.True(resultado.Exitoso);
        Assert.NotNull(resultado.Datos);

        var totales = resultado.Datos!.Totales;

        Assert.False(totales.EsCompleto);

        Assert.Equal<decimal?>(300m, totales.Calorias);
        Assert.Null(totales.Proteinas);
        Assert.Equal<decimal?>(45m, totales.Carbohidratos);
        Assert.Equal<decimal?>(15m, totales.Grasas);

        Assert.Equal(2, totales.CantidadItems);
        Assert.Equal(0, totales.ItemsSinCalculo);
    }

    // ==========================================
    // AISLAMIENTO DEL LISTADO
    // ==========================================

    [Theory]
    [InlineData("NutricionistaAjeno")]
    [InlineData("PacienteIncorrecto")]
    [InlineData("DietaInexistente")]
    public async Task ObtenerComidasAsync_PertenenciaIncorrecta_RechazaConsulta(
        string escenario)
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        IComidaService service = new ComidaService(context);

        int nutricionistaId = e.NutricionistaId;
        int pacienteId = e.PacienteId;
        int dietaId = e.DietaId;

        switch (escenario)
        {
            case "NutricionistaAjeno":
                nutricionistaId = e.NutricionistaAjenoId;
                break;

            case "PacienteIncorrecto":
                pacienteId = e.OtroPacienteId;
                break;

            case "DietaInexistente":
                dietaId = int.MaxValue;
                break;

            default:
                throw new ArgumentException(nameof(escenario));
        }

        var resultado = await service.ObtenerComidasAsync(
            nutricionistaId,
            pacienteId,
            dietaId
        );

        VerificarNoEncontrado(
            resultado,
            "Dieta no encontrada."
        );
    }

    // ==========================================
    // AISLAMIENTO DE COMIDAS Y SECCIONES
    // ==========================================

    [Theory]
    [InlineData("Detalle", "NutricionistaAjeno")]
    [InlineData("Detalle", "PacienteIncorrecto")]
    [InlineData("Detalle", "DietaIncorrecta")]
    [InlineData("Detalle", "ComidaInexistente")]
    [InlineData("Secciones", "NutricionistaAjeno")]
    [InlineData("Secciones", "PacienteIncorrecto")]
    [InlineData("Secciones", "DietaIncorrecta")]
    [InlineData("Secciones", "ComidaInexistente")]
    public async Task Consultas_PertenenciaIncorrecta_NoDevuelvenDatos(
        string operacion,
        string escenario)
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        IComidaService service = new ComidaService(context);

        int nutricionistaId = e.NutricionistaId;
        int pacienteId = e.PacienteId;
        int dietaId = e.DietaId;
        int comidaId = e.ComidaId;

        switch (escenario)
        {
            case "NutricionistaAjeno":
                nutricionistaId = e.NutricionistaAjenoId;
                break;

            case "PacienteIncorrecto":
                pacienteId = e.OtroPacienteId;
                break;

            case "DietaIncorrecta":
                dietaId = e.DietaVaciaId;
                break;

            case "ComidaInexistente":
                comidaId = int.MaxValue;
                break;

            default:
                throw new ArgumentException(nameof(escenario));
        }

        switch (operacion)
        {
            case "Detalle":
                VerificarNoEncontrado(
                    await service.ObtenerComidaAsync(
                        nutricionistaId,
                        pacienteId,
                        dietaId,
                        comidaId
                    ),
                    "Comida no encontrada."
                );
                break;

            case "Secciones":
                VerificarNoEncontrado(
                    await service.ObtenerSeccionesAsync(
                        nutricionistaId,
                        pacienteId,
                        dietaId,
                        comidaId
                    ),
                    "Comida no encontrada."
                );
                break;

            default:
                throw new ArgumentException(nameof(operacion));
        }
    }

    // ==========================================
    // MODIFICACIONES NO AUTORIZADAS
    // ==========================================

    [Theory]
    [InlineData("CrearComida", true)]
    [InlineData("CrearComida", false)]
    [InlineData("EditarComida", true)]
    [InlineData("EditarComida", false)]
    [InlineData("EliminarComida", true)]
    [InlineData("EliminarComida", false)]
    [InlineData("CrearSeccion", true)]
    [InlineData("CrearSeccion", false)]
    [InlineData("EditarSeccion", true)]
    [InlineData("EditarSeccion", false)]
    [InlineData("EliminarSeccion", true)]
    [InlineData("EliminarSeccion", false)]
    [InlineData("ActualizarObjetivos", true)]
    [InlineData("ActualizarObjetivos", false)]
    public async Task Modificaciones_PacienteNoAutorizado_RechazaOperacion(
        string operacion,
        bool nutricionistaAjeno)
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        IComidaService service = new ComidaService(context);

        int nutricionistaId = nutricionistaAjeno
            ? e.NutricionistaAjenoId
            : e.NutricionistaId;

        int pacienteId = nutricionistaAjeno
            ? e.PacienteId
            : int.MaxValue;

        switch (operacion)
        {
            case "CrearComida":
                VerificarNoEncontrado(
                    await service.CrearComidaAsync(
                        nutricionistaId,
                        pacienteId,
                        e.DietaId,
                        new CrearComidaDto
                        {
                            Nombre = "Nueva comida",
                            Tipo = TipoComida.Cena,
                            Orden = 3
                        }
                    ),
                    "Dieta no encontrada."
                );
                break;

            case "EditarComida":
                VerificarNoEncontrado(
                    await service.EditarComidaAsync(
                        nutricionistaId,
                        pacienteId,
                        e.DietaId,
                        e.ComidaId,
                        new EditarComidaDto
                        {
                            Nombre = "Comida modificada",
                            Tipo = TipoComida.Cena,
                            Orden = 3
                        }
                    ),
                    "Comida no encontrada."
                );
                break;

            case "EliminarComida":
                {
                    var resultado = await service.EliminarComidaAsync(
                        nutricionistaId,
                        pacienteId,
                        e.DietaId,
                        e.ComidaId
                    );

                    VerificarError(
                        resultado,
                        "Comida no encontrada."
                    );

                    Assert.False(resultado.Datos);

                    break;
                }

            case "CrearSeccion":
                VerificarNoEncontrado(
                    await service.CrearSeccionAsync(
                        nutricionistaId,
                        pacienteId,
                        e.DietaId,
                        e.ComidaId,
                        new CrearSeccionComidaDto
                        {
                            Nombre = "Nueva seccion",
                            Tipo = TipoSeccionComida.General,
                            Orden = 3
                        }
                    ),
                    "Comida no encontrada."
                );
                break;

            case "EditarSeccion":
                VerificarNoEncontrado(
                    await service.EditarSeccionAsync(
                        nutricionistaId,
                        pacienteId,
                        e.DietaId,
                        e.ComidaId,
                        e.SeccionPrincipalId,
                        new EditarSeccionComidaDto
                        {
                            Nombre = "Seccion modificada",
                            Tipo = TipoSeccionComida.General,
                            Orden = 3
                        }
                    ),
                    "Sección no encontrada."
                );
                break;

            case "EliminarSeccion":
                {
                    var resultado = await service.EliminarSeccionAsync(
                        nutricionistaId,
                        pacienteId,
                        e.DietaId,
                        e.ComidaId,
                        e.SeccionPrincipalId
                    );

                    VerificarError(
                        resultado,
                        "Sección no encontrada."
                    );

                    Assert.False(resultado.Datos);

                    break;
                }

            case "ActualizarObjetivos":
                VerificarNoEncontrado(
                    await service.ActualizarObjetivosNutricionalesAsync(
                        nutricionistaId,
                        pacienteId,
                        e.DietaId,
                        e.ComidaId,
                        new ActualizarObjetivosNutricionalesDto
                        {
                            ObjetivoCalorias = 999m
                        }
                    ),
                    "Comida no encontrada."
                );
                break;

            default:
                throw new ArgumentException(nameof(operacion));
        }

        // Verificamos que no se hayan modificado los datos.

        await using var verificacion = bd.CrearContexto();

        Assert.Equal(
            3,
            await verificacion.Comidas.CountAsync()
        );

        Assert.Equal(
            2,
            await verificacion.SeccionesComidas.CountAsync()
        );

        var comidaOriginal = await verificacion.Comidas
            .SingleAsync(c => c.Id == e.ComidaId);

        Assert.Equal("Almuerzo", comidaOriginal.Nombre);
        Assert.Equal(TipoComida.Almuerzo, comidaOriginal.Tipo);
        Assert.Equal(2, comidaOriginal.Orden);

        Assert.Equal<decimal?>(
            350m,
            comidaOriginal.ObjetivoCalorias
        );

        var seccionOriginal = await verificacion.SeccionesComidas
            .SingleAsync(s => s.Id == e.SeccionPrincipalId);

        Assert.Equal("Proteinas", seccionOriginal.Nombre);
        Assert.Equal(TipoSeccionComida.Proteina, seccionOriginal.Tipo);
        Assert.Equal(2, seccionOriginal.Orden);

        Assert.Equal(
            3,
            await verificacion.ItemsOpcionesComidas.CountAsync()
        );
    }

    // ==========================================
    // METODOS AUXILIARES
    // ==========================================

    private static void VerificarError<T>(
        ResultadoDieta<T> resultado,
        string mensaje)
    {
        Assert.False(resultado.Exitoso);
        Assert.Equal(TipoErrorDieta.NoEncontrado, resultado.TipoError);
        Assert.Equal(mensaje, resultado.Error);
    }

    private static void VerificarNoEncontrado<T>(
        ResultadoDieta<T> resultado,
        string mensaje)
        where T : class
    {
        VerificarError(resultado, mensaje);

        Assert.Null(resultado.Datos);
    }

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
            Nutricionista = nutricionista,
            UserName = "paciente.a@test.local",
            NormalizedUserName = "PACIENTE.A@TEST.LOCAL"
        };

        var otroPaciente = new Paciente
        {
            Nombre = "Paciente B",
            Apellido = "Prueba",
            Nutricionista = nutricionista,
            UserName = "paciente.b@test.local",
            NormalizedUserName = "PACIENTE.B@TEST.LOCAL"
        };

        var dieta = new Dieta
        {
            Nombre = "Dieta principal",
            Paciente = paciente,
            Version = 1,
            Estado = EstadoDieta.Borrador,
            FechaInicio = new DateOnly(2026, 12, 1)
        };

        var dietaVacia = new Dieta
        {
            Nombre = "Dieta vacia",
            Paciente = paciente,
            Version = 2,
            Estado = EstadoDieta.Borrador,
            FechaInicio = new DateOnly(2026, 12, 1)
        };

        var categoria = new CategoriaAlimento
        {
            Nombre = "Categoria de prueba",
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

        var desayuno = new Comida
        {
            Dieta = dieta,
            Nombre = "Desayuno",
            Tipo = TipoComida.Desayuno,
            Orden = 1
        };

        var merienda = new Comida
        {
            Dieta = dieta,
            Nombre = "Merienda",
            Tipo = TipoComida.Merienda,
            Orden = 1
        };

        var almuerzo = new Comida
        {
            Dieta = dieta,
            Nombre = "Almuerzo",
            Tipo = TipoComida.Almuerzo,
            Orden = 2,
            Observaciones = "Observaciones de prueba",

            ObjetivoCalorias = 350m,
            ObjetivoProteinas = 35m,
            ObjetivoCarbohidratos = 50m,
            ObjetivoGrasas = 20m
        };

        var seccionPrincipal = new SeccionComida
        {
            Comida = almuerzo,
            Nombre = "Proteinas",
            Tipo = TipoSeccionComida.Proteina,
            Orden = 2,
            Observaciones = "Observaciones de seccion"
        };

        var seccionSecundaria = new SeccionComida
        {
            Comida = almuerzo,
            Nombre = "Seccion secundaria",
            Tipo = TipoSeccionComida.General,
            Orden = 1
        };

        var opcionPrincipal = new OpcionSeccionComida
        {
            SeccionComida = seccionPrincipal,
            Nombre = "Opcion principal",
            EsPredeterminada = true,
            Orden = 1
        };

        var opcionAlternativa = new OpcionSeccionComida
        {
            SeccionComida = seccionPrincipal,
            Nombre = "Opcion alternativa",
            EsPredeterminada = false,
            Orden = 2
        };

        var opcionSecundaria = new OpcionSeccionComida
        {
            SeccionComida = seccionSecundaria,
            Nombre = "Opcion secundaria",
            EsPredeterminada = true,
            Orden = 1
        };

        var itemPrincipal = CrearItem(
            opcionPrincipal,
            alimento,
            100m
        );

        var itemAlternativo = CrearItem(
            opcionAlternativa,
            alimento,
            150m
        );

        var itemSecundario = CrearItem(
            opcionSecundaria,
            alimento,
            50m
        );

        context.AddRange(
            nutricionista,
            nutricionistaAjeno,
            paciente,
            otroPaciente,
            dieta,
            dietaVacia,
            categoria,
            alimento,
            almuerzo,
            desayuno,
            merienda,
            seccionPrincipal,
            seccionSecundaria,
            opcionPrincipal,
            opcionAlternativa,
            opcionSecundaria,
            itemPrincipal,
            itemAlternativo,
            itemSecundario
        );

        await context.SaveChangesAsync();

        return new EscenarioPrueba(
            nutricionista.Id,
            nutricionistaAjeno.Id,
            paciente.Id,
            otroPaciente.Id,
            dieta.Id,
            dietaVacia.Id,
            almuerzo.Id,
            desayuno.Id,
            merienda.Id,
            seccionPrincipal.Id,
            seccionSecundaria.Id
        );
    }

    private static ItemOpcionComida CrearItem(
        OpcionSeccionComida opcion,
        Alimento alimento,
        decimal cantidad)
    {
        return new ItemOpcionComida
        {
            OpcionSeccionComida = opcion,
            Alimento = alimento,
            Cantidad = cantidad,
            UnidadMedida = UnidadMedida.Gramos,
            Orden = 1
        };
    }

    private sealed record EscenarioPrueba(
        int NutricionistaId,
        int NutricionistaAjenoId,
        int PacienteId,
        int OtroPacienteId,
        int DietaId,
        int DietaVaciaId,
        int ComidaId,
        int DesayunoId,
        int MeriendaId,
        int SeccionPrincipalId,
        int SeccionSecundariaId
    );
}