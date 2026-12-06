using Microsoft.EntityFrameworkCore;
using NutriApi.DTOs.Dietas;
using NutriApi.Services.Dietas;
using NutriApi.Services.SustitucionesNutricionales;
using NutriApi.Tests.Infraestructura;
using NutriApp.Models.Usuarios;
using Xunit;

namespace NutriApi.Tests.Integracion.SustitucionesNutricionales;

[Trait("Categoria", "Integracion")]
public class AplicarSustitucionServiceTests
{
    // ==========================================
    // VALIDACION DEL DTO
    // ==========================================

    [Fact]
    public async Task AplicarAsync_DtoNulo_LanzaExcepcion()
    {
        await using var baseDatos =
            await BaseDatosPruebas.CrearAsync();

        await using var context =
            baseDatos.CrearContexto();

        var service = new AplicarSustitucionService(context);

        var excepcion =
            await Assert.ThrowsAsync<ArgumentNullException>(() =>
                service.AplicarAsync(
                    1,
                    1,
                    1,
                    1,
                    1,
                    null!
                )
            );

        Assert.Equal("dto", excepcion.ParamName);
    }

    // ==========================================
    // IDENTIFICADORES INVALIDOS
    // ==========================================

    [Theory]
    [InlineData("AlimentoDestinoId", 0)]
    [InlineData("AlimentoDestinoId", -1)]
    [InlineData("GrupoEquivalenciaId", 0)]
    [InlineData("GrupoEquivalenciaId", -1)]
    [InlineData("AlimentoOrigenEsperadoId", 0)]
    [InlineData("AlimentoOrigenEsperadoId", -1)]
    public async Task AplicarAsync_IdentificadorInvalido_RechazaSolicitud(
        string propiedad,
        int valor)
    {
        await using var baseDatos =
            await BaseDatosPruebas.CrearAsync();

        await using var context =
            baseDatos.CrearContexto();

        var dto = CrearDtoValido();

        switch (propiedad)
        {
            case "AlimentoDestinoId":
                dto.AlimentoDestinoId = valor;
                break;

            case "GrupoEquivalenciaId":
                dto.GrupoEquivalenciaId = valor;
                break;

            case "AlimentoOrigenEsperadoId":
                dto.AlimentoOrigenEsperadoId = valor;
                break;

            default:
                throw new ArgumentException(nameof(propiedad));
        }

        var service = new AplicarSustitucionService(context);

        var resultado = await service.AplicarAsync(
            1,
            1,
            1,
            1,
            1,
            dto
        );

        VerificarErrorValidacion(resultado);
    }

    // ==========================================
    // CANTIDADES INVALIDAS
    // ==========================================

    [Theory]
    [InlineData("Origen", 0)]
    [InlineData("Origen", -100)]
    [InlineData("Destino", 0)]
    [InlineData("Destino", -100)]
    public async Task AplicarAsync_CantidadInvalida_RechazaSolicitud(
        string tipoCantidad,
        int cantidad)
    {
        await using var baseDatos =
            await BaseDatosPruebas.CrearAsync();

        await using var context =
            baseDatos.CrearContexto();

        var dto = CrearDtoValido();

        switch (tipoCantidad)
        {
            case "Origen":
                dto.CantidadOrigenEsperada = cantidad;
                break;

            case "Destino":
                dto.CantidadDestinoEsperada = cantidad;
                break;

            default:
                throw new ArgumentException(nameof(tipoCantidad));
        }

        var service = new AplicarSustitucionService(context);

        var resultado = await service.AplicarAsync(
            1,
            1,
            1,
            1,
            1,
            dto
        );

        VerificarErrorValidacion(resultado);
    }

    // ==========================================
    // UNIDAD DE MEDIDA INVALIDA
    // ==========================================

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task AplicarAsync_UnidadVacia_RechazaSolicitud(
        string? unidad)
    {
        await using var baseDatos =
            await BaseDatosPruebas.CrearAsync();

        await using var context =
            baseDatos.CrearContexto();

        var dto = CrearDtoValido();

        dto.UnidadOrigenEsperada = unidad!;

        var service = new AplicarSustitucionService(context);

        var resultado = await service.AplicarAsync(
            1,
            1,
            1,
            1,
            1,
            dto
        );

        VerificarErrorValidacion(resultado);
    }

    // ==========================================
    // PACIENTE INEXISTENTE
    // ==========================================

    [Fact]
    public async Task AplicarAsync_PacienteInexistente_RetornaNoEncontrado()
    {
        await using var baseDatos =
            await BaseDatosPruebas.CrearAsync();

        await using var context =
            baseDatos.CrearContexto();

        var service = new AplicarSustitucionService(context);

        var resultado = await service.AplicarAsync(
            1,
            999,
            1,
            1,
            1,
            CrearDtoValido()
        );

        VerificarErrorPertenencia(resultado);
    }

    // ==========================================
    // AISLAMIENTO ENTRE NUTRICIONISTAS
    // ==========================================

    [Fact]
    public async Task AplicarAsync_PacienteAjeno_RechazaOperacion()
    {
        await using var baseDatos =
            await BaseDatosPruebas.CrearAsync();

        int nutricionistaAjenoId;
        int pacienteId;

        await using (var context = baseDatos.CrearContexto())
        {
            var nutricionistaPropietario = new Nutricionista
            {
                Nombre = "Nutricionista propietario",
                Apellido = "Prueba",
                UserName = "propietario@test.local",
                NormalizedUserName = "PROPIETARIO@TEST.LOCAL"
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
                Nombre = "Paciente",
                Apellido = "Prueba",
                UserName = "paciente@test.local",
                NormalizedUserName = "PACIENTE@TEST.LOCAL",
                Nutricionista = nutricionistaPropietario
            };

            context.AddRange(
                nutricionistaPropietario,
                nutricionistaAjeno,
                paciente
            );

            await context.SaveChangesAsync();

            nutricionistaAjenoId = nutricionistaAjeno.Id;
            pacienteId = paciente.Id;
        }

        await using var contextoConsulta =
            baseDatos.CrearContexto();

        var service =
            new AplicarSustitucionService(contextoConsulta);

        var resultado = await service.AplicarAsync(
            nutricionistaAjenoId,
            pacienteId,
            1,
            1,
            1,
            CrearDtoValido()
        );

        VerificarErrorPertenencia(resultado);

        Assert.Equal(
            1,
            await contextoConsulta.Pacientes.CountAsync()
        );

        Assert.Equal(
            2,
            await contextoConsulta.Nutricionistas.CountAsync()
        );
    }

    // ==========================================
    // CANCELACION DE OPERACIONES
    // ==========================================

    [Fact]
    public async Task AplicarAsync_OperacionCancelada_NoContinua()
    {
        await using var baseDatos =
            await BaseDatosPruebas.CrearAsync();

        await using var context =
            baseDatos.CrearContexto();

        using var cancellationTokenSource =
            new CancellationTokenSource();

        cancellationTokenSource.Cancel();

        var service = new AplicarSustitucionService(context);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            service.AplicarAsync(
                1,
                1,
                1,
                1,
                1,
                CrearDtoValido(),
                cancellationTokenSource.Token
            )
        );
    }

    // ==========================================
    // METODOS AUXILIARES
    // ==========================================

    private static AplicarSustitucionDto CrearDtoValido()
    {
        return new AplicarSustitucionDto
        {
            AlimentoOrigenEsperadoId = 1,
            AlimentoDestinoId = 2,
            GrupoEquivalenciaId = 1,

            CantidadOrigenEsperada = 100m,
            CantidadDestinoEsperada = 200m,

            UnidadOrigenEsperada = "Gramos"
        };
    }

    private static void VerificarErrorValidacion(
        ResultadoDieta<SustitucionAplicadaDto> resultado)
    {
        Assert.False(resultado.Exitoso);

        Assert.Equal(
            TipoErrorDieta.Validacion,
            resultado.TipoError
        );

        Assert.Equal(
            "Los datos de la sustitución son inválidos.",
            resultado.Error
        );

        Assert.Null(resultado.Datos);
    }

    private static void VerificarErrorPertenencia(
        ResultadoDieta<SustitucionAplicadaDto> resultado)
    {
        Assert.False(resultado.Exitoso);

        Assert.Equal(
            TipoErrorDieta.NoEncontrado,
            resultado.TipoError
        );

        Assert.Equal(
            "Ítem no encontrado.",
            resultado.Error
        );

        Assert.Null(resultado.Datos);
    }
}