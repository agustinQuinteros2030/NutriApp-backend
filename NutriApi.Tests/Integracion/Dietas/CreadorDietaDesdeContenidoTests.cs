using Microsoft.EntityFrameworkCore;
using NutriApi.DTOs.Dietas;
using NutriApi.DTOs.PlantillasDietas;
using NutriApi.Services.Dietas;
using NutriApi.Services.PlantillasDietas;
using NutriApi.Tests.Infraestructura;
using NutriApp.Enums;
using NutriApp.Models.Alimentos;
using NutriApp.Models.Dietas;
using NutriApp.Models.Usuarios;
using Xunit;

namespace NutriApi.Tests.Integracion.Dietas;

[Trait("Categoria", "Integracion")]
public sealed class CreadorDietaDesdeContenidoTests
{
    [Theory]
    [InlineData(
        "PacienteAjeno",
        TipoErrorDieta.NoEncontrado,
        "Paciente no encontrado"
    )]
    [InlineData(
        "PacienteInexistente",
        TipoErrorDieta.NoEncontrado,
        "Paciente no encontrado"
    )]
    [InlineData(
        "SinFecha",
        TipoErrorDieta.Validacion,
        "fecha de inicio"
    )]
    [InlineData(
        "FechaFinAnterior",
        TipoErrorDieta.Validacion,
        "fecha de fin"
    )]
    [InlineData(
        "Vacia",
        TipoErrorDieta.Validacion,
        "al menos un alimento"
    )]
    [InlineData(
        "ContenidoNulo",
        TipoErrorDieta.Validacion,
        "estructura"
    )]
    [InlineData(
        "AlimentoAjeno",
        TipoErrorDieta.Validacion,
        "otro nutricionista"
    )]
    [InlineData(
        "Precision",
        TipoErrorDieta.Validacion,
        "ítem alimenticio inválido"
    )]
    [InlineData(
        "Unidad",
        TipoErrorDieta.Validacion,
        "unidad base"
    )]
    public async Task CrearAsync_SolicitudInvalida_NoPersiste(
        string caso,
        TipoErrorDieta tipo,
        string mensaje
    )
    {
        await using var bd =
            await BaseDatosPruebas.CrearAsync();

        var escenario = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        var creador = new CreadorDietaDesdeContenido(
            context,

            new DietaService(context),

            new ValidadorPlantillaDieta(context)
        );

        var pacienteId = escenario.PacienteId;

        var dto = CrearDto(escenario.AlimentoId);

        switch (caso)
        {
            case "PacienteAjeno":

                pacienteId = escenario.PacienteAjenoId;

                break;

            case "PacienteInexistente":

                pacienteId = int.MaxValue;

                break;

            case "SinFecha":

                dto.FechaInicio = default;

                break;

            case "FechaFinAnterior":

                dto.FechaFin = dto.FechaInicio.AddDays(-1);

                break;

            case "Vacia":

                dto.Contenido!.Comidas.Clear();

                break;

            case "ContenidoNulo":

                dto.Contenido = null;

                break;

            case "AlimentoAjeno":

                ObtenerItem(dto).AlimentoId =
                    escenario.AlimentoAjenoId;

                break;

            case "Precision":

                ObtenerItem(dto).Cantidad = 100.123m;

                break;

            case "Unidad":

                ObtenerItem(dto).UnidadMedida =
                    (int)UnidadMedida.Unidad;

                break;
        }

        var resultado = await creador.CrearAsync(
            escenario.NutricionistaId,
            pacienteId,
            dto
        );

        Assert.False(resultado.Exitoso);

        Assert.Equal(tipo, resultado.TipoError);

        Assert.Contains(mensaje, resultado.Error!);

        Assert.Null(resultado.Datos);

        Assert.False(
            context.ChangeTracker.HasChanges()
        );

        await using var consulta = bd.CrearContexto();

        // La única dieta debe seguir siendo
        // la dieta activa original.

        var dieta = Assert.Single(
            await consulta.Dietas
                .AsNoTracking()
                .ToListAsync()
        );

        Assert.Equal(
            escenario.DietaActivaId,
            dieta.Id
        );

        Assert.Equal(
            EstadoDieta.Activa,
            dieta.Estado
        );

        Assert.Empty(
            await consulta.PlantillasDietas.ToListAsync()
        );

        Assert.Empty(
            await consulta.Comidas.ToListAsync()
        );

        Assert.Empty(
            await consulta.SeccionesComidas.ToListAsync()
        );

        Assert.Empty(
            await consulta.OpcionesSeccionesComidas
                .ToListAsync()
        );

        Assert.Empty(
            await consulta.ItemsOpcionesComidas
                .ToListAsync()
        );
    }

    // ==========================================
    // CANCELACIÓN
    // ==========================================

    [Fact]
    public async Task CrearAsync_Cancelada_PropagaCancelacion()
    {
        await using var bd =
            await BaseDatosPruebas.CrearAsync();

        await using var context = bd.CrearContexto();

        var creador = new CreadorDietaDesdeContenido(
            context,

            new DietaService(context),

            new ValidadorPlantillaDieta(context)
        );

        using var cts = new CancellationTokenSource();

        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => creador.CrearAsync(
                1,
                1,
                new CrearDietaDesdeContenidoDto(),
                cts.Token
            )
        );
    }

    // ==========================================
    // DTO DE PRUEBA
    // ==========================================

    private static CrearDietaDesdeContenidoDto CrearDto(
        int alimentoId
    )
    {
        return new CrearDietaDesdeContenidoDto
        {
            Nombre = "Propuesta nutricional",

            FechaInicio = new DateOnly(2026, 12, 13),

            Contenido = new PlantillaDietaContenidoDto
            {
                ObjetivoCalorias = 2500m,

                Comidas =
                [
                    new PlantillaComidaDto
                    {
                        Nombre = "Almuerzo",

                        Tipo = (int)TipoComida.Almuerzo,

                        Orden = 1,

                        Secciones =
                        [
                            new PlantillaSeccionDto
                            {
                                Nombre = "General",

                                Tipo =
                                    (int)TipoSeccionComida.General,

                                Orden = 1,

                                Opciones =
                                [
                                    new PlantillaOpcionDto
                                    {
                                        Nombre = "Menú principal",

                                        Orden = 1,

                                        EsPredeterminada = true,

                                        Items =
                                        [
                                            new PlantillaItemDto
                                            {
                                                AlimentoId =
                                                    alimentoId,

                                                Cantidad = 100m,

                                                UnidadMedida =
                                                    (int)UnidadMedida.Gramos,

                                                Orden = 1
                                            }
                                        ]
                                    }
                                ]
                            }
                        ]
                    }
                ]
            }
        };
    }

    private static PlantillaItemDto ObtenerItem(
        CrearDietaDesdeContenidoDto dto
    )
    {
        return dto.Contenido!
            .Comidas[0]
            .Secciones[0]
            .Opciones[0]
            .Items[0];
    }

    // ==========================================
    // ESCENARIO
    // ==========================================

    private static async Task<Escenario> CrearEscenarioAsync(
        BaseDatosPruebas bd
    )
    {
        await using var context = bd.CrearContexto();

        var nutricionista = new Nutricionista
        {
            Nombre = "Nutricionista A",

            Apellido = "Prueba",

            UserName = "a@test.local",

            NormalizedUserName = "A@TEST.LOCAL"
        };

        var nutricionistaAjeno = new Nutricionista
        {
            Nombre = "Nutricionista B",

            Apellido = "Prueba",

            UserName = "b@test.local",

            NormalizedUserName = "B@TEST.LOCAL"
        };

        var paciente = new Paciente
        {
            Nombre = "Paciente A",

            Apellido = "Prueba",

            UserName = "p@test.local",

            NormalizedUserName = "P@TEST.LOCAL",

            Nutricionista = nutricionista
        };

        var pacienteAjeno = new Paciente
        {
            Nombre = "Paciente B",

            Apellido = "Prueba",

            UserName = "q@test.local",

            NormalizedUserName = "Q@TEST.LOCAL",

            Nutricionista = nutricionistaAjeno
        };

        var dietaActiva = new Dieta
        {
            Paciente = paciente,

            Nombre = "Dieta activa original",

            Version = 1,

            Estado = EstadoDieta.Activa,

            FechaInicio = new DateOnly(2026, 12, 1)
        };

        var categoria = new CategoriaAlimento
        {
            Nombre = "Categoría propia",

            Nutricionista = nutricionista
        };

        var categoriaAjena = new CategoriaAlimento
        {
            Nombre = "Categoría ajena",

            Nutricionista = nutricionistaAjeno
        };

        var alimento = CrearAlimento(
            nutricionista,
            categoria
        );

        var alimentoAjeno = CrearAlimento(
            nutricionistaAjeno,
            categoriaAjena
        );

        context.AddRange(
            nutricionista,
            nutricionistaAjeno,
            paciente,
            pacienteAjeno,
            dietaActiva,
            categoria,
            categoriaAjena,
            alimento,
            alimentoAjeno
        );

        await context.SaveChangesAsync();

        return new Escenario(
            nutricionista.Id,
            paciente.Id,
            pacienteAjeno.Id,
            alimento.Id,
            alimentoAjeno.Id,
            dietaActiva.Id
        );
    }

    // ==========================================
    // ALIMENTOS DE PRUEBA
    // ==========================================

    private static Alimento CrearAlimento(
        Nutricionista nutricionista,
        CategoriaAlimento categoria
    )
    {
        return new Alimento
        {
            Nombre = "Alimento",

            Nutricionista = nutricionista,

            Categoria = categoria,

            CantidadBase = 100m,

            UnidadBase = UnidadMedida.Gramos,

            Calorias = 120m,

            Proteinas = 10m,

            Carbohidratos = 20m,

            Grasas = 0m,

            Activo = true
        };
    }

    private sealed record Escenario(
        int NutricionistaId,
        int PacienteId,
        int PacienteAjenoId,
        int AlimentoId,
        int AlimentoAjenoId,
        int DietaActivaId
    );
}