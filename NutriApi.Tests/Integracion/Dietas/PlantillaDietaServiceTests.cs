using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NutriApi.DTOs.PlantillasDietas;
using NutriApi.Services.Dietas;
using NutriApi.Services.PlantillasDietas;
using NutriApi.Tests.Infraestructura;
using NutriApp.Data;
using NutriApp.Enums;
using NutriApp.Enums.Alimentos;
using NutriApp.Models.Alimentos;
using NutriApp.Models.Dietas;
using NutriApp.Models.PlantillasDietas;
using NutriApp.Models.Usuarios;
using Xunit;

namespace NutriApi.Tests.Integracion.Dietas;

[Trait("Categoria", "Integracion")]
public class PlantillaDietaServiceTests
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    // ==========================================
    // LISTADO DE PLANTILLAS
    // ==========================================

    [Fact]
    public void ObtenerTodasAsync_NpgsqlProyectaResumenSinDevolverContenidoJson()
    {
        var opciones = new DbContextOptionsBuilder<NutriAppDbContext>()
            .UseNpgsql("Host=localhost;Database=prueba")
            .Options;
        using var contexto = new NutriAppDbContext(opciones);
        var servicio = new PlantillaDietaService(contexto, new DietaService(contexto));
        var sql = servicio.ConsultarListado(42).ToQueryString();
        var proyeccion = sql[..sql.IndexOf("FROM", StringComparison.OrdinalIgnoreCase)];

        Assert.DoesNotContain("ContenidoJson", proyeccion);
        Assert.Contains("jsonb_array_length", proyeccion);
        Assert.Contains("ObjetivoCalorias", proyeccion);
        Assert.Contains("ObjetivoProteinas", proyeccion);
        Assert.Contains("ObjetivoCarbohidratos", proyeccion);
        Assert.Contains("ObjetivoGrasas", proyeccion);
        Assert.Contains("\"NutricionistaId\" = @", sql);
        Assert.Contains("ORDER BY p.\"FechaCreacion\" DESC", sql);
    }

    [Fact]
    public async Task ObtenerTodasAsync_NutricionistaValido_RetornaPlantillasPropias()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        IPlantillaDietaService service =
            new PlantillaDietaService(context, new DietaService(context));

        var resultado = await service.ObtenerTodasAsync(
            e.NutricionistaId
        );

        Assert.True(resultado.Exitoso);
        Assert.Equal(TipoErrorDieta.Ninguno, resultado.TipoError);
        Assert.NotNull(resultado.Datos);

        Assert.Equal(2, resultado.Datos!.Count);

        Assert.Equal(
            new[] { e.PlantillaId, e.PlantillaAnteriorId },
            resultado.Datos.Select(p => p.Id).ToArray()
        );

        Assert.Equal("Plantilla principal", resultado.Datos[0].Nombre);
        Assert.Equal("Descripcion de prueba", resultado.Datos[0].Descripcion);
        Assert.Equal(1, resultado.Datos[0].CantidadComidas);
        Assert.Equal(0, resultado.Datos[1].CantidadComidas);

        Assert.DoesNotContain(resultado.Datos, p =>
            p.Id == e.PlantillaAjenaId
        );
    }

    [Fact]
    public async Task ObtenerTodasAsync_SinPlantillas_RetornaListaVacia()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        await using var context = bd.CrearContexto();

        IPlantillaDietaService service =
            new PlantillaDietaService(context, new DietaService(context));

        var resultado = await service.ObtenerTodasAsync(1);

        Assert.True(resultado.Exitoso);
        Assert.NotNull(resultado.Datos);
        Assert.Empty(resultado.Datos!);
    }

    // ==========================================
    // DETALLE Y DESERIALIZACION
    // ==========================================

    [Fact]
    public async Task ObtenerPorIdAsync_PlantillaValida_DeserializaContenido()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        IPlantillaDietaService service =
            new PlantillaDietaService(context, new DietaService(context));

        var resultado = await service.ObtenerPorIdAsync(
            e.NutricionistaId,
            e.PlantillaId
        );

        Assert.True(resultado.Exitoso);
        Assert.NotNull(resultado.Datos);

        var plantilla = resultado.Datos!;

        Assert.Equal(e.PlantillaId, plantilla.Id);
        Assert.Equal("Plantilla principal", plantilla.Nombre);
        Assert.Equal("Descripcion de prueba", plantilla.Descripcion);

        var contenido = plantilla.Contenido;

        Assert.Equal<decimal?>(2000m, contenido.ObjetivoCalorias);
        Assert.Equal<decimal?>(150m, contenido.ObjetivoProteinas);
        Assert.Equal<decimal?>(200m, contenido.ObjetivoCarbohidratos);
        Assert.Equal<decimal?>(60m, contenido.ObjetivoGrasas);

        Assert.Equal(
            "Observaciones de dieta",
            contenido.ObservacionesGenerales
        );

        var comida = Assert.Single(contenido.Comidas);

        Assert.Equal("Almuerzo", comida.Nombre);
        Assert.Equal((int)TipoComida.Almuerzo, comida.Tipo);
        Assert.Equal<decimal?>(500m, comida.ObjetivoCalorias);

        var seccion = Assert.Single(comida.Secciones);

        Assert.Equal("Proteinas", seccion.Nombre);
        Assert.Equal((int)TipoSeccionComida.Proteina, seccion.Tipo);

        var opcion = Assert.Single(seccion.Opciones);

        Assert.True(opcion.EsPredeterminada);

        var item = Assert.Single(opcion.Items);

        Assert.Equal(e.AlimentoOrigenId, item.AlimentoId);
        Assert.Equal(100m, item.Cantidad);
        Assert.Equal((int)UnidadMedida.Gramos, item.UnidadMedida);

        var alternativa = Assert.Single(item.Alternativas);

        Assert.Equal(e.AlimentoDestinoId, alternativa.AlimentoId);
        Assert.Equal(e.GrupoId, alternativa.GrupoEquivalenciaId);
        Assert.True(alternativa.Activa);

        Assert.NotNull(contenido.Hidratacion);
        Assert.Equal<int?>(2500, contenido.Hidratacion!.MililitrosDiarios);
        Assert.Equal<int?>(10, contenido.Hidratacion.VasosDiarios);

        Assert.NotNull(contenido.Suplementacion);

        var suplemento = Assert.Single(
            contenido.Suplementacion!.Items
        );

        Assert.Equal("Suplemento de prueba", suplemento.Nombre);
        Assert.Equal<decimal?>(5m, suplemento.Cantidad);
        Assert.Equal("Gramos", suplemento.Unidad);
    }

    // ==========================================
    // JSON INVALIDO
    // ==========================================

    [Theory]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("{\"comidas\":null}")]
    [InlineData("{\"comidas\":[null]}")]
    [InlineData("{\"comidas\":[{\"secciones\":null}]}")]
    [InlineData("{\"comidas\":[{\"secciones\":[{\"opciones\":null}]}]}")]
    [InlineData("{\"comidas\":[{\"secciones\":[{\"opciones\":[{\"items\":null}]}]}]}")]
    [InlineData("{\"comidas\":[{\"secciones\":[{\"opciones\":[{\"items\":[{\"alternativas\":null}]}]}]}]}")]
    [InlineData("{\"suplementacion\":{\"items\":null}}")]
    [InlineData("{\"suplementacion\":{\"items\":[null]}}")]
    [InlineData("{\"objetivoCalorias\":2000,\"comidas\":[{\"secciones\":[[]]}]}")]
    [InlineData("{\"objetivoProteinas\":[],\"comidas\":[{}]}")]
    [InlineData("{\"objetivoGrasas\":60,\"suplementacion\":{\"items\":[{\"cantidad\":\"2\"}]}}")]
    public async Task Plantilla_ContenidoJsonInvalido_RechazaDetalleYAplicacion(
      string json)
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using (var modificacion = bd.CrearContexto())
        {
            var plantilla = await modificacion.PlantillasDietas
                .SingleAsync(p => p.Id == e.PlantillaId);

            plantilla.ContenidoJson = json;

            await modificacion.SaveChangesAsync();
        }

        await using var context = bd.CrearContexto();

        IPlantillaDietaService service =
            new PlantillaDietaService(context, new DietaService(context));

        var detalle = await service.ObtenerPorIdAsync(
            e.NutricionistaId,
            e.PlantillaId
        );

        VerificarValidacion(
            detalle,
            "El contenido de la plantilla no es válido."
        );

        Assert.Null(detalle.Datos);

        var aplicacion = await service.AplicarAPacienteAsync(
            e.NutricionistaId,
            e.PlantillaId,
            e.PacienteId
        );

        VerificarValidacion(
            aplicacion,
            "El contenido de la plantilla no es válido."
        );

        Assert.Null(aplicacion.Datos);

        var listado = await service.ObtenerTodasAsync(
            e.NutricionistaId
        );

        Assert.True(listado.Exitoso);
        Assert.NotNull(listado.Datos);

        var plantillaListado = Assert.Single(
            listado.Datos!.Where(p => p.Id == e.PlantillaId)
        );

        Assert.Equal(0, plantillaListado.CantidadComidas);
        Assert.Null(plantillaListado.ObjetivoCalorias);
        Assert.Null(plantillaListado.ObjetivoProteinas);
        Assert.Null(plantillaListado.ObjetivoCarbohidratos);
        Assert.Null(plantillaListado.ObjetivoGrasas);

        Assert.Equal(1, await context.Dietas.CountAsync());
    }

    // ==========================================
    // AISLAMIENTO DE PLANTILLAS
    // ==========================================

    [Theory]
    [InlineData("Detalle", true)]
    [InlineData("Detalle", false)]
    [InlineData("Aplicar", true)]
    [InlineData("Aplicar", false)]
    [InlineData("Eliminar", true)]
    [InlineData("Eliminar", false)]
    public async Task Operaciones_PlantillaNoAutorizada_RechazaSolicitud(
        string operacion,
        bool plantillaExiste)
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        IPlantillaDietaService service =
            new PlantillaDietaService(context, new DietaService(context));

        int plantillaId = plantillaExiste
            ? e.PlantillaAjenaId
            : int.MaxValue;

        switch (operacion)
        {
            case "Detalle":
                {
                    var resultado = await service.ObtenerPorIdAsync(
                        e.NutricionistaId,
                        plantillaId
                    );

                    VerificarNoEncontrado(
                        resultado,
                        "Plantilla no encontrada."
                    );

                    Assert.Null(resultado.Datos);

                    break;
                }

            case "Aplicar":
                {
                    var resultado = await service.AplicarAPacienteAsync(
                        e.NutricionistaId,
                        plantillaId,
                        e.PacienteId
                    );

                    VerificarNoEncontrado(
                        resultado,
                        "Plantilla no encontrada."
                    );

                    Assert.Null(resultado.Datos);

                    break;
                }

            case "Eliminar":
                {
                    var resultado = await service.EliminarAsync(
                        e.NutricionistaId,
                        plantillaId
                    );

                    VerificarNoEncontrado(
                        resultado,
                        "Plantilla no encontrada."
                    );

                    Assert.False(resultado.Datos);

                    break;
                }

            default:
                throw new ArgumentException(nameof(operacion));
        }

        await using var verificacion = bd.CrearContexto();

        Assert.Equal(3, await verificacion.PlantillasDietas.CountAsync());
        Assert.Equal(1, await verificacion.Dietas.CountAsync());
    }

    // ==========================================
    // AISLAMIENTO DE PACIENTES
    // ==========================================

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AplicarAPacienteAsync_PacienteNoAutorizado_RechazaAplicacion(
        bool pacienteExiste)
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        IPlantillaDietaService service =
            new PlantillaDietaService(context, new DietaService(context));

        var resultado = await service.AplicarAPacienteAsync(
            e.NutricionistaId,
            e.PlantillaId,
            pacienteExiste ? e.PacienteAjenoId : int.MaxValue
        );

        VerificarNoEncontrado(
            resultado,
            "Paciente no encontrado."
        );

        Assert.Null(resultado.Datos);
        Assert.Equal(1, await context.Dietas.CountAsync());
    }

    // ==========================================
    // VALIDACIONES DE CREACION
    // ==========================================

    [Theory]
    [InlineData("NombreVacio", "El nombre de la plantilla es obligatorio.")]
    [InlineData("NombreEspacios", "El nombre de la plantilla es obligatorio.")]
    [InlineData("NombreLargo", "El nombre no puede superar los 150 caracteres.")]
    [InlineData("DescripcionLarga", "La descripción no puede superar los 500 caracteres.")]
    public async Task CrearDesdeDietaAsync_DatosInvalidos_RechazaCreacion(
        string escenario,
        string mensaje)
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        IPlantillaDietaService service =
            new PlantillaDietaService(context, new DietaService(context));

        var dto = new CrearPlantillaDietaDto
        {
            Nombre = "Plantilla nueva",
            Descripcion = "Descripcion valida"
        };

        switch (escenario)
        {
            case "NombreVacio":
                dto.Nombre = "";
                break;

            case "NombreEspacios":
                dto.Nombre = "   ";
                break;

            case "NombreLargo":
                dto.Nombre = new string('A', 151);
                break;

            case "DescripcionLarga":
                dto.Descripcion = new string('A', 501);
                break;

            default:
                throw new ArgumentException(nameof(escenario));
        }

        var resultado = await service.CrearDesdeDietaAsync(
            e.NutricionistaId,
            e.PacienteId,
            e.DietaId,
            dto
        );

        VerificarValidacion(resultado, mensaje);

        Assert.Null(resultado.Datos);
        Assert.Equal(3, await context.PlantillasDietas.CountAsync());
    }

    // ==========================================
    // VALIDACION DE ESTRUCTURA
    // ==========================================

    [Theory]
    [InlineData("ObjetivoDiarioInvalido", "objetivos nutricionales diarios inválidos")]
    [InlineData("ObjetivoComidaInvalido", "contiene objetivos nutricionales inválidos")]
    [InlineData("TipoComidaInvalido", "tipo de comida inválido")]
    [InlineData("TipoSeccionInvalido", "tipo de sección inválido")]
    [InlineData("MultiplesPredeterminadas", "más de una opción predeterminada")]
    [InlineData("UnidadInvalida", "unidad de medida inválida")]
    [InlineData("CantidadInvalida", "cantidad inválida")]
    [InlineData("AlternativasDuplicadas", "alternativas duplicadas")]
    public async Task AplicarAPacienteAsync_EstructuraInvalida_RechazaPlantilla(
        string escenario,
        string mensaje)
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using (var context = bd.CrearContexto())
        {
            var plantilla = await context.PlantillasDietas
                .SingleAsync(p => p.Id == e.PlantillaId);

            var contenido = JsonSerializer
                .Deserialize<PlantillaDietaContenidoDto>(
                    plantilla.ContenidoJson,
                    JsonOptions
                )!;

            var comida = contenido.Comidas.Single();
            var seccion = comida.Secciones.Single();
            var opcion = seccion.Opciones.Single();
            var item = opcion.Items.Single();

            switch (escenario)
            {
                case "ObjetivoDiarioInvalido":
                    contenido.ObjetivoCalorias = -100m;
                    break;

                case "ObjetivoComidaInvalido":
                    comida.ObjetivoProteinas = 100000000m;
                    break;

                case "TipoComidaInvalido":
                    comida.Tipo = 999;
                    break;

                case "TipoSeccionInvalido":
                    seccion.Tipo = 999;
                    break;

                case "MultiplesPredeterminadas":
                    seccion.Opciones.Add(new PlantillaOpcionDto
                    {
                        Nombre = "Otra predeterminada",
                        EsPredeterminada = true
                    });
                    break;

                case "UnidadInvalida":
                    item.UnidadMedida = 999;
                    break;

                case "CantidadInvalida":
                    item.Cantidad = 0m;
                    break;

                case "AlternativasDuplicadas":
                    item.Alternativas.Add(new PlantillaAlternativaDto
                    {
                        AlimentoId = e.AlimentoDestinoId,
                        GrupoEquivalenciaId = e.GrupoId,
                        Activa = true
                    });
                    break;

                default:
                    throw new ArgumentException(nameof(escenario));
            }

            plantilla.ContenidoJson = JsonSerializer.Serialize(
                contenido,
                JsonOptions
            );

            await context.SaveChangesAsync();
        }

        await using var consulta = bd.CrearContexto();

        IPlantillaDietaService service =
            new PlantillaDietaService(consulta, new DietaService(consulta));

        var resultado = await service.AplicarAPacienteAsync(
            e.NutricionistaId,
            e.PlantillaId,
            e.PacienteId
        );

        VerificarValidacion(resultado, mensaje);

        Assert.Null(resultado.Datos);
        Assert.Equal(1, await consulta.Dietas.CountAsync());
    }

    // ==========================================
    // VALIDACIONES DEL CATALOGO
    // ==========================================

    [Theory]
    [InlineData("OrigenInexistente", "uno o más alimentos inexistentes")]
    [InlineData("DestinoInactivo", "uno o más alimentos inexistentes")]
    [InlineData("OrigenAjeno", "pertenecientes a otro nutricionista")]
    [InlineData("GrupoInexistente", "grupos de equivalencia que ya no están disponibles")]
    [InlineData("GrupoAjeno", "grupos de equivalencia que ya no están disponibles")]
    [InlineData("GrupoInactivo", "está inactivo")]
    [InlineData("CriterioInvalido", "posee un criterio inválido")]
    [InlineData("MembresiaOrigenInactiva", "ya no pertenecen al mismo grupo")]
    [InlineData("MembresiaDestinoInactiva", "ya no pertenecen al mismo grupo")]
    [InlineData("UnidadIncompatible", "ya no coincide con su unidad base")]
    [InlineData("BaseDestinoInvalida", "no posee una cantidad base válida")]
    [InlineData("CriterioDestinoCero", "No se puede calcular la equivalencia")]
    [InlineData("MismoAlimento", "alternativa de sí mismo")]
    public async Task AplicarAPacienteAsync_CatalogoInvalido_RechazaAplicacion(
        string escenario,
        string mensaje)
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using (var context = bd.CrearContexto())
        {
            var plantilla = await context.PlantillasDietas
                .SingleAsync(p => p.Id == e.PlantillaId);

            var origen = await context.Alimentos
                .SingleAsync(a => a.Id == e.AlimentoOrigenId);

            var destino = await context.Alimentos
                .SingleAsync(a => a.Id == e.AlimentoDestinoId);

            var grupo = await context.GruposEquivalencias
                .SingleAsync(g => g.Id == e.GrupoId);

            var contenido = JsonSerializer
                .Deserialize<PlantillaDietaContenidoDto>(
                    plantilla.ContenidoJson,
                    JsonOptions
                )!;

            var item = contenido.Comidas.Single()
                .Secciones.Single()
                .Opciones.Single()
                .Items.Single();

            var alternativa = item.Alternativas.Single();

            switch (escenario)
            {
                case "OrigenInexistente":
                    item.AlimentoId = int.MaxValue;
                    break;

                case "DestinoInactivo":
                    destino.Activo = false;
                    break;

                case "OrigenAjeno":
                    origen.NutricionistaId = e.NutricionistaAjenoId;
                    break;

                case "GrupoInexistente":
                    alternativa.GrupoEquivalenciaId = int.MaxValue;
                    break;

                case "GrupoAjeno":
                    grupo.NutricionistaId = e.NutricionistaAjenoId;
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

                case "UnidadIncompatible":
                    origen.UnidadBase = UnidadMedida.Mililitros;
                    break;

                case "BaseDestinoInvalida":
                    destino.CantidadBase = 0m;
                    break;

                case "CriterioDestinoCero":
                    destino.Proteinas = 0m;
                    break;

                case "MismoAlimento":
                    alternativa.AlimentoId = e.AlimentoOrigenId;
                    break;

                default:
                    throw new ArgumentException(nameof(escenario));
            }

            plantilla.ContenidoJson = JsonSerializer.Serialize(
                contenido,
                JsonOptions
            );

            await context.SaveChangesAsync();
        }

        await using var consulta = bd.CrearContexto();

        IPlantillaDietaService service =
            new PlantillaDietaService(consulta, new DietaService(consulta));

        var resultado = await service.AplicarAPacienteAsync(
            e.NutricionistaId,
            e.PlantillaId,
            e.PacienteId
        );

        VerificarValidacion(resultado, mensaje);

        Assert.Null(resultado.Datos);

        await using var verificacion = bd.CrearContexto();

        Assert.Equal(1, await verificacion.Dietas.CountAsync());
        Assert.Empty(await verificacion.Comidas.ToListAsync());
        Assert.Equal(3, await verificacion.PlantillasDietas.CountAsync());
    }

    // ==========================================
    // ELIMINACION AUTORIZADA
    // ==========================================

    [Fact]
    public async Task EliminarAsync_PlantillaPropia_EliminaSoloPlantilla()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        IPlantillaDietaService service =
            new PlantillaDietaService(context, new DietaService(context));

        var resultado = await service.EliminarAsync(
            e.NutricionistaId,
            e.PlantillaId
        );

        Assert.True(resultado.Exitoso);
        Assert.True(resultado.Datos);
        Assert.Equal(TipoErrorDieta.Ninguno, resultado.TipoError);

        await using var verificacion = bd.CrearContexto();

        Assert.Equal(2, await verificacion.PlantillasDietas.CountAsync());

        Assert.False(await verificacion.PlantillasDietas
            .AnyAsync(p => p.Id == e.PlantillaId));

        Assert.True(await verificacion.PlantillasDietas
            .AnyAsync(p => p.Id == e.PlantillaAnteriorId));

        Assert.True(await verificacion.PlantillasDietas
            .AnyAsync(p => p.Id == e.PlantillaAjenaId));

        Assert.True(await verificacion.Dietas
            .AnyAsync(d => d.Id == e.DietaId));

        Assert.Equal(2, await verificacion.Alimentos.CountAsync());
        Assert.Equal(1, await verificacion.GruposEquivalencias.CountAsync());
        Assert.Equal(2, await verificacion.EquivalenciasAlimentos.CountAsync());
    }

    // ==========================================
    // ASERCIONES AUXILIARES
    // ==========================================

    private static void VerificarNoEncontrado<T>(
        ResultadoDieta<T> resultado,
        string mensaje)
    {
        Assert.False(resultado.Exitoso);
        Assert.Equal(TipoErrorDieta.NoEncontrado, resultado.TipoError);
        Assert.Equal(mensaje, resultado.Error);
    }

    private static void VerificarValidacion<T>(
        ResultadoDieta<T> resultado,
        string mensaje)
    {
        Assert.False(resultado.Exitoso);
        Assert.Equal(TipoErrorDieta.Validacion, resultado.TipoError);
        Assert.NotNull(resultado.Error);
        Assert.Contains(mensaje, resultado.Error!);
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

        var pacienteAjeno = new Paciente
        {
            Nombre = "Paciente B",
            Apellido = "Prueba",
            UserName = "paciente.b@test.local",
            NormalizedUserName = "PACIENTE.B@TEST.LOCAL",
            Nutricionista = nutricionistaAjeno
        };

        var dieta = new Dieta
        {
            Nombre = "Dieta original",
            Paciente = paciente,
            Version = 1,
            Estado = EstadoDieta.Activa,
            FechaInicio = new DateOnly(2026, 12, 1)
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
            Grasas = 10m,
            Activo = true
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
            Grasas = 5m,
            Activo = true
        };

        var grupo = new GrupoEquivalencia
        {
            Nombre = "Grupo de prueba",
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

        context.AddRange(
            nutricionista,
            nutricionistaAjeno,
            paciente,
            pacienteAjeno,
            dieta,
            categoria,
            origen,
            destino,
            grupo,
            membresiaOrigen,
            membresiaDestino
        );

        await context.SaveChangesAsync();

        var contenido = CrearContenido(
            origen.Id,
            destino.Id,
            grupo.Id
        );

        var plantilla = new PlantillaDieta
        {
            NutricionistaId = nutricionista.Id,
            Nombre = "Plantilla principal",
            Descripcion = "Descripcion de prueba",

            ContenidoJson = JsonSerializer.Serialize(
                contenido,
                JsonOptions
            ),

            FechaCreacion = new DateTime(
                2026, 12, 2, 12, 0, 0,
                DateTimeKind.Utc
            )
        };

        var plantillaAnterior = new PlantillaDieta
        {
            NutricionistaId = nutricionista.Id,
            Nombre = "Plantilla anterior",

            ContenidoJson = JsonSerializer.Serialize(
                new PlantillaDietaContenidoDto(),
                JsonOptions
            ),

            FechaCreacion = new DateTime(
                2026, 12, 1, 12, 0, 0,
                DateTimeKind.Utc
            )
        };

        var plantillaAjena = new PlantillaDieta
        {
            NutricionistaId = nutricionistaAjeno.Id,
            Nombre = "Plantilla ajena",

            ContenidoJson = JsonSerializer.Serialize(
                new PlantillaDietaContenidoDto(),
                JsonOptions
            ),

            FechaCreacion = new DateTime(
                2026, 12, 3, 12, 0, 0,
                DateTimeKind.Utc
            )
        };

        context.PlantillasDietas.AddRange(
            plantillaAnterior,
            plantilla,
            plantillaAjena
        );

        await context.SaveChangesAsync();

        return new EscenarioPrueba(
            nutricionista.Id,
            nutricionistaAjeno.Id,
            paciente.Id,
            pacienteAjeno.Id,
            dieta.Id,
            plantilla.Id,
            plantillaAnterior.Id,
            plantillaAjena.Id,
            origen.Id,
            destino.Id,
            grupo.Id
        );
    }

    private static PlantillaDietaContenidoDto CrearContenido(
        int origenId,
        int destinoId,
        int grupoId)
    {
        return new PlantillaDietaContenidoDto
        {
            ObservacionesGenerales = "Observaciones de dieta",

            ObjetivoCalorias = 2000m,
            ObjetivoProteinas = 150m,
            ObjetivoCarbohidratos = 200m,
            ObjetivoGrasas = 60m,

            Hidratacion = new PlantillaHidratacionDto
            {
                MililitrosDiarios = 2500,
                VasosDiarios = 10
            },

            Suplementacion = new PlantillaSuplementacionDto
            {
                Items = new List<PlantillaItemSuplementacionDto>
                {
                    new PlantillaItemSuplementacionDto
                    {
                        Nombre = "Suplemento de prueba",
                        Cantidad = 5m,
                        Unidad = "Gramos",
                        Orden = 1
                    }
                }
            },

            Comidas = new List<PlantillaComidaDto>
            {
                new PlantillaComidaDto
                {
                    Nombre = "Almuerzo",
                    Tipo = (int)TipoComida.Almuerzo,
                    Orden = 1,

                    ObjetivoCalorias = 500m,
                    ObjetivoProteinas = 30m,

                    Secciones = new List<PlantillaSeccionDto>
                    {
                        new PlantillaSeccionDto
                        {
                            Nombre = "Proteinas",
                            Tipo = (int)TipoSeccionComida.Proteina,
                            Orden = 1,

                            Opciones = new List<PlantillaOpcionDto>
                            {
                                new PlantillaOpcionDto
                                {
                                    Nombre = "Opcion principal",
                                    EsPredeterminada = true,
                                    Orden = 1,

                                    Items = new List<PlantillaItemDto>
                                    {
                                        new PlantillaItemDto
                                        {
                                            AlimentoId = origenId,
                                            Cantidad = 100m,
                                            UnidadMedida = (int)UnidadMedida.Gramos,
                                            Orden = 1,

                                            Alternativas =
                                                new List<PlantillaAlternativaDto>
                                                {
                                                    new PlantillaAlternativaDto
                                                    {
                                                        AlimentoId = destinoId,
                                                        GrupoEquivalenciaId = grupoId,
                                                        Activa = true
                                                    }
                                                }
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            }
        };
    }


    [Fact]
    public async Task ValidacionCompartida_ConservaLimitesDeMenusYContenidoNuevo()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();
        var e = await CrearEscenarioAsync(bd);
        await using var context = bd.CrearContexto();
        var validador = new ValidadorPlantillaDieta(context);
        var contenido = CrearContenido(e.AlimentoOrigenId, e.AlimentoDestinoId, e.GrupoId);
        var dto = new GuardarPlantillaDietaDto { Nombre = "Prueba", Contenido = contenido };
        var comida = contenido.Comidas[0];
        var seccion = comida.Secciones[0];
        var opcion = seccion.Opciones[0];
        var item = opcion.Items[0];
        comida.Orden = opcion.Orden = item.Orden = 0;
        Assert.NotNull(await validador.ValidarPlantillaAsync(e.NutricionistaId, dto));
        seccion.Tipo = (int)TipoSeccionComida.General;
        Assert.Null(await validador.ValidarPlantillaAsync(e.NutricionistaId, dto));
        Assert.NotNull(await validador.ValidarGuardadoAsync(e.NutricionistaId, dto));

        comida.Orden = opcion.Orden = item.Orden = 1;
        item.Cantidad = 99999999.99m;
        Assert.Null(await validador.ValidarPlantillaAsync(e.NutricionistaId, dto));
        Assert.NotNull(await validador.ValidarGuardadoAsync(e.NutricionistaId, dto));
        seccion.Tipo = (int)TipoSeccionComida.Proteina;
        Assert.NotNull(await validador.ValidarPlantillaAsync(e.NutricionistaId, dto));
    }

    [Fact]
    public async Task ValidacionCompartida_SoloPlantillasConservanDestinosInactivosEnAlternativasDesactivadas()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();
        var e = await CrearEscenarioAsync(bd);
        await using var context = bd.CrearContexto();
        var validador = new ValidadorPlantillaDieta(context);
        var contenido = CrearContenido(e.AlimentoOrigenId, e.AlimentoDestinoId, e.GrupoId);
        var dto = new GuardarPlantillaDietaDto { Nombre = "Prueba", Contenido = contenido };
        var alternativa = contenido.Comidas[0].Secciones[0].Opciones[0].Items[0].Alternativas[0];
        var destino = await context.Alimentos.SingleAsync(a => a.Id == e.AlimentoDestinoId);
        destino.Activo = false;
        await context.SaveChangesAsync();
        alternativa.Activa = false;
        Assert.Null(await validador.ValidarPlantillaAsync(e.NutricionistaId, dto));
        Assert.Null(await validador.ValidarAplicacionAsync(e.NutricionistaId, contenido));
        Assert.NotNull(await validador.ValidarGuardadoAsync(e.NutricionistaId, dto));
        alternativa.Activa = true;
        Assert.NotNull(await validador.ValidarPlantillaAsync(e.NutricionistaId, dto));
        Assert.NotNull(await validador.ValidarAplicacionAsync(e.NutricionistaId, contenido));
    }

    [Fact]
    public async Task CrearAsync_ContenidoValido_CreaPlantilla()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        IPlantillaDietaService service =
            new PlantillaDietaService(context, new DietaService(context));

        var dto = new GuardarPlantillaDietaDto
        {
            Nombre = "  Nueva plantilla  ",
            Descripcion = "  Descripcion de prueba  ",
            Contenido = CrearContenido(
                e.AlimentoOrigenId,
                e.AlimentoDestinoId,
                e.GrupoId
            )
        };

        var resultado = await service.CrearAsync(
            e.NutricionistaId,
            dto
        );

        Assert.True(resultado.Exitoso);
        Assert.NotNull(resultado.Datos);

        Assert.Equal("Nueva plantilla", resultado.Datos!.Nombre);
        Assert.Equal("Descripcion de prueba", resultado.Datos.Descripcion);
        Assert.Null(resultado.Datos.FechaActualizacion);

        await using var consulta = bd.CrearContexto();

        var plantilla = await consulta.PlantillasDietas
            .SingleAsync(p => p.Id == resultado.Datos.Id);

        Assert.Equal(e.NutricionistaId, plantilla.NutricionistaId);
        Assert.Equal(4, await consulta.PlantillasDietas.CountAsync());
        Assert.Equal(1, await consulta.Dietas.CountAsync());

        var contenido = JsonSerializer
            .Deserialize<PlantillaDietaContenidoDto>(
                plantilla.ContenidoJson,
                JsonOptions
            );

        Assert.NotNull(contenido);
        Assert.Equal(2000m, contenido!.ObjetivoCalorias);
        Assert.Single(contenido.Comidas);
    }

    [Fact]
    public async Task CrearAsync_ContenidoVacio_PermitePlantillaEditable()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        IPlantillaDietaService service =
            new PlantillaDietaService(context, new DietaService(context));

        var resultado = await service.CrearAsync(
            e.NutricionistaId,
            new GuardarPlantillaDietaDto
            {
                Nombre = "Plantilla vacia",
                Contenido = new PlantillaDietaContenidoDto()
            }
        );

        Assert.True(resultado.Exitoso);
        Assert.NotNull(resultado.Datos);
        Assert.Empty(resultado.Datos!.Contenido.Comidas);
    }

    [Theory]
    [InlineData("NombreVacio")]
    [InlineData("NombreLargo")]
    [InlineData("DescripcionLarga")]
    [InlineData("ContenidoNulo")]
    [InlineData("ComidasNulas")]
    [InlineData("ObjetivoNegativo")]
    [InlineData("CantidadInvalida")]
    [InlineData("OrdenInvalido")]
    [InlineData("AlimentoInexistente")]
    [InlineData("HidratacionInvalida")]
    [InlineData("SuplementacionInvalida")]
    public async Task CrearAsync_DatosInvalidos_NoPersistePlantilla(
        string escenario
    )
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        IPlantillaDietaService service =
            new PlantillaDietaService(context, new DietaService(context));

        var contenido = CrearContenido(
            e.AlimentoOrigenId,
            e.AlimentoDestinoId,
            e.GrupoId
        );

        var dto = new GuardarPlantillaDietaDto
        {
            Nombre = "Plantilla de prueba",
            Contenido = contenido
        };

        var comida = contenido.Comidas.Single();
        var item = comida.Secciones.Single()
            .Opciones.Single()
            .Items.Single();

        switch (escenario)
        {
            case "NombreVacio":
                dto.Nombre = " ";
                break;

            case "NombreLargo":
                dto.Nombre = new string('A', 151);
                break;

            case "DescripcionLarga":
                dto.Descripcion = new string('A', 501);
                break;

            case "ContenidoNulo":
                dto.Contenido = null;
                break;

            case "ComidasNulas":
                contenido.Comidas = null!;
                break;

            case "ObjetivoNegativo":
                contenido.ObjetivoCalorias = -100m;
                break;

            case "CantidadInvalida":
                item.Cantidad = 0m;
                break;

            case "OrdenInvalido":
                comida.Orden = 0;
                break;

            case "AlimentoInexistente":
                item.AlimentoId = int.MaxValue;
                break;

            case "HidratacionInvalida":
                contenido.Hidratacion!.MililitrosDiarios = -1;
                break;

            case "SuplementacionInvalida":
                contenido.Suplementacion!.Items.Single()
                    .Cantidad = -5m;
                break;

            default:
                throw new ArgumentException(nameof(escenario));
        }

        var resultado = await service.CrearAsync(
            e.NutricionistaId,
            dto
        );

        Assert.False(resultado.Exitoso);
        Assert.Equal(TipoErrorDieta.Validacion, resultado.TipoError);
        Assert.Null(resultado.Datos);

        await using var consulta = bd.CrearContexto();

        Assert.Equal(3, await consulta.PlantillasDietas.CountAsync());
        Assert.Equal(1, await consulta.Dietas.CountAsync());
    }

    [Fact]
    public async Task CrearAsync_AlimentosAjenos_RechazaCreacion()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        IPlantillaDietaService service =
            new PlantillaDietaService(context, new DietaService(context));

        var resultado = await service.CrearAsync(
            e.NutricionistaAjenoId,
            new GuardarPlantillaDietaDto
            {
                Nombre = "Plantilla con alimentos ajenos",
                Contenido = CrearContenido(
                    e.AlimentoOrigenId,
                    e.AlimentoDestinoId,
                    e.GrupoId
                )
            }
        );

        Assert.False(resultado.Exitoso);
        Assert.Equal(TipoErrorDieta.Validacion, resultado.TipoError);

        await using var consulta = bd.CrearContexto();

        Assert.Equal(3, await consulta.PlantillasDietas.CountAsync());
    }

    [Fact]
    public async Task ActualizarAsync_PlantillaPropia_ConservaIdentidad()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        var original = await context.PlantillasDietas
            .AsNoTracking()
            .SingleAsync(p => p.Id == e.PlantillaId);

        IPlantillaDietaService service =
            new PlantillaDietaService(context, new DietaService(context));

        var contenido = CrearContenido(
            e.AlimentoOrigenId,
            e.AlimentoDestinoId,
            e.GrupoId
        );

        contenido.ObjetivoCalorias = 2500m;

        var resultado = await service.ActualizarAsync(
            e.NutricionistaId,
            e.PlantillaId,
            new GuardarPlantillaDietaDto
            {
                Nombre = "Plantilla actualizada",
                Contenido = contenido
            }
        );

        Assert.True(resultado.Exitoso);
        Assert.NotNull(resultado.Datos);

        Assert.Equal(original.Id, resultado.Datos!.Id);
        Assert.Equal(original.FechaCreacion, resultado.Datos.FechaCreacion);
        Assert.NotNull(resultado.Datos.FechaActualizacion);
        Assert.Equal(2500m, resultado.Datos.Contenido.ObjetivoCalorias);

        await using var consulta = bd.CrearContexto();

        var actualizada = await consulta.PlantillasDietas
            .SingleAsync(p => p.Id == e.PlantillaId);

        Assert.Equal("Plantilla actualizada", actualizada.Nombre);
        Assert.NotEqual(original.ContenidoJson, actualizada.ContenidoJson);
        Assert.Equal(3, await consulta.PlantillasDietas.CountAsync());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ActualizarAsync_PlantillaNoAutorizada_RechazaSolicitud(
        bool plantillaExiste
    )
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        IPlantillaDietaService service =
            new PlantillaDietaService(context, new DietaService(context));

        var plantillaId = plantillaExiste
            ? e.PlantillaAjenaId
            : int.MaxValue;

        var resultado = await service.ActualizarAsync(
            e.NutricionistaId,
            plantillaId,
            new GuardarPlantillaDietaDto
            {
                Nombre = "Modificacion no autorizada",
                Contenido = new PlantillaDietaContenidoDto()
            }
        );

        Assert.False(resultado.Exitoso);
        Assert.Equal(TipoErrorDieta.NoEncontrado, resultado.TipoError);

        await using var consulta = bd.CrearContexto();

        var ajena = await consulta.PlantillasDietas
            .SingleAsync(p => p.Id == e.PlantillaAjenaId);

        Assert.Equal("Plantilla ajena", ajena.Nombre);
    }

    [Fact]
    public async Task ActualizarAsync_ContenidoInvalido_ConservaOriginal()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        var original = await context.PlantillasDietas
            .AsNoTracking()
            .SingleAsync(p => p.Id == e.PlantillaId);

        IPlantillaDietaService service =
            new PlantillaDietaService(context, new DietaService(context));

        var resultado = await service.ActualizarAsync(
            e.NutricionistaId,
            e.PlantillaId,
            new GuardarPlantillaDietaDto
            {
                Nombre = "Nombre modificado",
                Contenido = new PlantillaDietaContenidoDto
                {
                    ObjetivoCalorias = -100m
                }
            }
        );

        Assert.False(resultado.Exitoso);
        Assert.Equal(TipoErrorDieta.Validacion, resultado.TipoError);

        await using var consulta = bd.CrearContexto();

        var plantilla = await consulta.PlantillasDietas
            .SingleAsync(p => p.Id == e.PlantillaId);

        Assert.Equal(original.Nombre, plantilla.Nombre);
        Assert.Equal(original.ContenidoJson, plantilla.ContenidoJson);
        Assert.Equal(
            original.FechaActualizacion,
            plantilla.FechaActualizacion
        );
    }

    [Fact]
    public async Task DuplicarAsync_PlantillaPropia_GeneraCopiaIndependiente()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        var original = await context.PlantillasDietas
            .AsNoTracking()
            .SingleAsync(p => p.Id == e.PlantillaId);

        IPlantillaDietaService service =
            new PlantillaDietaService(context, new DietaService(context));

        var resultado = await service.DuplicarAsync(
            e.NutricionistaId,
            e.PlantillaId
        );

        Assert.True(resultado.Exitoso);
        Assert.NotNull(resultado.Datos);

        var copia = resultado.Datos!;

        Assert.NotEqual(original.Id, copia.Id);
        Assert.Equal(original.Nombre + " (copia)", copia.Nombre);
        Assert.Null(copia.FechaActualizacion);

        var contenidoOriginal = JsonSerializer
            .Deserialize<PlantillaDietaContenidoDto>(
                original.ContenidoJson,
                JsonOptions
            );

        Assert.Equal(
            JsonSerializer.Serialize(contenidoOriginal, JsonOptions),
            JsonSerializer.Serialize(copia.Contenido, JsonOptions)
        );

        copia.Contenido.ObjetivoCalorias = 3000m;

        var actualizacion = await service.ActualizarAsync(
            e.NutricionistaId,
            copia.Id,
            new GuardarPlantillaDietaDto
            {
                Nombre = "Copia modificada",
                Contenido = copia.Contenido
            }
        );

        Assert.True(actualizacion.Exitoso);

        await using var consulta = bd.CrearContexto();

        var originalPersistida = await consulta.PlantillasDietas
            .SingleAsync(p => p.Id == original.Id);

        Assert.Equal(original.Nombre, originalPersistida.Nombre);
        Assert.Equal(
            original.ContenidoJson,
            originalPersistida.ContenidoJson
        );

        var eliminacion = await service.EliminarAsync(
            e.NutricionistaId,
            copia.Id
        );

        Assert.True(eliminacion.Exitoso);

        await using var verificacion = bd.CrearContexto();

        Assert.True(await verificacion.PlantillasDietas
            .AnyAsync(p => p.Id == original.Id));

        Assert.False(await verificacion.PlantillasDietas
            .AnyAsync(p => p.Id == copia.Id));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DuplicarAsync_PlantillaNoAutorizada_NoGeneraCopia(
        bool plantillaExiste
    )
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        IPlantillaDietaService service =
            new PlantillaDietaService(context, new DietaService(context));

        var resultado = await service.DuplicarAsync(
            e.NutricionistaId,
            plantillaExiste
                ? e.PlantillaAjenaId
                : int.MaxValue
        );

        Assert.False(resultado.Exitoso);
        Assert.Equal(TipoErrorDieta.NoEncontrado, resultado.TipoError);

        await using var consulta = bd.CrearContexto();

        Assert.Equal(3, await consulta.PlantillasDietas.CountAsync());
    }

    [Fact]
    public async Task DuplicarAsync_NombreLargo_RespetaLongitudMaxima()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        var plantilla = await context.PlantillasDietas
            .SingleAsync(p => p.Id == e.PlantillaId);

        plantilla.Nombre = new string('A', 150);

        await context.SaveChangesAsync();

        IPlantillaDietaService service =
            new PlantillaDietaService(context, new DietaService(context));

        var resultado = await service.DuplicarAsync(
            e.NutricionistaId,
            e.PlantillaId
        );

        Assert.True(resultado.Exitoso);
        Assert.NotNull(resultado.Datos);
        Assert.Equal(150, resultado.Datos!.Nombre.Length);
        Assert.EndsWith(" (copia)", resultado.Datos.Nombre);
    }
    [Theory]
    [InlineData("LimiteComidas")]
    [InlineData("LimiteSecciones")]
    [InlineData("LimiteOpciones")]
    [InlineData("LimiteItems")]
    [InlineData("LimiteAlternativas")]
    [InlineData("LimiteSuplementos")]
    [InlineData("PrecisionAlimento")]
    [InlineData("PrecisionSuplemento")]
    [InlineData("PrecisionObjetivoDiario")]
    [InlineData("PrecisionObjetivoComida")]
    public async Task CrearAsync_LimitesYPrecisionInvalidos_RechazaPlantilla(
    string escenario
)
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        IPlantillaDietaService service =
            new PlantillaDietaService(context, new DietaService(context));

        var contenido = CrearContenido(
            e.AlimentoOrigenId,
            e.AlimentoDestinoId,
            e.GrupoId
        );

        var comida = contenido.Comidas.Single();
        var seccion = comida.Secciones.Single();
        var opcion = seccion.Opciones.Single();
        var item = opcion.Items.Single();

        switch (escenario)
        {
            case "LimiteComidas":
                contenido.Comidas =
                    Enumerable.Repeat(comida, 21).ToList();
                break;

            case "LimiteSecciones":
                comida.Secciones =
                    Enumerable.Repeat(seccion, 21).ToList();
                break;

            case "LimiteOpciones":
                seccion.Opciones =
                    Enumerable.Repeat(opcion, 21).ToList();
                break;

            case "LimiteItems":
                opcion.Items =
                    Enumerable.Repeat(item, 51).ToList();
                break;

            case "LimiteAlternativas":
                item.Alternativas =
                    Enumerable.Repeat(
                        item.Alternativas.Single(), 21
                    ).ToList();
                break;

            case "LimiteSuplementos":
                contenido.Suplementacion!.Items =
                    Enumerable.Repeat(
                        contenido.Suplementacion.Items.Single(), 51
                    ).ToList();
                break;

            case "PrecisionAlimento":
                item.Cantidad = 100.123m;
                break;

            case "PrecisionSuplemento":
                contenido.Suplementacion!.Items.Single()
                    .Cantidad = 5.123m;
                break;

            case "PrecisionObjetivoDiario":
                contenido.ObjetivoCalorias = 2000.123m;
                break;

            case "PrecisionObjetivoComida":
                comida.ObjetivoProteinas = 30.123m;
                break;

            default:
                throw new ArgumentException(nameof(escenario));
        }

        var resultado = await service.CrearAsync(
            e.NutricionistaId,
            new GuardarPlantillaDietaDto
            {
                Nombre = "Plantilla invalida",
                Contenido = contenido
            }
        );

        Assert.False(resultado.Exitoso);
        Assert.Equal(TipoErrorDieta.Validacion, resultado.TipoError);
        Assert.Null(resultado.Datos);

        await using var consulta = bd.CrearContexto();

        Assert.Equal(
            3,
            await consulta.PlantillasDietas.CountAsync()
        );
    }
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CrearAsync_PrecisionValida_PersistePlantilla(
    bool suplementoSinCantidad
)
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        IPlantillaDietaService service =
            new PlantillaDietaService(context, new DietaService(context));

        var contenido = CrearContenido(
            e.AlimentoOrigenId,
            e.AlimentoDestinoId,
            e.GrupoId
        );

        contenido.ObjetivoCalorias = 2000.50m;

        var comida = contenido.Comidas.Single();

        comida.ObjetivoProteinas = 30.25m;

        comida.Secciones.Single()
            .Opciones.Single()
            .Items.Single()
            .Cantidad = 125.75m;

        contenido.Suplementacion!.Items.Single().Cantidad =
            suplementoSinCantidad ? null : 5.25m;

        var resultado = await service.CrearAsync(
            e.NutricionistaId,
            new GuardarPlantillaDietaDto
            {
                Nombre = "Plantilla con precision valida",
                Contenido = contenido
            }
        );

        Assert.True(resultado.Exitoso);
        Assert.NotNull(resultado.Datos);

        Assert.Equal(
            2000.50m,
            resultado.Datos!.Contenido.ObjetivoCalorias
        );

        await using var consulta = bd.CrearContexto();

        Assert.Equal(
            4,
            await consulta.PlantillasDietas.CountAsync()
        );
    }

    private sealed record EscenarioPrueba(
        int NutricionistaId,
        int NutricionistaAjenoId,
        int PacienteId,
        int PacienteAjenoId,
        int DietaId,
        int PlantillaId,
        int PlantillaAnteriorId,
        int PlantillaAjenaId,
        int AlimentoOrigenId,
        int AlimentoDestinoId,
        int GrupoId
    );
}
