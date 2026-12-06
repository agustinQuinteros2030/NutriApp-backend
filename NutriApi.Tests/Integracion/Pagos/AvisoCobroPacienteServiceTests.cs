using Microsoft.EntityFrameworkCore;
using NutriApi.Configuracion;
using NutriApi.DTOs.Pagos;
using NutriApi.Services.Pagos;
using NutriApi.Tests.Infraestructura;
using NutriApp.Models.Pagos;
using NutriApp.Models.Usuarios;
using Xunit;

namespace NutriApi.Tests.Integracion.Pagos;

[Trait("Categoria", "Integracion")]
public class AvisoCobroPacienteServiceTests
{
    // ==========================================
    // TIPOS DE AVISO Y LIMITES
    // ==========================================

    [Theory]
    [InlineData(-5, true, "Vencida", 0, 5)]
    [InlineData(-1, true, "Vencida", 0, 1)]
    [InlineData(0, true, "VenceHoy", 0, 0)]
    [InlineData(1, true, "ProximoVencimiento", 1, 0)]
    [InlineData(7, true, "ProximoVencimiento", 7, 0)]
    [InlineData(8, false, "Ninguno", 0, 0)]
    public async Task ObtenerAsync_DiferentesVencimientos_ClasificaAviso(
        int dias,
        bool mostrarAviso,
        string tipoAviso,
        int diasParaVencer,
        int diasVencido)
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        await CrearEscenarioAsync(bd);

        var hoy = ObtenerHoy();
        var periodo = PrimerDiaMes(hoy);

        await using (var inicial = bd.CrearContexto())
        {
            inicial.CuotasPacientes.Add(
                CrearCuota(
                    1,
                    3,
                    periodo,
                    hoy.AddDays(dias),
                    30000m
                )
            );

            await inicial.SaveChangesAsync();
        }

        await using var context = bd.CrearContexto();

        IAvisoCobroPacienteService service =
            new AvisoCobroPacienteService(context);

        var resultado = await service.ObtenerAsync(3);

        Assert.True(resultado.Exitoso);
        Assert.Equal(TipoErrorPago.Ninguno, resultado.TipoError);
        Assert.NotNull(resultado.Datos);

        var aviso = resultado.Datos!;

        Assert.Equal(hoy, aviso.FechaCorte);
        Assert.Equal(mostrarAviso, aviso.MostrarAviso);
        Assert.Equal(tipoAviso, aviso.TipoAviso);

        if (mostrarAviso)
        {
            Assert.Equal<int?>(1, aviso.CuotaId);

            Assert.Equal<DateOnly?>(
                periodo,
                aviso.Periodo
            );

            Assert.Equal<DateOnly?>(
                hoy.AddDays(dias),
                aviso.FechaVencimiento
            );

            Assert.Equal<decimal?>(30000m, aviso.SaldoPendiente);

            Assert.Equal<int?>(
                diasParaVencer,
                aviso.DiasParaVencer
            );

            Assert.Equal<int?>(
                diasVencido,
                aviso.DiasVencido
            );

            Assert.Equal(
                dias < 0 ? 30000m : 0m,
                aviso.SaldoVencido
            );

            Assert.Equal(
                dias < 0 ? 1 : 0,
                aviso.CantidadCuotasVencidas
            );
        }
        else
        {
            VerificarSinAviso(aviso);
        }
    }

    // ==========================================
    // SITUACIONES SIN AVISO
    // ==========================================

    [Theory]
    [InlineData("SinCuotas")]
    [InlineData("CuotaPagada")]
    [InlineData("CuotaSobrepagada")]
    [InlineData("CuotaAnulada")]
    [InlineData("SoloPagoIndependiente")]
    public async Task ObtenerAsync_SinDeudaExigible_NoMuestraAviso(
        string escenario)
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        await CrearEscenarioAsync(bd);

        var hoy = ObtenerHoy();
        var periodo = PrimerDiaMes(hoy);

        await using (var inicial = bd.CrearContexto())
        {
            switch (escenario)
            {
                case "SinCuotas":
                    break;

                case "CuotaPagada":
                    inicial.CuotasPacientes.Add(
                        CrearCuota(
                            1, 3, periodo,
                            hoy.AddDays(-10), 30000m
                        )
                    );

                    inicial.PagosPacientes.Add(
                        CrearPago(1, 3, 1, 30000m, hoy)
                    );
                    break;

                case "CuotaSobrepagada":
                    inicial.CuotasPacientes.Add(
                        CrearCuota(
                            1, 3, periodo,
                            hoy.AddDays(-10), 30000m
                        )
                    );

                    inicial.PagosPacientes.Add(
                        CrearPago(1, 3, 1, 35000m, hoy)
                    );
                    break;

                case "CuotaAnulada":
                    inicial.CuotasPacientes.Add(
                        CrearCuota(
                            1, 3, periodo,
                            hoy.AddDays(-10), 30000m,
                            anulada: true
                        )
                    );
                    break;

                case "SoloPagoIndependiente":
                    var pago = CrearPago(
                        1, 3, null, 10000m, hoy
                    );

                    pago.FechaPago = hoy.AddDays(-40);
                    pago.ProximoVencimiento = hoy.AddDays(-10);

                    inicial.PagosPacientes.Add(pago);
                    break;

                default:
                    throw new ArgumentException(nameof(escenario));
            }

            await inicial.SaveChangesAsync();
        }

        await using var context = bd.CrearContexto();

        IAvisoCobroPacienteService service =
            new AvisoCobroPacienteService(context);

        var resultado = await service.ObtenerAsync(3);

        Assert.True(resultado.Exitoso);
        Assert.Equal(TipoErrorPago.Ninguno, resultado.TipoError);
        Assert.NotNull(resultado.Datos);

        Assert.Equal(hoy, resultado.Datos!.FechaCorte);

        VerificarSinAviso(resultado.Datos);
    }

    // ==========================================
    // PRIORIZACION DE CUOTAS
    // ==========================================

    [Fact]
    public async Task ObtenerAsync_MultiplesCuotas_PriorizaMasAntigua()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        await CrearEscenarioAsync(bd);

        var hoy = ObtenerHoy();
        var periodo = PrimerDiaMes(hoy);

        await using (var inicial = bd.CrearContexto())
        {
            inicial.CuotasPacientes.AddRange(

                // Misma fecha de vencimiento que la cuota 10.

                CrearCuota(
                    20, 3, periodo.AddMonths(-3),
                    hoy.AddDays(-20), 12000m
                ),

                // Cuota prioritaria por fecha e identificador.

                CrearCuota(
                    10, 3, periodo.AddMonths(-2),
                    hoy.AddDays(-20), 30000m
                ),

                // Cuota vencida más reciente.

                CrearCuota(
                    30, 3, periodo.AddMonths(-1),
                    hoy.AddDays(-5), 5000m
                ),

                // Cuota próxima a vencer.

                CrearCuota(
                    40, 3, periodo,
                    hoy.AddDays(3), 9000m
                )
            );

            inicial.PagosPacientes.AddRange(
                CrearPago(1, 3, 20, 2000m, hoy),
                CrearPago(2, 3, 10, 10000m, hoy)
            );

            await inicial.SaveChangesAsync();
        }

        await using var context = bd.CrearContexto();

        IAvisoCobroPacienteService service =
            new AvisoCobroPacienteService(context);

        var resultado = await service.ObtenerAsync(3);

        Assert.True(resultado.Exitoso);
        Assert.NotNull(resultado.Datos);

        var aviso = resultado.Datos!;

        Assert.True(aviso.MostrarAviso);
        Assert.Equal("Vencida", aviso.TipoAviso);

        Assert.Equal<int?>(10, aviso.CuotaId);

        Assert.Equal<DateOnly?>(
            periodo.AddMonths(-2),
            aviso.Periodo
        );

        Assert.Equal<DateOnly?>(
            hoy.AddDays(-20),
            aviso.FechaVencimiento
        );

        Assert.Equal<int?>(20, aviso.DiasVencido);
        Assert.Equal<int?>(0, aviso.DiasParaVencer);

        Assert.Equal<decimal?>(20000m, aviso.SaldoPendiente);

        Assert.Equal(35000m, aviso.SaldoVencido);
        Assert.Equal(3, aviso.CantidadCuotasVencidas);
    }

    // ==========================================
    // PAGOS PARCIALES
    // ==========================================

    [Fact]
    public async Task ObtenerAsync_PagosParciales_CalculaSaldoReal()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        await CrearEscenarioAsync(bd);

        var hoy = ObtenerHoy();

        await using (var inicial = bd.CrearContexto())
        {
            inicial.CuotasPacientes.Add(
                CrearCuota(
                    1, 3, PrimerDiaMes(hoy),
                    hoy.AddDays(-5), 50000m
                )
            );

            inicial.PagosPacientes.AddRange(

                // Primer pago vinculado.

                CrearPago(1, 3, 1, 10000m, hoy),

                // Segundo pago vinculado.

                CrearPago(2, 3, 1, 15000m, hoy),

                // Registro histórico sin monto.

                CrearPago(3, 3, 1, null, hoy),

                // Pago independiente que no reduce la cuota.

                CrearPago(4, 3, null, 100000m, hoy)
            );

            await inicial.SaveChangesAsync();
        }

        await using var context = bd.CrearContexto();

        IAvisoCobroPacienteService service =
            new AvisoCobroPacienteService(context);

        var resultado = await service.ObtenerAsync(3);

        Assert.True(resultado.Exitoso);
        Assert.NotNull(resultado.Datos);

        var aviso = resultado.Datos!;

        Assert.True(aviso.MostrarAviso);
        Assert.Equal("Vencida", aviso.TipoAviso);

        Assert.Equal<decimal?>(25000m, aviso.SaldoPendiente);

        Assert.Equal(25000m, aviso.SaldoVencido);
        Assert.Equal(1, aviso.CantidadCuotasVencidas);

        Assert.Equal<int?>(5, aviso.DiasVencido);

        await using var verificacion = bd.CrearContexto();

        Assert.Equal(
            4,
            await verificacion.PagosPacientes.CountAsync()
        );

        var cuota = await verificacion.CuotasPacientes
            .SingleAsync();

        Assert.Equal(50000m, cuota.Monto);
        Assert.False(cuota.Anulada);
    }

    // ==========================================
    // AISLAMIENTO ENTRE PACIENTES
    // ==========================================

    [Fact]
    public async Task ObtenerAsync_PacientesDiferentes_NoMezclaDeudas()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        await CrearEscenarioAsync(bd);

        var hoy = ObtenerHoy();
        var periodo = PrimerDiaMes(hoy);

        await using (var inicial = bd.CrearContexto())
        {
            inicial.CuotasPacientes.AddRange(

                CrearCuota(
                    1, 4, periodo,
                    hoy.AddDays(-30), 100000m
                ),

                CrearCuota(
                    2, 5, periodo,
                    hoy.AddDays(-15), 200000m
                )
            );

            await inicial.SaveChangesAsync();
        }

        await using var context = bd.CrearContexto();

        IAvisoCobroPacienteService service =
            new AvisoCobroPacienteService(context);

        var pacienteA = await service.ObtenerAsync(3);

        var pacienteB = await service.ObtenerAsync(4);

        var pacienteC = await service.ObtenerAsync(5);

        Assert.True(pacienteA.Exitoso);
        Assert.NotNull(pacienteA.Datos);

        VerificarSinAviso(pacienteA.Datos!);

        Assert.True(pacienteB.Exitoso);
        Assert.NotNull(pacienteB.Datos);

        Assert.True(pacienteB.Datos!.MostrarAviso);
        Assert.Equal<int?>(1, pacienteB.Datos.CuotaId);
        Assert.Equal(100000m, pacienteB.Datos.SaldoVencido);
        Assert.Equal(1, pacienteB.Datos.CantidadCuotasVencidas);

        Assert.True(pacienteC.Exitoso);
        Assert.NotNull(pacienteC.Datos);

        Assert.True(pacienteC.Datos!.MostrarAviso);
        Assert.Equal<int?>(2, pacienteC.Datos.CuotaId);
        Assert.Equal(200000m, pacienteC.Datos.SaldoVencido);
        Assert.Equal(1, pacienteC.Datos.CantidadCuotasVencidas);
    }

    // ==========================================
    // PACIENTE INACTIVO
    // ==========================================

    [Fact]
    public async Task ObtenerAsync_PacienteInactivo_ConservaDeuda()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        await CrearEscenarioAsync(bd, activo: false);

        var hoy = ObtenerHoy();

        await using (var inicial = bd.CrearContexto())
        {
            inicial.CuotasPacientes.Add(
                CrearCuota(
                    1, 3, PrimerDiaMes(hoy),
                    hoy.AddDays(-10), 20000m
                )
            );

            await inicial.SaveChangesAsync();
        }

        await using var context = bd.CrearContexto();

        IAvisoCobroPacienteService service =
            new AvisoCobroPacienteService(context);

        var resultado = await service.ObtenerAsync(3);

        Assert.True(resultado.Exitoso);
        Assert.NotNull(resultado.Datos);

        Assert.True(resultado.Datos!.MostrarAviso);
        Assert.Equal("Vencida", resultado.Datos.TipoAviso);

        Assert.Equal<decimal?>(
            20000m,
            resultado.Datos.SaldoPendiente
        );

        Assert.Equal(20000m, resultado.Datos.SaldoVencido);
        Assert.Equal(1, resultado.Datos.CantidadCuotasVencidas);
    }

    // ==========================================
    // PACIENTE INEXISTENTE
    // ==========================================

    [Theory]
    [InlineData(0)]
    [InlineData(999)]
    public async Task ObtenerAsync_PacienteInexistente_RechazaConsulta(
        int pacienteId)
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        IAvisoCobroPacienteService service =
            new AvisoCobroPacienteService(context);

        var resultado = await service.ObtenerAsync(pacienteId);

        Assert.False(resultado.Exitoso);

        Assert.Equal(
            TipoErrorPago.NoEncontrado,
            resultado.TipoError
        );

        Assert.Equal(
            "Paciente no encontrado.",
            resultado.Error
        );

        Assert.Null(resultado.Datos);
    }

    // ==========================================
    // CANCELACION DE OPERACIONES
    // ==========================================

    [Fact]
    public async Task ObtenerAsync_OperacionCancelada_LanzaExcepcion()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        IAvisoCobroPacienteService service =
            new AvisoCobroPacienteService(context);

        using var cts = new CancellationTokenSource();

        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => service.ObtenerAsync(3, cts.Token)
        );
    }

    // ==========================================
    // ASERCIONES AUXILIARES
    // ==========================================

    private static void VerificarSinAviso(
        AvisoCobroPacienteDto aviso)
    {
        Assert.False(aviso.MostrarAviso);
        Assert.Equal("Ninguno", aviso.TipoAviso);

        Assert.Null(aviso.CuotaId);
        Assert.Null(aviso.Periodo);
        Assert.Null(aviso.FechaVencimiento);

        Assert.Null(aviso.DiasParaVencer);
        Assert.Null(aviso.DiasVencido);
        Assert.Null(aviso.SaldoPendiente);

        Assert.Equal(0m, aviso.SaldoVencido);
        Assert.Equal(0, aviso.CantidadCuotasVencidas);
    }

    // ==========================================
    // FECHAS
    // ==========================================

    private static DateOnly ObtenerHoy()
    {
        var zona = TimeZoneInfo.FindSystemTimeZoneById(
            ConfiguracionSeguimientoSemanal.ZonaHorariaId
        );

        return DateOnly.FromDateTime(
            TimeZoneInfo.ConvertTimeFromUtc(
                DateTime.UtcNow,
                zona
            )
        );
    }

    private static DateOnly PrimerDiaMes(DateOnly fecha)
    {
        return new DateOnly(fecha.Year, fecha.Month, 1);
    }

    // ==========================================
    // ENTIDADES AUXILIARES
    // ==========================================

    private static CuotaPaciente CrearCuota(
        int id,
        int pacienteId,
        DateOnly periodo,
        DateOnly vencimiento,
        decimal monto,
        bool anulada = false)
    {
        return new CuotaPaciente
        {
            Id = id,
            PacienteId = pacienteId,
            Concepto = "Cuota mensual",
            Periodo = periodo,
            FechaVencimiento = vencimiento,
            Monto = monto,
            Anulada = anulada
        };
    }

    private static PagoPaciente CrearPago(
        int id,
        int pacienteId,
        int? cuotaId,
        decimal? monto,
        DateOnly hoy)
    {
        return new PagoPaciente
        {
            Id = id,
            PacienteId = pacienteId,
            CuotaPacienteId = cuotaId,
            Monto = monto,

            FechaPago = hoy.AddDays(-1),
            ProximoVencimiento = hoy.AddDays(30),

            MetodoPago = "Transferencia",

            ClaveIdempotencia = cuotaId.HasValue
                ? Guid.NewGuid()
                : null
        };
    }

    // ==========================================
    // ESCENARIO DE PRUEBA
    // ==========================================

    private static async Task CrearEscenarioAsync(
        BaseDatosPruebas bd,
        bool activo = true)
    {
        await using var context = bd.CrearContexto();

        var nutricionista = new Nutricionista
        {
            Id = 1,
            Nombre = "Nutricionista A",
            Apellido = "Prueba",

            UserName = "nutri.a@test.local",
            NormalizedUserName = "NUTRI.A@TEST.LOCAL"
        };

        var otroNutricionista = new Nutricionista
        {
            Id = 2,
            Nombre = "Nutricionista B",
            Apellido = "Prueba",

            UserName = "nutri.b@test.local",
            NormalizedUserName = "NUTRI.B@TEST.LOCAL"
        };

        var paciente = new Paciente
        {
            Id = 3,
            Nombre = "Paciente A",
            Apellido = "Prueba",

            UserName = "paciente.a@test.local",
            NormalizedUserName = "PACIENTE.A@TEST.LOCAL",

            Nutricionista = nutricionista,
            Activo = activo
        };

        var otroPaciente = new Paciente
        {
            Id = 4,
            Nombre = "Paciente B",
            Apellido = "Prueba",

            UserName = "paciente.b@test.local",
            NormalizedUserName = "PACIENTE.B@TEST.LOCAL",

            Nutricionista = otroNutricionista,
            Activo = true
        };

        var pacienteMismoNutricionista = new Paciente
        {
            Id = 5,
            Nombre = "Paciente C",
            Apellido = "Prueba",

            UserName = "paciente.c@test.local",
            NormalizedUserName = "PACIENTE.C@TEST.LOCAL",

            Nutricionista = nutricionista,
            Activo = true
        };

        context.AddRange(
            nutricionista,
            otroNutricionista,
            paciente,
            otroPaciente,
            pacienteMismoNutricionista
        );

        await context.SaveChangesAsync();
    }
}