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
public class PagoPacienteServiceTests
{
    // ==========================================
    // CREACION DE PAGOS
    // ==========================================

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CrearAsync_DatosValidos_PersistePago(
        bool tieneMonto)
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        var service = new PagoPacienteService(context);

        var dto = CrearDtoValido();

        dto.Monto = tieneMonto ? 25000m : null;

        dto.MetodoPago = "  Transferencia  ";
        dto.Observaciones = "  Pago de prueba  ";

        var resultado = await service.CrearAsync(1, 3, dto);

        Assert.True(resultado.Exitoso);
        Assert.Equal(TipoErrorPago.Ninguno, resultado.TipoError);
        Assert.NotNull(resultado.Datos);

        var pago = resultado.Datos!;

        Assert.True(pago.Id > 0);
        Assert.Equal(3, pago.PacienteId);
        Assert.Null(pago.CuotaPacienteId);

        Assert.Equal(dto.FechaPago, pago.FechaPago);

        Assert.Equal(
            dto.ProximoVencimiento,
            pago.ProximoVencimiento
        );

        Assert.Equal(dto.Monto, pago.Monto);
        Assert.Equal("Transferencia", pago.MetodoPago);
        Assert.Equal("Pago de prueba", pago.Observaciones);

        await using var verificacion = bd.CrearContexto();

        var persistido = await verificacion.PagosPacientes
            .SingleAsync();

        Assert.Equal(pago.Id, persistido.Id);
        Assert.Equal(dto.Monto, persistido.Monto);
        Assert.Equal("Transferencia", persistido.MetodoPago);
        Assert.Equal("Pago de prueba", persistido.Observaciones);

        Assert.Null(persistido.CuotaPacienteId);
        Assert.Null(persistido.ClaveIdempotencia);
    }

    // ==========================================
    // VALIDACIONES DE CREACION Y EDICION
    // ==========================================

    [Theory]
    [InlineData("FechaOmitida", false)]
    [InlineData("FechaOmitida", true)]
    [InlineData("Precision", false)]
    [InlineData("Precision", true)]
    [InlineData("FechaFutura", false)]
    [InlineData("VencimientoIgual", false)]
    [InlineData("VencimientoAnterior", false)]
    [InlineData("MontoCero", false)]
    [InlineData("MontoNegativo", false)]

    [InlineData("FechaFutura", true)]
    [InlineData("VencimientoIgual", true)]
    [InlineData("VencimientoAnterior", true)]
    [InlineData("MontoCero", true)]
    [InlineData("MontoNegativo", true)]
    public async Task GuardarPago_DatosInvalidos_RechazaOperacion(
        string escenario,
        bool editar)
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        await CrearEscenarioAsync(bd);

        var hoy = ObtenerHoy();

        if (editar)
        {
            await using var inicial = bd.CrearContexto();

            inicial.PagosPacientes.Add(
                CrearPago(
                    1,
                    3,
                    hoy.AddDays(-10),
                    hoy.AddDays(20),
                    15000m
                )
            );

            await inicial.SaveChangesAsync();
        }

        var dto = CrearDtoValido();

        string mensaje;

        switch (escenario)
        {
            case "FechaOmitida":
                dto.FechaPago = default;
                mensaje = "La fecha de pago es obligatoria.";
                break;

            case "Precision":
                dto.Monto = 100.125m;
                mensaje = "El importe admite hasta dos decimales.";
                break;

            case "FechaFutura":
                dto.FechaPago = hoy.AddDays(1);

                mensaje =
                    "La fecha de pago no puede ser futura.";

                break;

            case "VencimientoIgual":
                dto.ProximoVencimiento = dto.FechaPago;

                mensaje =
                    "El próximo vencimiento debe ser posterior a la fecha de pago.";

                break;

            case "VencimientoAnterior":
                dto.ProximoVencimiento = dto.FechaPago.AddDays(-1);

                mensaje =
                    "El próximo vencimiento debe ser posterior a la fecha de pago.";

                break;

            case "MontoCero":
                dto.Monto = 0m;

                mensaje = "El monto debe ser mayor a cero.";

                break;

            case "MontoNegativo":
                dto.Monto = -1000m;

                mensaje = "El monto debe ser mayor a cero.";

                break;

            default:
                throw new ArgumentException(nameof(escenario));
        }

        await using var context = bd.CrearContexto();

        var service = new PagoPacienteService(context);

        var resultado = editar
            ? await service.EditarAsync(1, 3, 1, ConvertirDto(dto))
            : await service.CrearAsync(1, 3, dto);

        VerificarError(
            resultado,
            TipoErrorPago.Validacion,
            mensaje
        );

        await using var verificacion = bd.CrearContexto();

        if (editar)
        {
            var original = await verificacion.PagosPacientes
                .SingleAsync();

            Assert.Equal<decimal?>(15000m, original.Monto);
            Assert.Equal(hoy.AddDays(-10), original.FechaPago);
            Assert.Equal(hoy.AddDays(20), original.ProximoVencimiento);
        }
        else
        {
            Assert.Empty(
                await verificacion.PagosPacientes.ToListAsync()
            );
        }
    }

    // ==========================================
    // EDICION AUTORIZADA
    // ==========================================

    [Fact]
    public async Task EditarAsync_PagoIndependiente_ActualizaDatos()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        await CrearEscenarioAsync(bd);

        var hoy = ObtenerHoy();

        var fechaCreacion = DateTime.UtcNow.AddDays(-5);

        await using (var inicial = bd.CrearContexto())
        {
            var pago = CrearPago(
                1,
                3,
                hoy.AddDays(-10),
                hoy.AddDays(20),
                15000m
            );

            pago.FechaCreacion = fechaCreacion;

            inicial.PagosPacientes.Add(pago);

            await inicial.SaveChangesAsync();
        }

        await using var context = bd.CrearContexto();

        var service = new PagoPacienteService(context);

        var dto = new EditarPagoPacienteDto
        {
            FechaPago = hoy,
            ProximoVencimiento = hoy.AddDays(30),
            Monto = 30000m,
            MetodoPago = "  Efectivo  ",
            Observaciones = "   "
        };

        var resultado = await service.EditarAsync(1, 3, 1, dto);

        Assert.True(resultado.Exitoso);
        Assert.NotNull(resultado.Datos);

        Assert.Equal(1, resultado.Datos!.Id);
        Assert.Equal<decimal?>(30000m, resultado.Datos.Monto);
        Assert.Equal("Efectivo", resultado.Datos.MetodoPago);
        Assert.Null(resultado.Datos.Observaciones);

        await using var verificacion = bd.CrearContexto();

        var pagoGuardado = await verificacion.PagosPacientes
            .SingleAsync();

        Assert.Equal(1, pagoGuardado.Id);
        Assert.Equal(3, pagoGuardado.PacienteId);

        Assert.Equal<decimal?>(30000m, pagoGuardado.Monto);
        Assert.Equal(hoy, pagoGuardado.FechaPago);

        Assert.Equal(
            hoy.AddDays(30),
            pagoGuardado.ProximoVencimiento
        );

        Assert.Equal("Efectivo", pagoGuardado.MetodoPago);
        Assert.Null(pagoGuardado.Observaciones);

        Assert.Equal(fechaCreacion, pagoGuardado.FechaCreacion);
    }

    // ==========================================
    // PROTECCION DE PAGOS ASOCIADOS A CUOTAS
    // ==========================================

    [Fact]
    public async Task EditarAsync_PagoAsociadoACuota_RechazaModificacion()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        await CrearEscenarioAsync(bd);

        var hoy = ObtenerHoy();

        await using (var inicial = bd.CrearContexto())
        {
            var cuota = CrearCuota(
                1,
                3,
                PrimerDiaMes(hoy),
                hoy.AddDays(5),
                30000m
            );

            var pago = CrearPago(
                1,
                3,
                hoy.AddDays(-2),
                hoy.AddDays(5),
                10000m,
                cuotaId: 1
            );

            inicial.AddRange(cuota, pago);

            await inicial.SaveChangesAsync();
        }

        await using var context = bd.CrearContexto();

        var service = new PagoPacienteService(context);

        var resultado = await service.EditarAsync(
            1,
            3,
            1,
            ConvertirDto(CrearDtoValido())
        );

        VerificarError(
            resultado,
            TipoErrorPago.Validacion,
            "Los pagos asociados a cuotas deben gestionarse desde el módulo de cobros."
        );

        await using var verificacion = bd.CrearContexto();

        var original = await verificacion.PagosPacientes
            .SingleAsync();

        Assert.Equal<decimal?>(10000m, original.Monto);
        Assert.Equal<int?>(1, original.CuotaPacienteId);

        var cuotaOriginal = await verificacion.CuotasPacientes
            .SingleAsync();

        Assert.Equal(30000m, cuotaOriginal.Monto);
    }

    // ==========================================
    // HISTORIAL DE PAGOS
    // ==========================================

    [Fact]
    public async Task ObtenerTodosAsync_PacienteValido_OrdenaHistorial()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        await CrearEscenarioAsync(bd);

        var hoy = ObtenerHoy();

        await using (var inicial = bd.CrearContexto())
        {
            inicial.PagosPacientes.AddRange(
                CrearPago(1, 3, hoy.AddDays(-10), hoy, 10000m),
                CrearPago(2, 3, hoy, hoy.AddDays(30), 20000m),
                CrearPago(3, 3, hoy, hoy.AddDays(30), 30000m),
                CrearPago(4, 4, hoy, hoy.AddDays(30), 99999m)
            );

            await inicial.SaveChangesAsync();
        }

        await using var context = bd.CrearContexto();

        var service = new PagoPacienteService(context);

        var resultado = await service.ObtenerTodosAsync(1, 3);

        Assert.True(resultado.Exitoso);
        Assert.NotNull(resultado.Datos);

        var pagos = resultado.Datos!;

        Assert.Equal(
            new[] { 3, 2, 1 },
            pagos.Select(p => p.Id).ToArray()
        );

        Assert.Equal(
            new decimal?[] { 30000m, 20000m, 10000m },
            pagos.Select(p => p.Monto).ToArray()
        );

        Assert.All(pagos, p => Assert.Equal(3, p.PacienteId));
        Assert.DoesNotContain(pagos, p => p.Id == 4);
    }

    [Fact]
    public async Task ObtenerTodosAsync_SinPagos_RetornaListaVacia()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        var service = new PagoPacienteService(context);

        var resultado = await service.ObtenerTodosAsync(1, 3);

        Assert.True(resultado.Exitoso);
        Assert.NotNull(resultado.Datos);
        Assert.Empty(resultado.Datos!);
    }

    // ==========================================
    // AISLAMIENTO ENTRE NUTRICIONISTAS
    // ==========================================

    [Theory]
    [InlineData("Crear", true)]
    [InlineData("Crear", false)]
    [InlineData("Editar", true)]
    [InlineData("Editar", false)]
    [InlineData("Historial", true)]
    [InlineData("Historial", false)]
    [InlineData("Estado", true)]
    [InlineData("Estado", false)]
    public async Task Operaciones_PacienteNoAutorizado_RechazaSolicitud(
        string operacion,
        bool pacienteExiste)
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        await CrearEscenarioAsync(bd);

        var hoy = ObtenerHoy();

        await using (var inicial = bd.CrearContexto())
        {
            inicial.PagosPacientes.Add(
                CrearPago(
                    1,
                    4,
                    hoy.AddDays(-1),
                    hoy.AddDays(30),
                    20000m
                )
            );

            await inicial.SaveChangesAsync();
        }

        await using var context = bd.CrearContexto();

        var service = new PagoPacienteService(context);

        int pacienteId = pacienteExiste ? 4 : int.MaxValue;

        switch (operacion)
        {
            case "Crear":
                VerificarError(
                    await service.CrearAsync(
                        1, pacienteId, CrearDtoValido()
                    ),
                    TipoErrorPago.NoEncontrado,
                    "Paciente no encontrado."
                );
                break;

            case "Editar":
                VerificarError(
                    await service.EditarAsync(
                        1, pacienteId, 1,
                        ConvertirDto(CrearDtoValido())
                    ),
                    TipoErrorPago.NoEncontrado,
                    "Pago no encontrado."
                );
                break;

            case "Historial":
                VerificarError(
                    await service.ObtenerTodosAsync(1, pacienteId),
                    TipoErrorPago.NoEncontrado,
                    "Paciente no encontrado."
                );
                break;

            case "Estado":
                VerificarError(
                    await service.ObtenerEstadoAsync(1, pacienteId),
                    TipoErrorPago.NoEncontrado,
                    "Paciente no encontrado."
                );
                break;

            default:
                throw new ArgumentException(nameof(operacion));
        }

        await using var verificacion = bd.CrearContexto();

        var original = await verificacion.PagosPacientes
            .SingleAsync();

        Assert.Equal(4, original.PacienteId);
        Assert.Equal<decimal?>(20000m, original.Monto);
        Assert.Equal(hoy.AddDays(-1), original.FechaPago);
    }

    // ==========================================
    // PACIENTE SIN REGISTROS
    // ==========================================

    [Fact]
    public async Task ObtenerEstadoAsync_SinRegistros_RetornaEstadoInicial()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        var service = new PagoPacienteService(context);

        var resultado = await service.ObtenerEstadoAsync(1, 3);

        Assert.True(resultado.Exitoso);
        Assert.NotNull(resultado.Datos);

        var estado = resultado.Datos!;

        Assert.Equal("SinRegistro", estado.Estado);

        Assert.False(estado.TienePagos);
        Assert.False(estado.TieneCuotas);

        Assert.False(estado.Vencido);
        Assert.False(estado.VenceHoy);

        Assert.Null(estado.UltimoPago);
        Assert.Null(estado.MontoUltimoPago);
        Assert.Null(estado.ProximoVencimiento);

        Assert.Null(estado.SaldoPendiente);
        Assert.Null(estado.SaldoVencido);

        Assert.Equal(0, estado.DiasParaVencer);
        Assert.Equal(0, estado.DiasVencido);
    }

    // ==========================================
    // ESTADOS SIN CUOTAS
    // ==========================================

    [Theory]
    [InlineData(-5, "Vencido", true, false, 0, 5)]
    [InlineData(0, "VenceHoy", false, true, 0, 0)]
    [InlineData(10, "AlDia", false, false, 10, 0)]
    public async Task ObtenerEstadoAsync_SinCuotas_UtilizaUltimoPago(
        int dias,
        string estadoEsperado,
        bool vencido,
        bool venceHoy,
        int diasParaVencer,
        int diasVencido)
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        await CrearEscenarioAsync(bd);

        var hoy = ObtenerHoy();

        await using (var inicial = bd.CrearContexto())
        {
            inicial.PagosPacientes.AddRange(
                CrearPago(
                    1, 3,
                    hoy.AddDays(-20),
                    hoy.AddDays(60),
                    10000m
                ),

                CrearPago(
                    2, 3,
                    hoy.AddDays(-10),
                    hoy.AddDays(dias),
                    20000m
                )
            );

            await inicial.SaveChangesAsync();
        }

        await using var context = bd.CrearContexto();

        var service = new PagoPacienteService(context);

        var resultado = await service.ObtenerEstadoAsync(1, 3);

        Assert.True(resultado.Exitoso);
        Assert.NotNull(resultado.Datos);

        var estado = resultado.Datos!;

        Assert.True(estado.TienePagos);
        Assert.False(estado.TieneCuotas);

        Assert.Equal(estadoEsperado, estado.Estado);
        Assert.Equal(vencido, estado.Vencido);
        Assert.Equal(venceHoy, estado.VenceHoy);

        Assert.Equal(diasParaVencer, estado.DiasParaVencer);
        Assert.Equal(diasVencido, estado.DiasVencido);

        Assert.Equal<DateOnly?>(
            hoy.AddDays(-10),
            estado.UltimoPago
        );

        Assert.Equal<DateOnly?>(
            hoy.AddDays(dias),
            estado.ProximoVencimiento
        );

        Assert.Equal<decimal?>(20000m, estado.MontoUltimoPago);

        Assert.Null(estado.SaldoPendiente);
        Assert.Null(estado.SaldoVencido);
    }

    // ==========================================
    // SALDOS PENDIENTES Y VENCIDOS
    // ==========================================

    [Fact]
    public async Task ObtenerEstadoAsync_CuotasMixtas_CalculaDeudaReal()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        await CrearEscenarioAsync(bd);

        var hoy = ObtenerHoy();
        var mes = PrimerDiaMes(hoy);

        await using (var inicial = bd.CrearContexto())
        {
            var vencida = CrearCuota(
                1, 3, mes.AddMonths(-3),
                hoy.AddDays(-10), 30000m
            );

            var futura = CrearCuota(
                2, 3, mes.AddMonths(-2),
                hoy.AddDays(10), 20000m
            );

            var pagada = CrearCuota(
                3, 3, mes.AddMonths(-1),
                hoy.AddDays(-5), 15000m
            );

            var anulada = CrearCuota(
                4, 3, mes,
                hoy.AddDays(-20), 40000m,
                anulada: true
            );

            var ajena = CrearCuota(
                5, 4, mes,
                hoy.AddDays(-30), 99999m
            );

            inicial.AddRange(
                vencida,
                futura,
                pagada,
                anulada,
                ajena
            );

            inicial.PagosPacientes.AddRange(
                CrearPago(
                    1, 3,
                    hoy.AddDays(-8),
                    hoy.AddDays(30),
                    10000m,
                    cuotaId: 1
                ),

                CrearPago(
                    2, 3,
                    hoy.AddDays(-4),
                    hoy.AddDays(30),
                    5000m,
                    cuotaId: 1
                ),

                CrearPago(
                    3, 3,
                    hoy.AddDays(-3),
                    hoy.AddDays(30),
                    15000m,
                    cuotaId: 3
                ),

                CrearPago(
                    4, 3,
                    hoy,
                    hoy.AddDays(60),
                    100000m
                )
            );

            await inicial.SaveChangesAsync();
        }

        await using var context = bd.CrearContexto();

        var service = new PagoPacienteService(context);

        var resultado = await service.ObtenerEstadoAsync(1, 3);

        Assert.True(resultado.Exitoso);
        Assert.NotNull(resultado.Datos);

        var estado = resultado.Datos!;

        Assert.True(estado.TieneCuotas);
        Assert.True(estado.TienePagos);

        Assert.Equal("Vencido", estado.Estado);
        Assert.True(estado.Vencido);

        Assert.Equal<decimal?>(35000m, estado.SaldoPendiente);
        Assert.Equal<decimal?>(15000m, estado.SaldoVencido);

        Assert.Equal<DateOnly?>(
            hoy.AddDays(-10),
            estado.ProximoVencimiento
        );

        Assert.Equal<decimal?>(100000m, estado.MontoUltimoPago);

        Assert.Equal(10, estado.DiasVencido);
        Assert.Equal(0, estado.DiasParaVencer);
    }

    // ==========================================
    // CUOTAS PAGADAS Y ANULADAS
    // ==========================================

    [Fact]
    public async Task ObtenerEstadoAsync_SinCuotasPendientes_RetornaAlDia()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        await CrearEscenarioAsync(bd);

        var hoy = ObtenerHoy();
        var mes = PrimerDiaMes(hoy);

        await using (var inicial = bd.CrearContexto())
        {
            inicial.CuotasPacientes.AddRange(
                CrearCuota(
                    1, 3, mes.AddMonths(-1),
                    hoy.AddDays(-10), 20000m
                ),

                CrearCuota(
                    2, 3, mes,
                    hoy.AddDays(-5), 40000m,
                    anulada: true
                )
            );

            inicial.PagosPacientes.Add(
                CrearPago(
                    1, 3,
                    hoy.AddDays(-20),
                    hoy.AddDays(-15),
                    20000m,
                    cuotaId: 1
                )
            );

            await inicial.SaveChangesAsync();
        }

        await using var context = bd.CrearContexto();

        var service = new PagoPacienteService(context);

        var resultado = await service.ObtenerEstadoAsync(1, 3);

        Assert.True(resultado.Exitoso);
        Assert.NotNull(resultado.Datos);

        var estado = resultado.Datos!;

        Assert.True(estado.TieneCuotas);
        Assert.True(estado.TienePagos);

        Assert.Equal("AlDia", estado.Estado);

        Assert.Equal<decimal?>(0m, estado.SaldoPendiente);
        Assert.Equal<decimal?>(0m, estado.SaldoVencido);

        Assert.Null(estado.ProximoVencimiento);

        Assert.False(estado.Vencido);
        Assert.False(estado.VenceHoy);

        Assert.Equal(0, estado.DiasVencido);
        Assert.Equal(0, estado.DiasParaVencer);
    }

    // ==========================================
    // VENCIMIENTOS DE CUOTAS
    // ==========================================

    [Theory]
    [InlineData(0, "VenceHoy", true)]
    [InlineData(10, "AlDia", false)]
    public async Task ObtenerEstadoAsync_CuotaPendiente_ClasificaVencimiento(
        int dias,
        string estadoEsperado,
        bool venceHoy)
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        await CrearEscenarioAsync(bd);

        var hoy = ObtenerHoy();

        await using (var inicial = bd.CrearContexto())
        {
            inicial.CuotasPacientes.Add(
                CrearCuota(
                    1, 3,
                    PrimerDiaMes(hoy),
                    hoy.AddDays(dias),
                    25000m
                )
            );

            await inicial.SaveChangesAsync();
        }

        await using var context = bd.CrearContexto();

        var service = new PagoPacienteService(context);

        var resultado = await service.ObtenerEstadoAsync(1, 3);

        Assert.True(resultado.Exitoso);
        Assert.NotNull(resultado.Datos);

        var estado = resultado.Datos!;

        Assert.True(estado.TieneCuotas);
        Assert.False(estado.TienePagos);

        Assert.Equal(estadoEsperado, estado.Estado);
        Assert.Equal(venceHoy, estado.VenceHoy);
        Assert.False(estado.Vencido);

        Assert.Equal<decimal?>(25000m, estado.SaldoPendiente);
        Assert.Equal<decimal?>(0m, estado.SaldoVencido);

        Assert.Equal<DateOnly?>(
            hoy.AddDays(dias),
            estado.ProximoVencimiento
        );

        Assert.Equal(dias, estado.DiasParaVencer);
        Assert.Equal(0, estado.DiasVencido);
    }

    // ==========================================
    // ASERCIONES AUXILIARES
    // ==========================================

    private static void VerificarError<T>(
        ResultadoPago<T> resultado,
        TipoErrorPago tipo,
        string mensaje)
    {
        Assert.False(resultado.Exitoso);
        Assert.Equal(tipo, resultado.TipoError);
        Assert.Equal(mensaje, resultado.Error);
        Assert.Null(resultado.Datos);
    }

    // ==========================================
    // DTO DE PRUEBA
    // ==========================================

    private static CrearPagoPacienteDto CrearDtoValido()
    {
        var hoy = ObtenerHoy();

        return new CrearPagoPacienteDto
        {
            FechaPago = hoy,
            ProximoVencimiento = hoy.AddDays(30),
            Monto = 25000m,
            MetodoPago = "Transferencia"
        };
    }

    private static EditarPagoPacienteDto ConvertirDto(
        CrearPagoPacienteDto dto)
    {
        return new EditarPagoPacienteDto
        {
            FechaPago = dto.FechaPago,
            ProximoVencimiento = dto.ProximoVencimiento,
            Monto = dto.Monto,
            MetodoPago = dto.MetodoPago,
            Observaciones = dto.Observaciones
        };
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
    // ENTIDADES DE PRUEBA
    // ==========================================

    private static PagoPaciente CrearPago(
        int id,
        int pacienteId,
        DateOnly fechaPago,
        DateOnly proximoVencimiento,
        decimal? monto,
        int? cuotaId = null)
    {
        return new PagoPaciente
        {
            Id = id,
            PacienteId = pacienteId,
            FechaPago = fechaPago,
            ProximoVencimiento = proximoVencimiento,
            Monto = monto,
            CuotaPacienteId = cuotaId,
            MetodoPago = "Transferencia"
        };
    }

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
            Periodo = periodo,
            Concepto = "Cuota mensual",
            Monto = monto,
            FechaVencimiento = vencimiento,
            Anulada = anulada
        };
    }

    private static async Task CrearEscenarioAsync(
        BaseDatosPruebas bd)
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

        var nutricionistaAjeno = new Nutricionista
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
            Nutricionista = nutricionista
        };

        var pacienteAjeno = new Paciente
        {
            Id = 4,
            Nombre = "Paciente B",
            Apellido = "Prueba",
            UserName = "paciente.b@test.local",
            NormalizedUserName = "PACIENTE.B@TEST.LOCAL",
            Nutricionista = nutricionistaAjeno
        };

        context.AddRange(
            nutricionista,
            nutricionistaAjeno,
            paciente,
            pacienteAjeno
        );

        await context.SaveChangesAsync();
    }
}
