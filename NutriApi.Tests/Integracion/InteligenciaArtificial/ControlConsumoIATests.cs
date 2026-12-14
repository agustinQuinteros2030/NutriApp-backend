using NutriApi.Configuracion;
using NutriApi.DTOs.InteligenciaArtificial;
using NutriApi.Services.InteligenciaArtificial;
using Xunit;

namespace NutriApi.Tests.Integracion.InteligenciaArtificial;

public sealed class ControlConsumoIATests
{
    // ==========================================
    // RESERVAS Y LIMITES
    // ==========================================

    [Theory]

    // Dentro de todos los limites.

    [InlineData(
        0, 0, 0, 0, false,
        EstadoReservaConsumoIA.Aceptada
    )]

    [InlineData(
        4, 29, 19, 299, false,
        EstadoReservaConsumoIA.Aceptada
    )]

    // Limite diario individual.

    [InlineData(
        5, 10, 10, 50, false,
        EstadoReservaConsumoIA.LimiteAlcanzado
    )]

    // Limite mensual individual.

    [InlineData(
        1, 30, 10, 50, false,
        EstadoReservaConsumoIA.LimiteAlcanzado
    )]

    // Limite diario global.

    [InlineData(
        1, 10, 20, 100, false,
        EstadoReservaConsumoIA.LimiteAlcanzado
    )]

    // Limite mensual global.

    [InlineData(
        1, 10, 10, 300, false,
        EstadoReservaConsumoIA.LimiteAlcanzado
    )]

    // Generacion simultanea.

    [InlineData(
        1, 10, 10, 50, true,
        EstadoReservaConsumoIA.GeneracionEnCurso
    )]

    public void Evaluar_Contadores_RespetaLimites(
        int diarioNutricionista,

        int mensualNutricionista,

        int diarioGlobal,

        int mensualGlobal,

        bool enCurso,

        EstadoReservaConsumoIA esperado
    )
    {
        var opciones =
            new ControlConsumoIAOpciones();

        var contadores =
            new ContadoresConsumoIA(
                diarioNutricionista,

                mensualNutricionista,

                diarioGlobal,

                mensualGlobal,

                enCurso
            );

        var resultado =
            PoliticaConsumoIA.Evaluar(
                contadores,

                opciones
            );

        Assert.Equal(
            esperado,

            resultado
        );
    }

    // ==========================================
    // CONFIGURACION INVALIDA
    // ==========================================

    [Fact]
    public void Evaluar_ConfiguracionInvalida_Rechaza()
    {
        var opciones =
            new ControlConsumoIAOpciones
            {
                LimiteDiarioNutricionista = 0
            };

        var contadores =
            new ContadoresConsumoIA(
                0,

                0,

                0,

                0,

                false
            );

        var resultado =
            PoliticaConsumoIA.Evaluar(
                contadores,

                opciones
            );

        Assert.Equal(
            EstadoReservaConsumoIA.NoDisponible,

            resultado
        );
    }

    [Fact]
    public void Opciones_LimiteDiarioMayorAlMensual_Invalida()
    {
        var opciones =
            new ControlConsumoIAOpciones
            {
                LimiteDiarioNutricionista = 10,

                LimiteMensualNutricionista = 5
            };

        Assert.False(
            opciones.EsValida()
        );
    }

    // ==========================================
    // HASH DETERMINISTA
    // ==========================================

    [Fact]
    public void CalcularHash_MismaSolicitud_MismoResultado()
    {
        var dto1 = CrearDto();

        var dto2 = CrearDto();

        var hash1 =
            GeneracionNutricionalProtegidaService
                .CalcularHashSolicitud(
                    1,

                    dto1
                );

        var hash2 =
            GeneracionNutricionalProtegidaService
                .CalcularHashSolicitud(
                    1,

                    dto2
                );

        Assert.Equal(
            hash1,

            hash2
        );

        Assert.Equal(
            64,

            hash1.Length
        );
    }

    // ==========================================
    // AISLAMIENTO DEL PACIENTE
    // ==========================================

    [Fact]
    public void CalcularHash_DiferentePaciente_DiferenteResultado()
    {
        var dto = CrearDto();

        var hash1 =
            GeneracionNutricionalProtegidaService
                .CalcularHashSolicitud(
                    1,

                    dto
                );

        var hash2 =
            GeneracionNutricionalProtegidaService
                .CalcularHashSolicitud(
                    2,

                    dto
                );

        Assert.NotEqual(
            hash1,

            hash2
        );
    }

    // ==========================================
    // MODIFICACIONES EN LA SOLICITUD
    // ==========================================

    [Theory]
    [InlineData("Calorias")]
    [InlineData("Alimentos")]
    [InlineData("Comidas")]
    [InlineData("Menus")]
    [InlineData("Nombre")]
    public void CalcularHash_ContenidoModificado_CambiaResultado(
        string cambio
    )
    {
        var dto = CrearDto();

        var original =
            GeneracionNutricionalProtegidaService
                .CalcularHashSolicitud(
                    1,

                    dto
                );

        switch (cambio)
        {
            case "Calorias":

                dto.ObjetivoCalorias = 3000m;

                break;

            case "Alimentos":

                dto.AlimentosPermitidosIds =
                    [1, 2, 3];

                break;

            case "Comidas":

                dto.TiposComida =
                    [1, 3, 5];

                break;

            case "Menus":

                dto.OpcionesPorComida = 3;

                break;

            case "Nombre":

                dto.Nombre = "Otra dieta";

                break;
        }

        var modificado =
            GeneracionNutricionalProtegidaService
                .CalcularHashSolicitud(
                    1,

                    dto
                );

        Assert.NotEqual(
            original,

            modificado
        );
    }

    // ==========================================
    // DTO DE PRUEBA
    // ==========================================

    private static GenerarDietaIADto CrearDto()
    {
        return new GenerarDietaIADto
        {
            Nombre = "Dieta de prueba",

            FechaInicio =
                new DateOnly(2026, 12, 13),

            ObjetivoCalorias = 2500m,

            ObjetivoProteinas = 180m,

            ObjetivoCarbohidratos = 310m,

            ObjetivoGrasas = 60m,

            TiposComida =
                [1, 3, 4, 5],

            OpcionesPorComida = 2,

            AlimentosPermitidosIds =
                [1, 2]
        };
    }
}