using Microsoft.EntityFrameworkCore;
using NutriApi.DTOs.Dietas;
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
public class OpcionComidaServiceTests
{
    // ==========================================
    // LISTADO DE OPCIONES
    // ==========================================

    [Fact]
    public void ProyectarOpciones_NpgsqlCuentaAlternativasActivasSinCargarElDetalle()
    {
        var opciones = new DbContextOptionsBuilder<NutriAppDbContext>()
            .UseNpgsql("Host=localhost;Database=prueba")
            .Options;
        using var contexto = new NutriAppDbContext(opciones);
        var sql = OpcionComidaService.ProyectarOpciones(
            contexto.OpcionesSeccionesComidas.Where(o => o.SeccionComidaId == 1)
        ).ToQueryString();

        Assert.Contains("count(*)", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("\"Activa\"", sql);
        Assert.DoesNotContain("GrupoEquivalenciaId", sql);
    }

    [Fact]
    public async Task ObtenerOpcionesAsync_SeccionValida_OrdenaOpciones()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        IOpcionComidaService service = new OpcionComidaService(context);

        var resultado = await service.ObtenerOpcionesAsync(
            e.NutricionistaId,
            e.PacienteId,
            e.DietaId,
            e.ComidaId,
            e.SeccionId
        );

        Assert.True(resultado.Exitoso);
        Assert.Equal(TipoErrorDieta.Ninguno, resultado.TipoError);
        Assert.NotNull(resultado.Datos);

        var opciones = resultado.Datos!;

        Assert.Equal(2, opciones.Count);

        Assert.Equal(
            new[] { e.OpcionPrincipalId, e.OpcionAlternativaId },
            opciones.Select(o => o.Id).ToArray()
        );

        Assert.True(opciones[0].EsPredeterminada);
        Assert.False(opciones[1].EsPredeterminada);

        Assert.Equal<decimal?>(300m, opciones[0].Totales.Calorias);
        Assert.Equal<decimal?>(400m, opciones[1].Totales.Calorias);

        Assert.Equal(2, opciones[0].Items.Count);
        Assert.Equal(new[] { 1, 0 }, opciones[0].Items.Select(i => i.CantidadAlternativas));
        Assert.Single(opciones[1].Items);

        Assert.All(opciones, opcion =>
            Assert.True(opcion.Totales.EsCompleto)
        );
    }

    // ==========================================
    // DETALLE DE OPCION
    // ==========================================

    [Fact]
    public async Task ObtenerOpcionAsync_OpcionValida_RetornaItemsYTotales()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        IOpcionComidaService service = new OpcionComidaService(context);

        var resultado = await service.ObtenerOpcionAsync(
            e.NutricionistaId,
            e.PacienteId,
            e.DietaId,
            e.ComidaId,
            e.SeccionId,
            e.OpcionPrincipalId
        );

        Assert.True(resultado.Exitoso);
        Assert.NotNull(resultado.Datos);

        var opcion = resultado.Datos!;

        Assert.Equal(e.OpcionPrincipalId, opcion.Id);
        Assert.Equal(e.SeccionId, opcion.SeccionComidaId);

        Assert.Equal("Opcion principal", opcion.Nombre);
        Assert.Equal("Observaciones de prueba", opcion.Observaciones);

        Assert.True(opcion.EsPredeterminada);
        Assert.Equal(1, opcion.Orden);

        Assert.Equal<decimal?>(300m, opcion.Totales.Calorias);
        Assert.Equal<decimal?>(30m, opcion.Totales.Proteinas);
        Assert.Equal<decimal?>(45m, opcion.Totales.Carbohidratos);
        Assert.Equal<decimal?>(15m, opcion.Totales.Grasas);

        Assert.Equal(2, opcion.Totales.CantidadItems);
        Assert.Equal(0, opcion.Totales.ItemsSinCalculo);
        Assert.True(opcion.Totales.EsCompleto);

        Assert.Equal(
            new[] { e.ItemPrincipalId, e.ItemSecundarioId },
            opcion.Items.Select(i => i.Id).ToArray()
        );

        var item = opcion.Items.First();

        Assert.Equal(e.AlimentoId, item.AlimentoId);
        Assert.Equal("Alimento A", item.Alimento);
        Assert.Equal(100m, item.Cantidad);
        Assert.Equal("Gramos", item.UnidadMedida);
        Assert.Equal("Indicaciones de prueba", item.Indicaciones);
        Assert.Equal(1, item.Orden);

        Assert.Equal(1, item.CantidadAlternativas);

        Assert.NotNull(item.Nutricion);

        Assert.Equal<decimal?>(200m, item.Nutricion!.Calorias);
        Assert.Equal<decimal?>(20m, item.Nutricion.Proteinas);
        Assert.Equal<decimal?>(30m, item.Nutricion.Carbohidratos);
        Assert.Equal<decimal?>(10m, item.Nutricion.Grasas);

        var secundario = opcion.Items.Last();

        Assert.Equal(50m, secundario.Cantidad);
        Assert.Equal(0, secundario.CantidadAlternativas);

        Assert.NotNull(secundario.Nutricion);

        Assert.Equal<decimal?>(
            100m,
            secundario.Nutricion!.Calorias
        );
    }

    // ==========================================
    // SECCION SIN OPCIONES
    // ==========================================

    [Fact]
    public async Task ObtenerOpcionesAsync_SeccionVacia_RetornaListaVacia()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        IOpcionComidaService service = new OpcionComidaService(context);

        var resultado = await service.ObtenerOpcionesAsync(
            e.NutricionistaId,
            e.PacienteId,
            e.DietaId,
            e.ComidaId,
            e.SeccionVaciaId
        );

        Assert.True(resultado.Exitoso);
        Assert.NotNull(resultado.Datos);
        Assert.Empty(resultado.Datos!);
    }

    // ==========================================
    // UNIDADES INCOMPATIBLES
    // ==========================================

    [Fact]
    public async Task ObtenerOpcionAsync_UnidadIncompatible_NoCalculaNutricion()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using (var context = bd.CrearContexto())
        {
            var item = await context.ItemsOpcionesComidas
                .SingleAsync(i => i.Id == e.ItemPrincipalId);

            item.UnidadMedida = UnidadMedida.Mililitros;

            await context.SaveChangesAsync();
        }

        await using var consulta = bd.CrearContexto();

        IOpcionComidaService service = new OpcionComidaService(consulta);

        var resultado = await service.ObtenerOpcionAsync(
            e.NutricionistaId,
            e.PacienteId,
            e.DietaId,
            e.ComidaId,
            e.SeccionId,
            e.OpcionPrincipalId
        );

        Assert.True(resultado.Exitoso);
        Assert.NotNull(resultado.Datos);

        var opcion = resultado.Datos!;

        var itemInvalido = Assert.Single(
            opcion.Items.Where(i => i.Id == e.ItemPrincipalId)
        );

        Assert.Null(itemInvalido.Nutricion);

        Assert.Null(opcion.Totales.Calorias);
        Assert.Null(opcion.Totales.Proteinas);
        Assert.Null(opcion.Totales.Carbohidratos);
        Assert.Null(opcion.Totales.Grasas);

        Assert.Equal(2, opcion.Totales.CantidadItems);
        Assert.Equal(1, opcion.Totales.ItemsSinCalculo);
        Assert.False(opcion.Totales.EsCompleto);
    }

    // ==========================================
    // NUTRIENTES DESCONOCIDOS
    // ==========================================

    [Fact]
    public async Task ObtenerOpcionAsync_NutrienteNulo_ConservaDatosConocidos()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using (var context = bd.CrearContexto())
        {
            var alimento = await context.Alimentos
                .SingleAsync(a => a.Id == e.AlimentoId);

            alimento.Proteinas = null;

            await context.SaveChangesAsync();
        }

        await using var consulta = bd.CrearContexto();

        IOpcionComidaService service = new OpcionComidaService(consulta);

        var resultado = await service.ObtenerOpcionAsync(
            e.NutricionistaId,
            e.PacienteId,
            e.DietaId,
            e.ComidaId,
            e.SeccionId,
            e.OpcionPrincipalId
        );

        Assert.True(resultado.Exitoso);
        Assert.NotNull(resultado.Datos);

        var opcion = resultado.Datos!;

        Assert.Equal<decimal?>(300m, opcion.Totales.Calorias);
        Assert.Null(opcion.Totales.Proteinas);
        Assert.Equal<decimal?>(45m, opcion.Totales.Carbohidratos);
        Assert.Equal<decimal?>(15m, opcion.Totales.Grasas);

        Assert.Equal(0, opcion.Totales.ItemsSinCalculo);
        Assert.False(opcion.Totales.EsCompleto);

        var item = opcion.Items.First();

        Assert.NotNull(item.Nutricion);
        Assert.Null(item.Nutricion!.Proteinas);
        Assert.Equal<decimal?>(200m, item.Nutricion.Calorias);
    }

    // ==========================================
    // AISLAMIENTO DE CONSULTAS
    // ==========================================

    [Theory]
    [InlineData("Listado", "NutricionistaAjeno")]
    [InlineData("Listado", "PacienteIncorrecto")]
    [InlineData("Listado", "DietaIncorrecta")]
    [InlineData("Listado", "ComidaIncorrecta")]
    [InlineData("Listado", "SeccionInexistente")]

    [InlineData("Detalle", "NutricionistaAjeno")]
    [InlineData("Detalle", "PacienteIncorrecto")]
    [InlineData("Detalle", "DietaIncorrecta")]
    [InlineData("Detalle", "ComidaIncorrecta")]
    [InlineData("Detalle", "SeccionIncorrecta")]
    [InlineData("Detalle", "OpcionInexistente")]
    public async Task Consultas_PertenenciaIncorrecta_NoDevuelvenDatos(
        string operacion,
        string escenario)
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        IOpcionComidaService service = new OpcionComidaService(context);

        int nutricionistaId = e.NutricionistaId;
        int pacienteId = e.PacienteId;
        int dietaId = e.DietaId;
        int comidaId = e.ComidaId;
        int seccionId = e.SeccionId;
        int opcionId = e.OpcionPrincipalId;

        switch (escenario)
        {
            case "NutricionistaAjeno":
                nutricionistaId = e.NutricionistaAjenoId;
                break;

            case "PacienteIncorrecto":
                pacienteId = e.OtroPacienteId;
                break;

            case "DietaIncorrecta":
                dietaId = e.OtraDietaId;
                break;

            case "ComidaIncorrecta":
                comidaId = e.OtraComidaId;
                break;

            case "SeccionInexistente":
                seccionId = int.MaxValue;
                break;

            case "SeccionIncorrecta":
                seccionId = e.SeccionVaciaId;
                break;

            case "OpcionInexistente":
                opcionId = int.MaxValue;
                break;

            default:
                throw new ArgumentException(nameof(escenario));
        }

        if (operacion == "Listado")
        {
            var resultado = await service.ObtenerOpcionesAsync(
                nutricionistaId,
                pacienteId,
                dietaId,
                comidaId,
                seccionId
            );

            VerificarNoEncontrado(
                resultado,
                "Sección no encontrada."
            );
        }
        else
        {
            var resultado = await service.ObtenerOpcionAsync(
                nutricionistaId,
                pacienteId,
                dietaId,
                comidaId,
                seccionId,
                opcionId
            );

            VerificarNoEncontrado(
                resultado,
                "Opción no encontrada."
            );
        }
    }

    // ==========================================
    // MODIFICACIONES NO AUTORIZADAS
    // ==========================================

    [Theory]
    [InlineData("CrearOpcion", true)]
    [InlineData("CrearOpcion", false)]
    [InlineData("EditarOpcion", true)]
    [InlineData("EditarOpcion", false)]
    [InlineData("EliminarOpcion", true)]
    [InlineData("EliminarOpcion", false)]
    [InlineData("CrearItem", true)]
    [InlineData("CrearItem", false)]
    [InlineData("EditarItem", true)]
    [InlineData("EditarItem", false)]
    [InlineData("EliminarItem", true)]
    [InlineData("EliminarItem", false)]
    public async Task Modificaciones_PacienteNoAutorizado_RechazaOperacion(
        string operacion,
        bool nutricionistaAjeno)
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        IOpcionComidaService service = new OpcionComidaService(context);

        int n = nutricionistaAjeno
            ? e.NutricionistaAjenoId
            : e.NutricionistaId;

        int p = nutricionistaAjeno
            ? e.PacienteId
            : int.MaxValue;

        int d = e.DietaId;
        int c = e.ComidaId;
        int s = e.SeccionId;
        int o = e.OpcionPrincipalId;
        int i = e.ItemPrincipalId;

        switch (operacion)
        {
            case "CrearOpcion":
                VerificarNoEncontrado(
                    await service.CrearOpcionAsync(
                        n, p, d, c, s,
                        new CrearOpcionSeccionComidaDto
                        {
                            Nombre = "Nueva opcion",
                            Orden = 3,
                            EsPredeterminada = true
                        }
                    ),
                    "Sección no encontrada."
                );
                break;

            case "EditarOpcion":
                VerificarNoEncontrado(
                    await service.EditarOpcionAsync(
                        n, p, d, c, s, o,
                        new EditarOpcionSeccionComidaDto
                        {
                            Nombre = "Opcion modificada",
                            Orden = 5,
                            EsPredeterminada = false
                        }
                    ),
                    "Opción no encontrada."
                );
                break;

            case "EliminarOpcion":
                VerificarEliminacionRechazada(
                    await service.EliminarOpcionAsync(
                        n, p, d, c, s, o
                    ),
                    "Opción no encontrada."
                );
                break;

            case "CrearItem":
                VerificarNoEncontrado(
                    await service.CrearItemAsync(
                        n, p, d, c, s, o,
                        new CrearItemOpcionComidaDto
                        {
                            AlimentoId = e.AlimentoId,
                            Cantidad = 300m,
                            UnidadMedida = UnidadMedida.Gramos,
                            Orden = 3
                        }
                    ),
                    "Opción no encontrada."
                );
                break;

            case "EditarItem":
                VerificarNoEncontrado(
                    await service.EditarItemAsync(
                        n, p, d, c, s, o, i,
                        new EditarItemOpcionComidaDto
                        {
                            AlimentoId = e.AlimentoId,
                            Cantidad = 999m,
                            UnidadMedida = UnidadMedida.Gramos,
                            Orden = 5
                        }
                    ),
                    "Ítem no encontrado."
                );
                break;

            case "EliminarItem":
                VerificarEliminacionRechazada(
                    await service.EliminarItemAsync(
                        n, p, d, c, s, o, i
                    ),
                    "Ítem no encontrado."
                );
                break;

            default:
                throw new ArgumentException(nameof(operacion));
        }

        // Comprobamos que los datos no hayan cambiado.

        await using var verificacion = bd.CrearContexto();

        Assert.Equal(
            2,
            await verificacion.OpcionesSeccionesComidas.CountAsync()
        );

        Assert.Equal(
            3,
            await verificacion.ItemsOpcionesComidas.CountAsync()
        );

        Assert.Equal(
            2,
            await verificacion.AlternativasItemsComidas.CountAsync()
        );

        var opcionOriginal = await verificacion.OpcionesSeccionesComidas
            .SingleAsync(x => x.Id == e.OpcionPrincipalId);

        Assert.Equal("Opcion principal", opcionOriginal.Nombre);
        Assert.True(opcionOriginal.EsPredeterminada);
        Assert.Equal(1, opcionOriginal.Orden);

        var opcionAlternativa = await verificacion.OpcionesSeccionesComidas
            .SingleAsync(x => x.Id == e.OpcionAlternativaId);

        Assert.False(opcionAlternativa.EsPredeterminada);

        var itemOriginal = await verificacion.ItemsOpcionesComidas
            .SingleAsync(x => x.Id == e.ItemPrincipalId);

        Assert.Equal(e.AlimentoId, itemOriginal.AlimentoId);
        Assert.Equal(100m, itemOriginal.Cantidad);
        Assert.Equal(UnidadMedida.Gramos, itemOriginal.UnidadMedida);
        Assert.Equal(1, itemOriginal.Orden);
    }

    // ==========================================
    // ASERCIONES AUXILIARES
    // ==========================================

    private static void VerificarNoEncontrado<T>(
        ResultadoDieta<T> resultado,
        string mensaje)
        where T : class
    {
        Assert.False(resultado.Exitoso);
        Assert.Equal(TipoErrorDieta.NoEncontrado, resultado.TipoError);
        Assert.Equal(mensaje, resultado.Error);
        Assert.Null(resultado.Datos);
    }

    private static void VerificarEliminacionRechazada(
        ResultadoDieta<bool> resultado,
        string mensaje)
    {
        Assert.False(resultado.Exitoso);
        Assert.Equal(TipoErrorDieta.NoEncontrado, resultado.TipoError);
        Assert.Equal(mensaje, resultado.Error);
        Assert.False(resultado.Datos);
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

        var otraDieta = new Dieta
        {
            Nombre = "Otra dieta",
            Paciente = paciente,
            Version = 2,
            Estado = EstadoDieta.Borrador,
            FechaInicio = new DateOnly(2026, 12, 1)
        };

        var comida = new Comida
        {
            Dieta = dieta,
            Nombre = "Almuerzo",
            Tipo = TipoComida.Almuerzo,
            Orden = 1
        };

        var otraComida = new Comida
        {
            Dieta = dieta,
            Nombre = "Cena",
            Tipo = TipoComida.Cena,
            Orden = 2
        };

        var seccion = new SeccionComida
        {
            Comida = comida,
            Nombre = "Proteinas",
            Tipo = TipoSeccionComida.Proteina,
            Orden = 1
        };

        var seccionVacia = new SeccionComida
        {
            Comida = comida,
            Nombre = "Seccion vacia",
            Tipo = TipoSeccionComida.General,
            Orden = 2
        };

        var opcionPrincipal = new OpcionSeccionComida
        {
            SeccionComida = seccion,
            Nombre = "Opcion principal",
            Observaciones = "Observaciones de prueba",
            EsPredeterminada = true,
            Orden = 1
        };

        var opcionAlternativa = new OpcionSeccionComida
        {
            SeccionComida = seccion,
            Nombre = "Opcion alternativa",
            EsPredeterminada = false,
            Orden = 2
        };

        var categoria = new CategoriaAlimento
        {
            Nombre = "Proteinas",
            Nutricionista = nutricionista
        };

        var alimentoA = CrearAlimento(
            nutricionista,
            categoria,
            "Alimento A"
        );

        var alimentoB = CrearAlimento(
            nutricionista,
            categoria,
            "Alimento B"
        );

        var alimentoC = CrearAlimento(
            nutricionista,
            categoria,
            "Alimento C"
        );

        var grupo = new GrupoEquivalencia
        {
            Nombre = "Grupo de prueba",
            Nutricionista = nutricionista,
            Criterio = CriterioEquivalencia.Proteinas,
            Activo = true
        };

        var equivalencias = new[]
        {
            new EquivalenciaAlimento
            {
                GrupoEquivalencia = grupo,
                Alimento = alimentoA,
                Activa = true
            },

            new EquivalenciaAlimento
            {
                GrupoEquivalencia = grupo,
                Alimento = alimentoB,
                Activa = true
            },

            new EquivalenciaAlimento
            {
                GrupoEquivalencia = grupo,
                Alimento = alimentoC,
                Activa = true
            }
        };

        var itemPrincipal = new ItemOpcionComida
        {
            OpcionSeccionComida = opcionPrincipal,
            Alimento = alimentoA,
            Cantidad = 100m,
            UnidadMedida = UnidadMedida.Gramos,
            Indicaciones = "Indicaciones de prueba",
            Orden = 1
        };

        var itemSecundario = new ItemOpcionComida
        {
            OpcionSeccionComida = opcionPrincipal,
            Alimento = alimentoB,
            Cantidad = 50m,
            UnidadMedida = UnidadMedida.Gramos,
            Orden = 2
        };

        var itemAlternativo = new ItemOpcionComida
        {
            OpcionSeccionComida = opcionAlternativa,
            Alimento = alimentoA,
            Cantidad = 200m,
            UnidadMedida = UnidadMedida.Gramos,
            Orden = 1
        };

        var alternativaActiva = new AlternativaItemComida
        {
            ItemOpcionComida = itemPrincipal,
            Alimento = alimentoB,
            GrupoEquivalencia = grupo,
            Activa = true
        };

        var alternativaInactiva = new AlternativaItemComida
        {
            ItemOpcionComida = itemPrincipal,
            Alimento = alimentoC,
            GrupoEquivalencia = grupo,
            Activa = false
        };

        context.AddRange(
            nutricionista,
            nutricionistaAjeno,
            paciente,
            otroPaciente,
            dieta,
            otraDieta,
            comida,
            otraComida,
            seccion,
            seccionVacia,
            opcionAlternativa,
            opcionPrincipal,
            categoria,
            alimentoA,
            alimentoB,
            alimentoC,
            grupo,
            itemSecundario,
            itemPrincipal,
            itemAlternativo,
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
            otraDieta.Id,
            comida.Id,
            otraComida.Id,
            seccion.Id,
            seccionVacia.Id,
            opcionPrincipal.Id,
            opcionAlternativa.Id,
            itemPrincipal.Id,
            itemSecundario.Id,
            alimentoA.Id
        );
    }

    private static Alimento CrearAlimento(
        Nutricionista nutricionista,
        CategoriaAlimento categoria,
        string nombre)
    {
        return new Alimento
        {
            Nutricionista = nutricionista,
            Categoria = categoria,
            Nombre = nombre,

            CantidadBase = 100m,
            UnidadBase = UnidadMedida.Gramos,

            Calorias = 200m,
            Proteinas = 20m,
            Carbohidratos = 30m,
            Grasas = 10m,

            Activo = true
        };
    }

    private sealed record EscenarioPrueba(
        int NutricionistaId,
        int NutricionistaAjenoId,
        int PacienteId,
        int OtroPacienteId,
        int DietaId,
        int OtraDietaId,
        int ComidaId,
        int OtraComidaId,
        int SeccionId,
        int SeccionVaciaId,
        int OpcionPrincipalId,
        int OpcionAlternativaId,
        int ItemPrincipalId,
        int ItemSecundarioId,
        int AlimentoId
    );
}