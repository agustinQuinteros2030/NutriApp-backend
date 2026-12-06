using Microsoft.EntityFrameworkCore;
using NutriApi.DTOs.Dietas;
using NutriApi.Services.Dietas;
using NutriApi.Tests.Infraestructura;
using NutriApp.Enums;
using NutriApp.Models.Dietas;
using NutriApp.Models.Usuarios;
using Xunit;

namespace NutriApi.Tests.Integracion.Dietas;

[Trait("Categoria", "Integracion")]
public class ComplementoDietaServiceTests
{
    // ==========================================
    // HIDRATACION
    // ==========================================

    [Fact]
    public async Task ObtenerHidratacionAsync_DietaValida_RetornaDatos()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        IComplementoDietaService service =
            new ComplementoDietaService(context);

        var resultado = await service.ObtenerHidratacionAsync(
            e.NutricionistaId,
            e.PacienteId,
            e.DietaId
        );

        Assert.True(resultado.Exitoso);
        Assert.Equal(TipoErrorDieta.Ninguno, resultado.TipoError);
        Assert.NotNull(resultado.Datos);

        var hidratacion = resultado.Datos!;

        Assert.Equal(e.HidratacionId, hidratacion.Id);
        Assert.Equal(e.DietaId, hidratacion.DietaId);

        Assert.Equal<int?>(2500, hidratacion.MililitrosDiarios);
        Assert.Equal<int?>(10, hidratacion.VasosDiarios);

        Assert.Equal(
            "Observaciones de hidratacion",
            hidratacion.Observaciones
        );
    }

    [Fact]
    public async Task ObtenerHidratacionAsync_ValoresOpcionales_ConservaNulos()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        IComplementoDietaService service =
            new ComplementoDietaService(context);

        var resultado = await service.ObtenerHidratacionAsync(
            e.NutricionistaId,
            e.PacienteId,
            e.DietaArchivadaId
        );

        Assert.True(resultado.Exitoso);
        Assert.NotNull(resultado.Datos);

        Assert.Equal(
            e.DietaArchivadaId,
            resultado.Datos!.DietaId
        );

        Assert.Null(resultado.Datos.MililitrosDiarios);
        Assert.Null(resultado.Datos.VasosDiarios);

        Assert.Equal(
            "Hidratacion sin cantidad definida",
            resultado.Datos.Observaciones
        );
    }

    // ==========================================
    // SUPLEMENTACION
    // ==========================================

    [Fact]
    public async Task ObtenerSuplementacionAsync_DietaValida_OrdenaItems()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        IComplementoDietaService service =
            new ComplementoDietaService(context);

        var resultado = await service.ObtenerSuplementacionAsync(
            e.NutricionistaId,
            e.PacienteId,
            e.DietaId
        );

        Assert.True(resultado.Exitoso);
        Assert.Equal(TipoErrorDieta.Ninguno, resultado.TipoError);
        Assert.NotNull(resultado.Datos);

        var suplementacion = resultado.Datos!;

        Assert.Equal(e.SuplementacionId, suplementacion.Id);
        Assert.Equal(e.DietaId, suplementacion.DietaId);

        Assert.Equal(
            "Observaciones generales de prueba",
            suplementacion.ObservacionesGenerales
        );

        Assert.Equal(3, suplementacion.Items.Count);

        Assert.Equal(
            new[] { 1, 1, 2 },
            suplementacion.Items.Select(i => i.Orden).ToArray()
        );

        Assert.Equal(
            new[]
            {
                Math.Min(e.ItemPrincipalId, e.ItemOpcionalId),
                Math.Max(e.ItemPrincipalId, e.ItemOpcionalId),
                e.ItemSecundarioId
            },
            suplementacion.Items.Select(i => i.Id).ToArray()
        );

        var principal = Assert.Single(
            suplementacion.Items.Where(i =>
                i.Id == e.ItemPrincipalId
            )
        );

        Assert.Equal(
            e.SuplementacionId,
            principal.SuplementacionDietaId
        );

        Assert.Equal("Suplemento A", principal.Nombre);
        Assert.Equal<decimal?>(5m, principal.Cantidad);
        Assert.Equal("Gramos", principal.Unidad);
        Assert.Equal("Despues del almuerzo", principal.Momento);
        Assert.Equal("Indicaciones de prueba", principal.Indicaciones);

        var opcional = Assert.Single(
            suplementacion.Items.Where(i =>
                i.Id == e.ItemOpcionalId
            )
        );

        Assert.Equal("Suplemento opcional", opcional.Nombre);

        Assert.Null(opcional.Cantidad);
        Assert.Null(opcional.Unidad);
        Assert.Null(opcional.Momento);
        Assert.Null(opcional.Indicaciones);

        Assert.All(suplementacion.Items, item =>
            Assert.Equal(
                e.SuplementacionId,
                item.SuplementacionDietaId
            )
        );
    }

    [Fact]
    public async Task ObtenerSuplementacionAsync_SinItems_RetornaListaVacia()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        IComplementoDietaService service =
            new ComplementoDietaService(context);

        var resultado = await service.ObtenerSuplementacionAsync(
            e.NutricionistaId,
            e.PacienteId,
            e.DietaArchivadaId
        );

        Assert.True(resultado.Exitoso);
        Assert.NotNull(resultado.Datos);

        Assert.Equal(
            e.DietaArchivadaId,
            resultado.Datos!.DietaId
        );

        Assert.Null(resultado.Datos.ObservacionesGenerales);
        Assert.Empty(resultado.Datos.Items);
    }

    // ==========================================
    // COMPLEMENTOS SIN CONFIGURAR
    // ==========================================

    [Fact]
    public async Task Consultas_DietaSinComplementos_RetornanExitoConDatosNulos()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        IComplementoDietaService service =
            new ComplementoDietaService(context);

        var hidratacion = await service.ObtenerHidratacionAsync(
            e.NutricionistaId,
            e.PacienteId,
            e.DietaVaciaId
        );

        var suplementacion = await service.ObtenerSuplementacionAsync(
            e.NutricionistaId,
            e.PacienteId,
            e.DietaVaciaId
        );

        Assert.True(hidratacion.Exitoso);
        Assert.Equal(TipoErrorDieta.Ninguno, hidratacion.TipoError);
        Assert.Null(hidratacion.Datos);
        Assert.Null(hidratacion.Error);

        Assert.True(suplementacion.Exitoso);
        Assert.Equal(TipoErrorDieta.Ninguno, suplementacion.TipoError);
        Assert.Null(suplementacion.Datos);
        Assert.Null(suplementacion.Error);
    }

    // ==========================================
    // AISLAMIENTO DE CONSULTAS
    // ==========================================

    [Theory]
    [InlineData("Hidratacion", "NutricionistaAjeno")]
    [InlineData("Hidratacion", "PacienteIncorrecto")]
    [InlineData("Hidratacion", "DietaInexistente")]
    [InlineData("Suplementacion", "NutricionistaAjeno")]
    [InlineData("Suplementacion", "PacienteIncorrecto")]
    [InlineData("Suplementacion", "DietaInexistente")]
    public async Task Consultas_PertenenciaIncorrecta_NoDevuelvenDatos(
        string operacion,
        string escenario)
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        IComplementoDietaService service =
            new ComplementoDietaService(context);

        int n = e.NutricionistaId;
        int p = e.PacienteId;
        int d = e.DietaId;

        switch (escenario)
        {
            case "NutricionistaAjeno":
                n = e.NutricionistaAjenoId;
                break;

            case "PacienteIncorrecto":
                p = e.OtroPacienteId;
                break;

            case "DietaInexistente":
                d = int.MaxValue;
                break;

            default:
                throw new ArgumentException(nameof(escenario));
        }

        if (operacion == "Hidratacion")
        {
            var resultado =
                await service.ObtenerHidratacionAsync(n, p, d);

            VerificarNoEncontrado(resultado);

            Assert.Null(resultado.Datos);
        }
        else
        {
            var resultado =
                await service.ObtenerSuplementacionAsync(n, p, d);

            VerificarNoEncontrado(resultado);

            Assert.Null(resultado.Datos);
        }
    }

    // ==========================================
    // MODIFICACIONES NO AUTORIZADAS
    // ==========================================

    [Theory]
    [InlineData("GuardarHidratacion", true)]
    [InlineData("GuardarHidratacion", false)]
    [InlineData("GuardarSuplementacion", true)]
    [InlineData("GuardarSuplementacion", false)]
    [InlineData("AgregarItem", true)]
    [InlineData("AgregarItem", false)]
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

        IComplementoDietaService service =
            new ComplementoDietaService(context);

        int n = nutricionistaAjeno
            ? e.NutricionistaAjenoId
            : e.NutricionistaId;

        int p = nutricionistaAjeno
            ? e.PacienteId
            : int.MaxValue;

        int d = e.DietaId;

        switch (operacion)
        {
            case "GuardarHidratacion":
                {
                    var resultado =
                        await service.GuardarHidratacionAsync(
                            n, p, d,
                            new GuardarHidratacionDietaDto
                            {
                                MililitrosDiarios = 4000,
                                VasosDiarios = 16,
                                Observaciones = "Modificacion no autorizada"
                            }
                        );

                    VerificarNoEncontrado(resultado);
                    Assert.Null(resultado.Datos);

                    break;
                }

            case "GuardarSuplementacion":
                {
                    var resultado =
                        await service.GuardarSuplementacionAsync(
                            n, p, d,
                            new GuardarSuplementacionDietaDto
                            {
                                ObservacionesGenerales =
                                    "Modificacion no autorizada"
                            }
                        );

                    VerificarNoEncontrado(resultado);
                    Assert.Null(resultado.Datos);

                    break;
                }

            case "AgregarItem":
                {
                    var resultado =
                        await service.AgregarItemSuplementacionAsync(
                            n, p, d,
                            new CrearItemSuplementacionDto
                            {
                                Nombre = "Nuevo suplemento",
                                Cantidad = 10m,
                                Unidad = "Gramos",
                                Orden = 3
                            }
                        );

                    VerificarNoEncontrado(resultado);
                    Assert.Null(resultado.Datos);

                    break;
                }

            case "EditarItem":
                {
                    var resultado =
                        await service.EditarItemSuplementacionAsync(
                            n, p, d,
                            e.ItemPrincipalId,
                            new EditarItemSuplementacionDto
                            {
                                Nombre = "Suplemento modificado",
                                Cantidad = 20m,
                                Unidad = "Gramos",
                                Orden = 5
                            }
                        );

                    VerificarNoEncontrado(resultado);
                    Assert.Null(resultado.Datos);

                    break;
                }

            case "EliminarItem":
                {
                    var resultado =
                        await service.EliminarItemSuplementacionAsync(
                            n, p, d,
                            e.ItemPrincipalId
                        );

                    VerificarNoEncontrado(resultado);
                    Assert.False(resultado.Datos);

                    break;
                }

            default:
                throw new ArgumentException(nameof(operacion));
        }

        // Verificamos los datos almacenados.

        await using var verificacion = bd.CrearContexto();

        Assert.Equal(
            2,
            await verificacion.HidratacionesDietas.CountAsync()
        );

        Assert.Equal(
            2,
            await verificacion.SuplementacionesDietas.CountAsync()
        );

        Assert.Equal(
            3,
            await verificacion.ItemsSuplementacion.CountAsync()
        );

        var hidratacion = await verificacion.HidratacionesDietas
            .SingleAsync(h => h.Id == e.HidratacionId);

        Assert.Equal<int?>(2500, hidratacion.MililitrosDiarios);
        Assert.Equal<int?>(10, hidratacion.VasosDiarios);

        Assert.Equal(
            "Observaciones de hidratacion",
            hidratacion.Observaciones
        );

        var suplementacion = await verificacion.SuplementacionesDietas
            .SingleAsync(s => s.Id == e.SuplementacionId);

        Assert.Equal(
            "Observaciones generales de prueba",
            suplementacion.ObservacionesGenerales
        );

        var item = await verificacion.ItemsSuplementacion
            .SingleAsync(i => i.Id == e.ItemPrincipalId);

        Assert.Equal("Suplemento A", item.Nombre);
        Assert.Equal<decimal?>(5m, item.Cantidad);
        Assert.Equal("Gramos", item.Unidad);
        Assert.Equal("Despues del almuerzo", item.Momento);
        Assert.Equal("Indicaciones de prueba", item.Indicaciones);
        Assert.Equal(1, item.Orden);

        Assert.Equal(
            e.SuplementacionId,
            item.SuplementacionDietaId
        );
    }

    // ==========================================
    // ASERCIONES AUXILIARES
    // ==========================================

    private static void VerificarNoEncontrado<T>(
        ResultadoDieta<T> resultado)
    {
        Assert.False(resultado.Exitoso);

        Assert.Equal(
            TipoErrorDieta.NoEncontrado,
            resultado.TipoError
        );

        Assert.Equal(
            "Dieta no encontrada.",
            resultado.Error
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
            Nombre = "Dieta principal",
            Paciente = paciente,
            Estado = EstadoDieta.Activa,
            Version = 2,
            FechaInicio = new DateOnly(2026, 12, 1)
        };

        var dietaVacia = new Dieta
        {
            Nombre = "Dieta sin complementos",
            Paciente = paciente,
            Estado = EstadoDieta.Borrador,
            Version = 3,
            FechaInicio = new DateOnly(2026, 12, 1)
        };

        var dietaArchivada = new Dieta
        {
            Nombre = "Dieta archivada",
            Paciente = paciente,
            Estado = EstadoDieta.Archivada,
            Version = 1,
            FechaInicio = new DateOnly(2026, 11, 1),
            FechaFin = new DateOnly(2026, 11, 30)
        };

        var hidratacion = new HidratacionDieta
        {
            Dieta = dieta,
            MililitrosDiarios = 2500,
            VasosDiarios = 10,
            Observaciones = "Observaciones de hidratacion"
        };

        var hidratacionOpcional = new HidratacionDieta
        {
            Dieta = dietaArchivada,
            MililitrosDiarios = null,
            VasosDiarios = null,
            Observaciones = "Hidratacion sin cantidad definida"
        };

        var suplementacion = new SuplementacionDieta
        {
            Dieta = dieta,
            ObservacionesGenerales =
                "Observaciones generales de prueba"
        };

        var suplementacionVacia = new SuplementacionDieta
        {
            Dieta = dietaArchivada,
            ObservacionesGenerales = null
        };

        var itemPrincipal = new ItemSuplementacion
        {
            SuplementacionDieta = suplementacion,
            Nombre = "Suplemento A",
            Cantidad = 5m,
            Unidad = "Gramos",
            Momento = "Despues del almuerzo",
            Indicaciones = "Indicaciones de prueba",
            Orden = 1
        };

        var itemSecundario = new ItemSuplementacion
        {
            SuplementacionDieta = suplementacion,
            Nombre = "Suplemento B",
            Cantidad = 1m,
            Unidad = "Unidad",
            Momento = "Desayuno",
            Orden = 2
        };

        var itemOpcional = new ItemSuplementacion
        {
            SuplementacionDieta = suplementacion,
            Nombre = "Suplemento opcional",
            Cantidad = null,
            Unidad = null,
            Momento = null,
            Indicaciones = null,
            Orden = 1
        };

        context.AddRange(
            nutricionista,
            nutricionistaAjeno,
            paciente,
            otroPaciente,
            dieta,
            dietaVacia,
            dietaArchivada,
            hidratacion,
            hidratacionOpcional,
            suplementacion,
            suplementacionVacia,
            itemSecundario,
            itemOpcional,
            itemPrincipal
        );

        await context.SaveChangesAsync();

        return new EscenarioPrueba(
            nutricionista.Id,
            nutricionistaAjeno.Id,
            paciente.Id,
            otroPaciente.Id,
            dieta.Id,
            dietaVacia.Id,
            dietaArchivada.Id,
            hidratacion.Id,
            suplementacion.Id,
            itemPrincipal.Id,
            itemSecundario.Id,
            itemOpcional.Id
        );
    }

    private sealed record EscenarioPrueba(
        int NutricionistaId,
        int NutricionistaAjenoId,
        int PacienteId,
        int OtroPacienteId,
        int DietaId,
        int DietaVaciaId,
        int DietaArchivadaId,
        int HidratacionId,
        int SuplementacionId,
        int ItemPrincipalId,
        int ItemSecundarioId,
        int ItemOpcionalId
    );
}