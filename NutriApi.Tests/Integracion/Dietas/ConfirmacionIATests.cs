using NutriApi.DTOs.Dietas;
using NutriApi.DTOs.PlantillasDietas;
using NutriApi.Services.InteligenciaArtificial;
using NutriApp.Enums;
using NutriApp.Models.InteligenciaArtificial;
using Xunit;

namespace NutriApi.Tests.Integracion.InteligenciaArtificial;

public sealed class ConfirmacionIATests
{
    private static readonly string Hash =
        new string('A', 64);

    private static readonly string HashDistinto =
        new string('B', 64);

    // ==========================================
    // PRIMERA CONFIRMACION
    // ==========================================

    [Fact]
    public void Evaluar_GeneracionValida_PermiteConfirmar()
    {
        var operacion = CrearOperacion();

        var resultado =
            PoliticaConfirmacionIA.Evaluar(
                operacion,

                1,

                10,

                Hash
            );

        Assert.Equal(
            EstadoConfirmacionIA.Nueva,

            resultado.Estado
        );

        Assert.Null(resultado.DietaId);
    }

    // ==========================================
    // CONFIRMACION REPETIDA
    // ==========================================

    [Fact]
    public void Evaluar_ConfirmacionRepetida_DevuelveDieta()
    {
        var operacion = CrearOperacion();

        operacion.DietaConfirmadaId = 125;

        var resultado =
            PoliticaConfirmacionIA.Evaluar(
                operacion,

                1,

                10,

                Hash
            );

        Assert.Equal(
            EstadoConfirmacionIA.Repetida,

            resultado.Estado
        );

        Assert.Equal(125, resultado.DietaId);
    }

    // ==========================================
    // OWNERSHIP
    // ==========================================

    [Theory]
    [InlineData(2, 10)]
    [InlineData(1, 20)]
    public void Evaluar_OperacionAjena_Rechaza(
        int nutricionistaId,

        int pacienteId
    )
    {
        var resultado =
            PoliticaConfirmacionIA.Evaluar(
                CrearOperacion(),

                nutricionistaId,

                pacienteId,

                Hash
            );

        Assert.Equal(
            EstadoConfirmacionIA.NoEncontrada,

            resultado.Estado
        );
    }

    [Fact]
    public void Evaluar_OperacionInexistente_Rechaza()
    {
        var resultado =
            PoliticaConfirmacionIA.Evaluar(
                null,

                1,

                10,

                Hash
            );

        Assert.Equal(
            EstadoConfirmacionIA.NoEncontrada,

            resultado.Estado
        );
    }

    // ==========================================
    // ESTADOS INVALIDOS
    // ==========================================

    [Theory]
    [InlineData(EstadoOperacionGeneracionIA.Reservada)]
    [InlineData(EstadoOperacionGeneracionIA.Fallida)]
    [InlineData(EstadoOperacionGeneracionIA.Incierta)]
    public void Evaluar_GeneracionNoCompletada_Rechaza(
        EstadoOperacionGeneracionIA estado
    )
    {
        var operacion = CrearOperacion();

        operacion.Estado = estado;

        var resultado =
            PoliticaConfirmacionIA.Evaluar(
                operacion,

                1,

                10,

                Hash
            );

        Assert.Equal(
            EstadoConfirmacionIA.Conflicto,

            resultado.Estado
        );
    }

    // ==========================================
    // INTEGRIDAD
    // ==========================================

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Evaluar_PropuestaModificada_Rechaza(
        bool confirmada
    )
    {
        var operacion = CrearOperacion();

        if (confirmada)
        {
            operacion.DietaConfirmadaId = 125;
        }

        var resultado =
            PoliticaConfirmacionIA.Evaluar(
                operacion,

                1,

                10,

                HashDistinto
            );

        Assert.Equal(
            EstadoConfirmacionIA.Conflicto,

            resultado.Estado
        );
    }

    [Fact]
    public void Evaluar_SinHuellaCatalogo_Rechaza()
    {
        var operacion = CrearOperacion();

        operacion.HashCatalogo = null;

        var resultado =
            PoliticaConfirmacionIA.Evaluar(
                operacion,

                1,

                10,

                Hash
            );

        Assert.Equal(
            EstadoConfirmacionIA.Conflicto,

            resultado.Estado
        );
    }

    // ==========================================
    // NORMALIZACION DECIMAL
    // ==========================================

    [Fact]
    public void CalcularPropuesta_DecimalesEquivalentes_MismoHash()
    {
        var dieta1 = CrearDieta(150m);

        var dieta2 = CrearDieta(150.00m);

        var hash1 =
            HuellaConfirmacionIA.CalcularPropuesta(
                dieta1
            );

        var hash2 =
            HuellaConfirmacionIA.CalcularPropuesta(
                dieta2
            );

        Assert.Equal(hash1, hash2);

        Assert.Equal(64, hash1.Length);
    }

    [Fact]
    public void CalcularPropuesta_CantidadModificada_CambiaHash()
    {
        var dieta1 = CrearDieta(150m);

        var dieta2 = CrearDieta(151m);

        Assert.NotEqual(
            HuellaConfirmacionIA.CalcularPropuesta(
                dieta1
            ),

            HuellaConfirmacionIA.CalcularPropuesta(
                dieta2
            )
        );
    }

    // ==========================================
    // HUELLA DEL CATALOGO
    // ==========================================

    [Fact]
    public void CalcularCatalogo_ReferenciaDistinta_MismoHash()
    {
        var dieta = CrearDieta(150m);

        var alimento = CrearAlimento();

        var contexto1 = new ContextoNutricionalIA(
            [alimento]
        );

        var contexto2 = new ContextoNutricionalIA(
            [
                alimento with
                {
                    Referencia = "A020",

                    EsObligatorio = true
                }
            ]
        );

        var hash1 =
            HuellaConfirmacionIA.CalcularCatalogo(
                dieta,

                contexto1
            );

        var hash2 =
            HuellaConfirmacionIA.CalcularCatalogo(
                dieta,

                contexto2
            );

        Assert.NotNull(hash1);

        Assert.Equal(hash1, hash2);
    }

    [Theory]
    [InlineData("Calorias")]
    [InlineData("Proteinas")]
    [InlineData("CantidadBase")]
    [InlineData("Unidad")]
    [InlineData("Nombre")]
    public void CalcularCatalogo_AlimentoModificado_CambiaHash(
        string cambio
    )
    {
        var dieta = CrearDieta(150m);

        var alimento = CrearAlimento();

        var modificado = cambio switch
        {
            "Calorias" =>
                alimento with
                {
                    Calorias = 500m
                },

            "Proteinas" =>
                alimento with
                {
                    Proteinas = 40m
                },

            "CantidadBase" =>
                alimento with
                {
                    CantidadBase = 200m
                },

            "Unidad" =>
                alimento with
                {
                    UnidadBase = UnidadMedida.Unidad
                },

            "Nombre" =>
                alimento with
                {
                    Nombre = "Otro alimento"
                },

            _ => throw new ArgumentException(
                nameof(cambio)
            )
        };

        var original =
            HuellaConfirmacionIA.CalcularCatalogo(
                dieta,

                new ContextoNutricionalIA(
                    [alimento]
                )
            );

        var nuevo =
            HuellaConfirmacionIA.CalcularCatalogo(
                dieta,

                new ContextoNutricionalIA(
                    [modificado]
                )
            );

        Assert.NotNull(original);

        Assert.NotNull(nuevo);

        Assert.NotEqual(original, nuevo);
    }

    [Fact]
    public void CalcularCatalogo_AlimentoAusente_Rechaza()
    {
        var resultado =
            HuellaConfirmacionIA.CalcularCatalogo(
                CrearDieta(150m),

                new ContextoNutricionalIA([])
            );

        Assert.Null(resultado);
    }

    // ==========================================
    // DATOS DE PRUEBA
    // ==========================================

    private static OperacionGeneracionIA CrearOperacion()
    {
        return new OperacionGeneracionIA
        {
            Id = Guid.NewGuid(),

            NutricionistaId = 1,

            PacienteId = 10,

            Estado =
                EstadoOperacionGeneracionIA.Completada,

            HashPropuesta = Hash,

            HashCatalogo = Hash
        };
    }

    private static AlimentoContextoIA CrearAlimento()
    {
        return new AlimentoContextoIA(
            "A001",

            1,

            1,

            "Arroz",

            100m,

            UnidadMedida.Gramos,

            350m,

            7m,

            78m,

            1m,

            false
        );
    }

    private static CrearDietaDesdeContenidoDto CrearDieta(
        decimal cantidad
    )
    {
        return new CrearDietaDesdeContenidoDto
        {
            Nombre = "Dieta de prueba",

            FechaInicio =
                new DateOnly(2026, 12, 13),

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
                                        Nombre = "Menú 1",

                                        Orden = 1,

                                        EsPredeterminada = true,

                                        Items =
                                        [
                                            new PlantillaItemDto
                                            {
                                                AlimentoId = 1,

                                                Cantidad = cantidad,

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
}