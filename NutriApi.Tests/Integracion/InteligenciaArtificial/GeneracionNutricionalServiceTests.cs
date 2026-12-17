using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NutriApi.DTOs.Dietas;
using NutriApi.DTOs.InteligenciaArtificial;
using NutriApi.Services.Dietas;
using NutriApi.Services.InteligenciaArtificial;
using NutriApi.Services.PlantillasDietas;
using NutriApi.Tests.Infraestructura;
using NutriApp.Data;
using NutriApp.Enums;
using NutriApp.Models.Alimentos;
using NutriApp.Models.Usuarios;
using Xunit;

namespace NutriApi.Tests.Integracion.InteligenciaArtificial;

[Trait("Categoria", "Integracion")]
public sealed class GeneracionNutricionalServiceTests
{
    private const string JsonValido = """
        {
            "versionFormato": 1,
            "comidas": [
                {
                    "tipo": 3,
                    "menus": [
                        {
                            "alimentos": [
                                {
                                    "referencia": "A001",
                                    "cantidad": 150
                                }
                            ]
                        },
                        {
                            "alimentos": [
                                {
                                    "referencia": "A001",
                                    "cantidad": 200
                                }
                            ]
                        }
                    ]
                }
            ]
        }
        """;

    // ==========================================
    // GENERACION EXITOSA
    // ==========================================

    [Fact]
    public async Task GenerarAsync_RespuestaValida_NoPersiste()
    {
        await using var bd =
            await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        var proveedor = CrearProveedor(JsonValido);

        var service = CrearServicio(
            context,
            proveedor
        );

        var resultado = await service.GenerarAsync(
            e.NutricionistaId,

            e.PacienteId,

            CrearDto(e)
        );

        Assert.True(
            resultado.Exitoso,
            resultado.Error
        );

        Assert.Equal(1, proveedor.Llamadas);

        Assert.Equal(
            e.PacienteId,
            resultado.Propuesta!.PacienteId
        );

        Assert.True(
            resultado.Propuesta.RequiereRevisionProfesional
        );

        var dieta = resultado.Propuesta.Dieta;

        var comida = Assert.Single(
            dieta.Contenido!.Comidas
        );

        var seccion = Assert.Single(
            comida.Secciones
        );

        Assert.Equal(
            2,
            seccion.Opciones.Count
        );

        var primerMenu = seccion.Opciones[0];

        var segundoMenu = seccion.Opciones[1];

        Assert.True(primerMenu.EsPredeterminada);

        Assert.False(segundoMenu.EsPredeterminada);

        var primerItem = Assert.Single(
            primerMenu.Items
        );

        Assert.Equal(
            e.AlimentoId,
            primerItem.AlimentoId
        );

        Assert.Equal(
            150m,
            primerItem.Cantidad
        );

        Assert.Equal(
            (int)UnidadMedida.Gramos,
            primerItem.UnidadMedida
        );

        Assert.Empty(primerItem.Alternativas);

        Assert.Equal(100, resultado.TokensEntrada);

        Assert.Equal(50, resultado.TokensSalida);

        Assert.Equal((int)TipoSeccionComida.General, seccion.Tipo);
        var borrador = new GuardarDietaEditorDto(
            dieta.Nombre, dieta.Descripcion, dieta.FechaInicio, dieta.FechaFin,
            dieta.Contenido.ObservacionesGenerales, null,
            [
                new GuardarComidaEditorDto(null, ((TipoComida)comida.Tipo).ToString(), comida.Nombre,
                    comida.Orden, comida.Observaciones, null,
                    seccion.Opciones.Select(o => new GuardarMenuEditorDto(
                        null, o.Nombre, o.Orden, o.EsPredeterminada, o.Observaciones,
                        o.Items.Select(i => new GuardarItemMenuEditorDto(
                            null, i.AlimentoId, i.Cantidad, ((UnidadMedida)i.UnidadMedida).ToString(), i.Orden, i.Indicaciones
                        )).ToArray()
                    )).ToArray())
            ],
            null
        );
        var previa = await new DietaService(context).PrevisualizarEditorAsync(
            e.NutricionistaId, e.PacienteId, null, borrador
        );
        Assert.NotNull(previa.Datos);
        Assert.Equivalent(resultado.Propuesta.Evaluacion.TotalesPredeterminados, previa.Datos.Totales, strict: true);
        var menusPrevisualizados = Assert.Single(previa.Datos.Comidas).Menus;
        Assert.Equal(2, menusPrevisualizados.Count);
        for (var indice = 0; indice < menusPrevisualizados.Count; indice++)
        {
            Assert.Equivalent(
                resultado.Propuesta.Evaluacion.Menus[indice].Totales,
                menusPrevisualizados[indice].Totales,
                strict: true
            );
        }

        await VerificarSinPersistenciaAsync(context);
    }

    // ==========================================
    // AISLAMIENTO DEL PACIENTE
    // ==========================================

    [Fact]
    public async Task GenerarAsync_PacienteAjeno_NoInvocaProveedor()
    {
        await using var bd =
            await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        var proveedor = CrearProveedor(JsonValido);

        var service = CrearServicio(
            context,
            proveedor
        );

        var resultado = await service.GenerarAsync(
            e.NutricionistaId,

            e.PacienteAjenoId,

            CrearDto(e)
        );

        Assert.Equal(
            EstadoGeneracionIA.PacienteNoEncontrado,

            resultado.Estado
        );

        Assert.Equal(0, proveedor.Llamadas);

        Assert.Null(resultado.Propuesta);

        await VerificarSinPersistenciaAsync(context);
    }

    // ==========================================
    // SOLICITUDES INVALIDAS
    // ==========================================

    [Theory]
    [InlineData("Calorias")]
    [InlineData("ComidasDuplicadas")]
    [InlineData("ComidaInexistente")]
    [InlineData("Opciones")]
    [InlineData("Fecha")]
    [InlineData("MacroNegativo")]
    public async Task GenerarAsync_SolicitudInvalida_NoInvocaProveedor(
        string caso
    )
    {
        await using var bd =
            await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        var proveedor = CrearProveedor(JsonValido);

        var service = CrearServicio(
            context,
            proveedor
        );

        var dto = CrearDto(e);

        switch (caso)
        {
            case "Calorias":

                dto.ObjetivoCalorias = 0;

                break;

            case "ComidasDuplicadas":

                dto.TiposComida = [3, 3];

                break;

            case "ComidaInexistente":

                dto.TiposComida = [999];

                break;

            case "Opciones":

                dto.OpcionesPorComida = 4;

                break;

            case "Fecha":

                dto.FechaInicio = default;

                break;

            case "MacroNegativo":

                dto.ObjetivoProteinas = -10m;

                break;
        }

        var resultado = await service.GenerarAsync(
            e.NutricionistaId,

            e.PacienteId,

            dto
        );

        Assert.Equal(
            EstadoGeneracionIA.SolicitudInvalida,

            resultado.Estado
        );

        Assert.Equal(0, proveedor.Llamadas);

        Assert.Null(resultado.Propuesta);

        await VerificarSinPersistenciaAsync(context);
    }

    // ==========================================
    // CONTEXTO INVALIDO
    // ==========================================

    [Fact]
    public async Task GenerarAsync_AlimentoInexistente_NoInvocaProveedor()
    {
        await using var bd =
            await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        var proveedor = CrearProveedor(JsonValido);

        var service = CrearServicio(
            context,
            proveedor
        );

        var dto = CrearDto(e);

        dto.AlimentosPermitidosIds = [int.MaxValue];

        var resultado = await service.GenerarAsync(
            e.NutricionistaId,

            e.PacienteId,

            dto
        );

        Assert.Equal(
            EstadoGeneracionIA.ContextoInvalido,

            resultado.Estado
        );

        Assert.Equal(0, proveedor.Llamadas);

        await VerificarSinPersistenciaAsync(context);
    }

    // ==========================================
    // RESPUESTAS INVALIDAS
    // ==========================================

    [Theory]
    [InlineData("JsonRoto")]
    [InlineData("ReferenciaInventada")]
    [InlineData("CantidadNegativa")]
    [InlineData("CantidadExcesiva")]
    [InlineData("Precision")]
    [InlineData("ComidaIncorrecta")]
    [InlineData("VersionIncorrecta")]
    [InlineData("PropiedadExtra")]
    [InlineData("PropiedadDuplicada")]
    [InlineData("SinMenus")]
    [InlineData("MenuVacio")]
    [InlineData("AlimentoDuplicado")]
    public async Task GenerarAsync_RespuestaInvalida_NoPersiste(
        string caso
    )
    {
        await using var bd =
            await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        var json = caso switch
        {
            "JsonRoto" => "{",

            "ReferenciaInventada" =>
                JsonValido.Replace(
                    "A001",
                    "A999"
                ),

            "CantidadNegativa" =>
                JsonValido.Replace(
                    "150",
                    "-150"
                ),

            "CantidadExcesiva" =>
                JsonValido.Replace(
                    "150",
                    "5000"
                ),

            "Precision" =>
                JsonValido.Replace(
                    "150",
                    "150.123"
                ),

            "ComidaIncorrecta" =>
                JsonValido.Replace(
                    "\"tipo\": 3",
                    "\"tipo\": 5"
                ),

            "VersionIncorrecta" =>
                JsonValido.Replace(
                    "\"versionFormato\": 1",
                    "\"versionFormato\": 2"
                ),

            "PropiedadExtra" =>
                JsonValido.Replace(
                    "\"versionFormato\": 1",
                    "\"versionFormato\": 1, \"pacienteId\": 99"
                ),

            "PropiedadDuplicada" =>
                JsonValido.Replace(
                    "\"versionFormato\": 1",
                    "\"versionFormato\": 1, \"versionFormato\": 1"
                ),

            "SinMenus" => """
                {
                    "versionFormato": 1,
                    "comidas": [
                        {
                            "tipo": 3,
                            "menus": []
                        }
                    ]
                }
                """,

            "MenuVacio" => """
                {
                    "versionFormato": 1,
                    "comidas": [
                        {
                            "tipo": 3,
                            "menus": [
                                {
                                    "alimentos": []
                                },
                                {
                                    "alimentos": [
                                        {
                                            "referencia": "A001",
                                            "cantidad": 100
                                        }
                                    ]
                                }
                            ]
                        }
                    ]
                }
                """,

            "AlimentoDuplicado" => """
                {
                    "versionFormato": 1,
                    "comidas": [
                        {
                            "tipo": 3,
                            "menus": [
                                {
                                    "alimentos": [
                                        {
                                            "referencia": "A001",
                                            "cantidad": 100
                                        },
                                        {
                                            "referencia": "A001",
                                            "cantidad": 50
                                        }
                                    ]
                                },
                                {
                                    "alimentos": [
                                        {
                                            "referencia": "A001",
                                            "cantidad": 200
                                        }
                                    ]
                                }
                            ]
                        }
                    ]
                }
                """,

            _ => throw new ArgumentException(
                nameof(caso)
            )
        };

        var proveedor = CrearProveedor(json);

        var service = CrearServicio(
            context,
            proveedor
        );

        var resultado = await service.GenerarAsync(
            e.NutricionistaId,

            e.PacienteId,

            CrearDto(e)
        );

        Assert.Equal(
            EstadoGeneracionIA.RespuestaInvalida,

            resultado.Estado
        );

        Assert.Equal(1, proveedor.Llamadas);

        Assert.Null(resultado.Propuesta);

        Assert.Equal(100, resultado.TokensEntrada);

        Assert.Equal(50, resultado.TokensSalida);

        await VerificarSinPersistenciaAsync(context);
    }

    // ==========================================
    // ALIMENTOS OBLIGATORIOS
    // ==========================================

    [Fact]
    public async Task GenerarAsync_ObligatorioOmitidoEnMenu_Rechaza()
    {
        await using var bd =
            await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        const string json = """
            {
                "versionFormato": 1,
                "comidas": [
                    {
                        "tipo": 3,
                        "menus": [
                            {
                                "alimentos": [
                                    {
                                        "referencia": "A001",
                                        "cantidad": 150
                                    }
                                ]
                            },
                            {
                                "alimentos": [
                                    {
                                        "referencia": "A002",
                                        "cantidad": 200
                                    }
                                ]
                            }
                        ]
                    }
                ]
            }
            """;

        var proveedor = CrearProveedor(json);

        var service = CrearServicio(
            context,
            proveedor
        );

        var dto = CrearDto(e);

        dto.AlimentosPermitidosIds =
        [
            e.AlimentoId,
            e.SegundoAlimentoId
        ];

        dto.AlimentosObligatoriosIds =
        [
            e.AlimentoId
        ];

        var resultado = await service.GenerarAsync(
            e.NutricionistaId,

            e.PacienteId,

            dto
        );

        Assert.Equal(
            EstadoGeneracionIA.RespuestaInvalida,

            resultado.Estado
        );

        Assert.Null(resultado.Propuesta);

        await VerificarSinPersistenciaAsync(context);
    }

    // ==========================================
    // ERRORES DEL PROVEEDOR
    // ==========================================

    [Theory]
    [InlineData(
        EstadoProveedorIA.Deshabilitado,
        EstadoGeneracionIA.Deshabilitada
    )]
    [InlineData(
        EstadoProveedorIA.LimiteAlcanzado,
        EstadoGeneracionIA.LimiteAlcanzado
    )]
    [InlineData(
        EstadoProveedorIA.Timeout,
        EstadoGeneracionIA.Timeout
    )]
    [InlineData(
        EstadoProveedorIA.ProveedorNoDisponible,
        EstadoGeneracionIA.ProveedorNoDisponible
    )]
    public async Task GenerarAsync_ErrorProveedor_MapeaEstado(
        EstadoProveedorIA estadoProveedor,

        EstadoGeneracionIA estadoEsperado
    )
    {
        await using var bd =
            await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        var proveedor = new ProveedorPrueba(
            new ResultadoProveedorIA(
                estadoProveedor
            )
        );

        var service = CrearServicio(
            context,
            proveedor
        );

        var resultado = await service.GenerarAsync(
            e.NutricionistaId,

            e.PacienteId,

            CrearDto(e)
        );

        Assert.Equal(
            estadoEsperado,

            resultado.Estado
        );

        Assert.Equal(1, proveedor.Llamadas);

        Assert.Null(resultado.Propuesta);

        await VerificarSinPersistenciaAsync(context);
    }

    // ==========================================
    // PRIVACIDAD
    // ==========================================

    [Fact]
    public async Task GenerarAsync_NoEnviaDatosDelPaciente()
    {
        await using var bd =
            await BaseDatosPruebas.CrearAsync();

        var e = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        var proveedor = CrearProveedor(JsonValido);

        var service = CrearServicio(
            context,
            proveedor
        );

        var dto = CrearDto(e);

        dto.Nombre = "NOMBRE_PRIVADO_DIETA";

        dto.Descripcion = "OBSERVACION_PRIVADA_DIETA";

        var resultado = await service.GenerarAsync(
            e.NutricionistaId,

            e.PacienteId,

            dto
        );

        Assert.True(
            resultado.Exitoso,

            resultado.Error
        );

        var solicitud = proveedor.UltimaSolicitud!;

        Assert.DoesNotContain(
            "NOMBRE_PRIVADO_DIETA",
            solicitud.Contexto
        );

        Assert.DoesNotContain(
            "OBSERVACION_PRIVADA_DIETA",
            solicitud.Contexto
        );

        Assert.DoesNotContain(
            "PACIENTE_PRIVADO",
            solicitud.Contexto
        );

        using var documento = JsonDocument.Parse(
            solicitud.Contexto
        );

        var raiz = documento.RootElement;

        Assert.False(
            raiz.TryGetProperty("pacienteId", out _)
        );

        Assert.False(
            raiz.TryGetProperty("nutricionistaId", out _)
        );

        Assert.False(
            raiz.TryGetProperty("fechaInicio", out _)
        );

        foreach (var alimento in raiz
            .GetProperty("alimentos")
            .EnumerateArray())
        {
            Assert.False(
                alimento.TryGetProperty(
                    "alimentoId",
                    out _
                )
            );

            Assert.False(
                alimento.TryGetProperty(
                    "categoriaId",
                    out _
                )
            );
        }

        await VerificarSinPersistenciaAsync(context);
    }

    // ==========================================
    // CANCELACION
    // ==========================================

    [Fact]
    public async Task GenerarAsync_Cancelada_NoInvocaProveedor()
    {
        await using var bd =
            await BaseDatosPruebas.CrearAsync();

        await using var context = bd.CrearContexto();

        var proveedor = CrearProveedor(JsonValido);

        var service = CrearServicio(
            context,
            proveedor
        );

        using var cts =
            new CancellationTokenSource();

        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => service.GenerarAsync(
                1,

                1,

                new GenerarDietaIADto(),

                cts.Token
            )
        );

        Assert.Equal(0, proveedor.Llamadas);
    }

    // ==========================================
    // CREAR SERVICIO
    // ==========================================

    private static GeneracionNutricionalService CrearServicio(
        NutriAppDbContext context,

        IProveedorIA proveedor
    )
    {
        return new GeneracionNutricionalService(
            context,

            new ConstructorContextoNutricional(
                context
            ),

            proveedor,

            new ValidadorPlantillaDieta(
                context
            )
        );
    }

    // ==========================================
    // SOLICITUD DE PRUEBA
    // ==========================================

    private static GenerarDietaIADto CrearDto(
        Escenario e
    )
    {
        return new GenerarDietaIADto
        {
            Nombre = "Dieta de prueba",

            FechaInicio = new DateOnly(
                2026,
                12,
                13
            ),

            ObjetivoCalorias = 2500m,

            ObjetivoProteinas = 180m,

            ObjetivoCarbohidratos = 310m,

            ObjetivoGrasas = 60m,

            TiposComida =
            [
                (int)TipoComida.Almuerzo
            ],

            OpcionesPorComida = 2,

            AlimentosPermitidosIds =
            [
                e.AlimentoId
            ]
        };
    }

    // ==========================================
    // VERIFICAR AUSENCIA DE PERSISTENCIA
    // ==========================================

    private static async Task VerificarSinPersistenciaAsync(
        NutriAppDbContext context
    )
    {
        Assert.False(
            context.ChangeTracker.HasChanges()
        );

        Assert.Equal(
            0,
            await context.Dietas.CountAsync()
        );

        Assert.Equal(
            0,
            await context.PlantillasDietas.CountAsync()
        );

        Assert.Equal(
            0,
            await context.Comidas.CountAsync()
        );

        Assert.Equal(
            0,
            await context.SeccionesComidas.CountAsync()
        );

        Assert.Equal(
            0,
            await context.OpcionesSeccionesComidas.CountAsync()
        );

        Assert.Equal(
            0,
            await context.ItemsOpcionesComidas.CountAsync()
        );
    }

    // ==========================================
    // PROVEEDOR SIMULADO
    // ==========================================

    private static ProveedorPrueba CrearProveedor(
        string json
    )
    {
        return new ProveedorPrueba(
            new ResultadoProveedorIA(
                EstadoProveedorIA.Exito,

                json,

                TokensEntrada: 100,

                TokensSalida: 50
            )
        );
    }

    private sealed class ProveedorPrueba : IProveedorIA
    {
        private readonly ResultadoProveedorIA _resultado;

        public int Llamadas { get; private set; }

        public SolicitudProveedorIA? UltimaSolicitud
        {
            get;
            private set;
        }

        public ProveedorPrueba(
            ResultadoProveedorIA resultado
        )
        {
            _resultado = resultado;
        }

        public Task<ResultadoProveedorIA> GenerarAsync(
            SolicitudProveedorIA solicitud,

            CancellationToken cancellationToken = default
        )
        {
            cancellationToken.ThrowIfCancellationRequested();

            Llamadas++;

            UltimaSolicitud = solicitud;

            return Task.FromResult(
                _resultado
            );
        }
    }

    // ==========================================
    // CREAR ESCENARIO
    // ==========================================

    private static async Task<Escenario> CrearEscenarioAsync(
        BaseDatosPruebas bd
    )
    {
        await using var context = bd.CrearContexto();

        var nutricionista = new Nutricionista
        {
            Nombre = "Nutricionista",

            Apellido = "Prueba",

            UserName = "nutri@test.local",

            NormalizedUserName = "NUTRI@TEST.LOCAL"
        };

        var nutricionistaAjeno = new Nutricionista
        {
            Nombre = "Nutricionista ajeno",

            Apellido = "Prueba",

            UserName = "ajeno@test.local",

            NormalizedUserName = "AJENO@TEST.LOCAL"
        };

        var paciente = new Paciente
        {
            Nombre = "PACIENTE_PRIVADO",

            Apellido = "Prueba",

            UserName = "paciente@test.local",

            NormalizedUserName = "PACIENTE@TEST.LOCAL",

            Nutricionista = nutricionista
        };

        var pacienteAjeno = new Paciente
        {
            Nombre = "Paciente ajeno",

            Apellido = "Prueba",

            UserName = "paciente.ajeno@test.local",

            NormalizedUserName =
                "PACIENTE.AJENO@TEST.LOCAL",

            Nutricionista = nutricionistaAjeno
        };

        var categoria = new CategoriaAlimento
        {
            Nombre = "Alimentos",

            Nutricionista = nutricionista,

            Activa = true
        };

        var alimento = new Alimento
        {
            Nombre = "Arroz",

            Nutricionista = nutricionista,

            Categoria = categoria,

            CantidadBase = 100m,

            UnidadBase = UnidadMedida.Gramos,

            Calorias = 350m,

            Proteinas = 7m,

            Carbohidratos = 78m,

            Grasas = 1m,

            Activo = true
        };

        var segundoAlimento = new Alimento
        {
            Nombre = "Pollo",

            Nutricionista = nutricionista,

            Categoria = categoria,

            CantidadBase = 100m,

            UnidadBase = UnidadMedida.Gramos,

            Calorias = 165m,

            Proteinas = 31m,

            Carbohidratos = 0m,

            Grasas = 3.6m,

            Activo = true
        };

        context.AddRange(
            nutricionista,

            nutricionistaAjeno,

            paciente,

            pacienteAjeno,

            categoria,

            alimento,

            segundoAlimento
        );

        await context.SaveChangesAsync();

        return new Escenario(
            nutricionista.Id,

            paciente.Id,

            pacienteAjeno.Id,

            alimento.Id,

            segundoAlimento.Id
        );
    }

    private sealed record Escenario(
        int NutricionistaId,

        int PacienteId,

        int PacienteAjenoId,

        int AlimentoId,

        int SegundoAlimentoId
    );
}
