using Microsoft.EntityFrameworkCore;
using NutriApi.Services.Dietas;
using NutriApi.Services.SustitucionesNutricionales;
using NutriApi.Tests.Infraestructura;
using NutriApp.Data;
using NutriApp.Enums;
using NutriApp.Enums.Alimentos;
using NutriApp.Models.Alimentos;
using NutriApp.Models.Dietas;
using NutriApp.Models.Usuarios;
using Xunit;

namespace NutriApi.Tests.Integracion.SustitucionesNutricionales;

[Trait("Categoria", "Integracion")]
public class SustitucionNutricionalServiceTests
{
    // ==========================================
    // SUSTITUCION AUTORIZADA
    // ==========================================

    [Fact]
    public async Task SimularAsync_DatosValidos_RetornaSustitucion()
    {
        await using var baseDatos =
            await BaseDatosPruebas.CrearAsync();

        var escenario = await CrearEscenarioAsync(baseDatos);

        await using var context = baseDatos.CrearContexto();

        var service = new SustitucionNutricionalService(context);

        var resultado = await service.SimularAsync(
            escenario.NutricionistaId,
            escenario.PacienteId,
            escenario.DietaId,
            escenario.ComidaId
        );

        Assert.True(resultado.Exitoso);
        Assert.Equal(TipoErrorDieta.Ninguno, resultado.TipoError);

        Assert.NotNull(resultado.Datos);
        Assert.True(resultado.Datos!.EsCalculable);

        Assert.Equal(
            200m,
            resultado.Datos.TotalesActuales!.Calorias
        );

        var propuesta = Assert.Single(
            resultado.Datos.Propuestas
        );

        Assert.Equal(
            escenario.ItemOrigenId,
            propuesta.ItemOrigenId
        );

        Assert.Equal(
            escenario.AlimentoDestinoId,
            propuesta.AlimentoDestinoId
        );

        Assert.Equal(
            escenario.GrupoId,
            propuesta.GrupoEquivalenciaId
        );

        Assert.Equal("Proteinas", propuesta.Criterio);

        Assert.Equal(100m, propuesta.CantidadOrigen);
        Assert.Equal(200m, propuesta.CantidadSugerida);

        Assert.Equal(0m, propuesta.DesviacionCriterioPorcentaje);

        Assert.Equal(
            20m,
            propuesta.TotalesSimulados.Proteinas
        );
    }

    // ==========================================
    // VALIDACIONES DE PERTENENCIA
    // ==========================================

    [Theory]
    [InlineData("NutricionistaAjeno")]
    [InlineData("PacienteIncorrecto")]
    [InlineData("DietaInexistente")]
    [InlineData("ComidaInexistente")]
    public async Task SimularAsync_PertenenciaInvalida_NoDevuelveDatos(
        string escenarioInvalido)
    {
        await using var baseDatos =
            await BaseDatosPruebas.CrearAsync();

        var escenario = await CrearEscenarioAsync(baseDatos);

        int nutricionistaId = escenario.NutricionistaId;
        int pacienteId = escenario.PacienteId;
        int dietaId = escenario.DietaId;
        int comidaId = escenario.ComidaId;

        switch (escenarioInvalido)
        {
            case "NutricionistaAjeno":
                nutricionistaId = escenario.OtroNutricionistaId;
                break;

            case "PacienteIncorrecto":
                pacienteId = escenario.OtroPacienteId;
                break;

            case "DietaInexistente":
                dietaId = int.MaxValue;
                break;

            case "ComidaInexistente":
                comidaId = int.MaxValue;
                break;

            default:
                throw new ArgumentException(
                    nameof(escenarioInvalido)
                );
        }

        await using var context = baseDatos.CrearContexto();

        var service = new SustitucionNutricionalService(context);

        var resultado = await service.SimularAsync(
            nutricionistaId,
            pacienteId,
            dietaId,
            comidaId
        );

        Assert.False(resultado.Exitoso);

        Assert.Equal(
            TipoErrorDieta.NoEncontrado,
            resultado.TipoError
        );

        Assert.Equal(
            "Comida no encontrada.",
            resultado.Error
        );

        Assert.Null(resultado.Datos);
    }

    // ==========================================
    // FILTRADO DE ALTERNATIVAS
    // ==========================================

    [Theory]
    [InlineData("AlternativaInactiva")]
    [InlineData("GrupoInactivo")]
    [InlineData("DestinoInactivo")]
    [InlineData("OrigenInactivo")]
    [InlineData("EquivalenciaOrigenInactiva")]
    [InlineData("EquivalenciaDestinoInactiva")]
    [InlineData("GrupoAjeno")]
    [InlineData("DestinoAjeno")]
    [InlineData("OrigenAjeno")]
    public async Task SimularAsync_AlternativaNoAutorizada_NoLaDevuelve(
        string escenarioInvalido)
    {
        await using var baseDatos =
            await BaseDatosPruebas.CrearAsync();

        var escenario = await CrearEscenarioAsync(baseDatos);

        await using (var context = baseDatos.CrearContexto())
        {
            switch (escenarioInvalido)
            {
                case "AlternativaInactiva":
                    {
                        var alternativa = await context
                            .AlternativasItemsComidas
                            .SingleAsync();

                        alternativa.Activa = false;
                        break;
                    }

                case "GrupoInactivo":
                    {
                        var grupo = await context.GruposEquivalencias
                            .SingleAsync();

                        grupo.Activo = false;
                        break;
                    }

                case "DestinoInactivo":
                    {
                        var alimento = await context.Alimentos
                            .SingleAsync(a =>
                                a.Id == escenario.AlimentoDestinoId
                            );

                        alimento.Activo = false;
                        break;
                    }

                case "OrigenInactivo":
                    {
                        var alimento = await context.Alimentos
                            .SingleAsync(a =>
                                a.Id == escenario.AlimentoOrigenId
                            );

                        alimento.Activo = false;
                        break;
                    }

                case "EquivalenciaOrigenInactiva":
                    {
                        var equivalencia = await context
                            .EquivalenciasAlimentos
                            .SingleAsync(e =>
                                e.AlimentoId == escenario.AlimentoOrigenId
                            );

                        equivalencia.Activa = false;
                        break;
                    }

                case "EquivalenciaDestinoInactiva":
                    {
                        var equivalencia = await context
                            .EquivalenciasAlimentos
                            .SingleAsync(e =>
                                e.AlimentoId == escenario.AlimentoDestinoId
                            );

                        equivalencia.Activa = false;
                        break;
                    }

                case "GrupoAjeno":
                    {
                        var grupo = await context.GruposEquivalencias
                            .SingleAsync();

                        grupo.NutricionistaId =
                            escenario.OtroNutricionistaId;

                        break;
                    }

                case "DestinoAjeno":
                    {
                        var alimento = await context.Alimentos
                            .SingleAsync(a =>
                                a.Id == escenario.AlimentoDestinoId
                            );

                        alimento.NutricionistaId =
                            escenario.OtroNutricionistaId;

                        break;
                    }

                case "OrigenAjeno":
                    {
                        var alimento = await context.Alimentos
                            .SingleAsync(a =>
                                a.Id == escenario.AlimentoOrigenId
                            );

                        alimento.NutricionistaId =
                            escenario.OtroNutricionistaId;

                        break;
                    }

                default:
                    throw new ArgumentException(
                        nameof(escenarioInvalido)
                    );
            }

            await context.SaveChangesAsync();
        }

        await using var contextoConsulta =
            baseDatos.CrearContexto();

        var service =
            new SustitucionNutricionalService(contextoConsulta);

        var resultado = await service.SimularAsync(
            escenario.NutricionistaId,
            escenario.PacienteId,
            escenario.DietaId,
            escenario.ComidaId
        );

        Assert.True(resultado.Exitoso);

        Assert.Equal(
            TipoErrorDieta.Ninguno,
            resultado.TipoError
        );

        Assert.NotNull(resultado.Datos);
        Assert.True(resultado.Datos!.EsCalculable);

        Assert.Empty(resultado.Datos.Propuestas);

        Assert.Contains(
            "No se encontraron sustituciones calculables",
            resultado.Datos.Motivo!
        );
    }

    // ==========================================
    // DATOS DE PRUEBA
    // ==========================================

    private static async Task<EscenarioPrueba> CrearEscenarioAsync(
        BaseDatosPruebas baseDatos)
    {
        await using var context = baseDatos.CrearContexto();

        var nutricionista = new Nutricionista
        {
            Nombre = "Nutricionista",
            Apellido = "Prueba",
            UserName = "nutricionista@test.local",
            NormalizedUserName = "NUTRICIONISTA@TEST.LOCAL"
        };

        var otroNutricionista = new Nutricionista
        {
            Nombre = "Otro nutricionista",
            Apellido = "Prueba",
            UserName = "otro@test.local",
            NormalizedUserName = "OTRO@TEST.LOCAL"
        };

        var paciente = new Paciente
        {
            Nombre = "Paciente",
            Apellido = "Prueba",
            UserName = "paciente@test.local",
            NormalizedUserName = "PACIENTE@TEST.LOCAL",
            Nutricionista = nutricionista
        };

        var otroPaciente = new Paciente
        {
            Nombre = "Otro paciente",
            Apellido = "Prueba",
            UserName = "otropaciente@test.local",
            NormalizedUserName = "OTROPACIENTE@TEST.LOCAL",
            Nutricionista = nutricionista
        };

        var categoria = new CategoriaAlimento
        {
            Nombre = "Proteinas",
            Nutricionista = nutricionista
        };

        var origen = new Alimento
        {
            Nombre = "Alimento origen",
            Nutricionista = nutricionista,
            Categoria = categoria,
            CantidadBase = 100m,
            UnidadBase = UnidadMedida.Gramos,

            Calorias = 200m,
            Proteinas = 20m,
            Carbohidratos = 30m,
            Grasas = 10m
        };

        var destino = new Alimento
        {
            Nombre = "Alimento destino",
            Nutricionista = nutricionista,
            Categoria = categoria,
            CantidadBase = 100m,
            UnidadBase = UnidadMedida.Gramos,

            Calorias = 100m,
            Proteinas = 10m,
            Carbohidratos = 15m,
            Grasas = 5m
        };

        var grupo = new GrupoEquivalencia
        {
            Nombre = "Grupo de proteinas",
            Nutricionista = nutricionista,
            Criterio = CriterioEquivalencia.Proteinas
        };

        var equivalenciaOrigen = new EquivalenciaAlimento
        {
            GrupoEquivalencia = grupo,
            Alimento = origen
        };

        var equivalenciaDestino = new EquivalenciaAlimento
        {
            GrupoEquivalencia = grupo,
            Alimento = destino
        };

        var dieta = new Dieta
        {
            Nombre = "Dieta de prueba",
            Paciente = paciente,
            Estado = EstadoDieta.Borrador,
            FechaInicio = new DateOnly(2026, 12, 1)
        };

        var comida = new Comida
        {
            Nombre = "Almuerzo",
            Dieta = dieta,
            Tipo = TipoComida.Almuerzo,
            Orden = 1
        };

        var seccion = new SeccionComida
        {
            Nombre = "Proteinas",
            Comida = comida,
            Tipo = TipoSeccionComida.Proteina,
            Orden = 1
        };

        var opcion = new OpcionSeccionComida
        {
            Nombre = "Opcion principal",
            SeccionComida = seccion,
            EsPredeterminada = true,
            Orden = 1
        };

        var item = new ItemOpcionComida
        {
            OpcionSeccionComida = opcion,
            Alimento = origen,
            Cantidad = 100m,
            UnidadMedida = UnidadMedida.Gramos,
            Orden = 1
        };

        var alternativa = new AlternativaItemComida
        {
            ItemOpcionComida = item,
            Alimento = destino,
            GrupoEquivalencia = grupo,
            Activa = true
        };

        context.AddRange(
            nutricionista,
            otroNutricionista,
            paciente,
            otroPaciente,
            categoria,
            origen,
            destino,
            grupo,
            equivalenciaOrigen,
            equivalenciaDestino,
            dieta,
            comida,
            seccion,
            opcion,
            item,
            alternativa
        );

        await context.SaveChangesAsync();

        return new EscenarioPrueba(
            nutricionista.Id,
            otroNutricionista.Id,
            paciente.Id,
            otroPaciente.Id,
            dieta.Id,
            comida.Id,
            item.Id,
            origen.Id,
            destino.Id,
            grupo.Id
        );
    }

    private sealed record EscenarioPrueba(
        int NutricionistaId,
        int OtroNutricionistaId,
        int PacienteId,
        int OtroPacienteId,
        int DietaId,
        int ComidaId,
        int ItemOrigenId,
        int AlimentoOrigenId,
        int AlimentoDestinoId,
        int GrupoId
    );
}