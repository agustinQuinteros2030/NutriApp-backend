using Microsoft.EntityFrameworkCore;
using NutriApi.Configuracion;
using NutriApi.Services.Pagos;
using NutriApi.Tests.Infraestructura;
using NutriApp.Data;
using NutriApp.Models.Pagos;
using NutriApp.Models.Usuarios;
using Xunit;

namespace NutriApi.Tests.Integracion.Pagos;

[Trait("Categoria", "Integracion")]
public class GestionCobrosServiceTests
{
    // ==========================================
    // DASHBOARD FINANCIERO
    // ==========================================

    [Fact]
    public void ResumenCuotas_NpgsqlAgregaSaldosYCuentaDeudoresEnSql()
    {
        var opciones = new DbContextOptionsBuilder<NutriAppDbContext>()
            .UseNpgsql("Host=localhost;Database=prueba")
            .Options;
        using var contexto = new NutriAppDbContext(opciones);
        var sql = new GestionCobrosService(contexto)
            .ConsultarResumenCuotas(1, new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 15))
            .ToQueryString();

        Assert.Contains("LEFT JOIN", sql);
        Assert.Contains("count(DISTINCT", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("sum(", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(2, sql.Split("GROUP BY").Length - 1);
    }

    [Fact]
    public async Task ObtenerDashboardAsync_VariosPagosPorCuota_CuentaLaEmisionUnaSolaVez()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();
        var (_, mes) = await CrearEscenarioAsync(bd);
        await using var contexto = bd.CrearContexto();
        contexto.PagosPacientes.AddRange(
            CrearPago(9, 3, mes, 5000m, cuotaId: 1),
            CrearPago(10, 3, mes, null, cuotaId: 1)
        );
        await contexto.SaveChangesAsync();

        var resultado = await new GestionCobrosService(contexto).ObtenerDashboardAsync(1, mes);

        Assert.NotNull(resultado.Datos);
        Assert.Equal(94000m, resultado.Datos.TotalCuotasEmitidasPeriodo);
        Assert.Equal(87000m, resultado.Datos.TotalPendiente);
        Assert.Equal(60000m, resultado.Datos.TotalVencido);
        Assert.Equal(3, resultado.Datos.CantidadCuotasVencidas);
        Assert.Equal(2, resultado.Datos.CantidadPacientesDeudores);
    }

    [Fact]
    public async Task ObtenerDashboardAsync_DatosValidos_CalculaIndicadores()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        var (hoy, mes) = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        var service = new GestionCobrosService(context);

        var resultado = await service.ObtenerDashboardAsync(1, mes);

        Assert.True(resultado.Exitoso);
        Assert.Equal(TipoErrorPago.Ninguno, resultado.TipoError);
        Assert.NotNull(resultado.Datos);

        var dashboard = resultado.Datos!;

        Assert.Equal(mes, dashboard.Periodo);
        Assert.Equal(hoy, dashboard.FechaCorte);

        Assert.Equal(27000m, dashboard.TotalCobradoPeriodo);
        Assert.Equal(4, dashboard.CantidadPagosPeriodo);
        Assert.Equal(1, dashboard.PagosSinMontoPeriodo);

        Assert.Equal(94000m, dashboard.TotalCuotasEmitidasPeriodo);

        Assert.Equal(92000m, dashboard.TotalPendiente);
        Assert.Equal(65000m, dashboard.TotalVencido);

        Assert.Equal(2, dashboard.CantidadPacientesDeudores);
        Assert.Equal(3, dashboard.CantidadCuotasVencidas);

        Assert.Equal(2, dashboard.CantidadCuotasPorVencer);
        Assert.Equal(18000m, dashboard.TotalPorVencer);

        Assert.Equal(6, dashboard.IngresosMensuales.Count);

        Assert.Equal(
            Enumerable.Range(0, 6)
                .Select(i => mes.AddMonths(i - 5))
                .ToArray(),
            dashboard.IngresosMensuales
                .Select(i => i.Periodo)
                .ToArray()
        );

        Assert.Equal(
            new[] { 0m, 0m, 0m, 3000m, 0m, 27000m },
            dashboard.IngresosMensuales
                .Select(i => i.TotalCobrado)
                .ToArray()
        );

        Assert.Equal(
            new[] { 0, 0, 0, 1, 0, 4 },
            dashboard.IngresosMensuales
                .Select(i => i.CantidadPagos)
                .ToArray()
        );

        Assert.Equal(
            new[] { 0, 0, 0, 0, 0, 1 },
            dashboard.IngresosMensuales
                .Select(i => i.PagosSinMonto)
                .ToArray()
        );
    }

    [Theory]
    [InlineData(2026, 12, 2)]
    [InlineData(1, 1, 1)]
    [InlineData(9999, 1, 1)]
    public async Task ObtenerDashboardAsync_PeriodoInvalido_RechazaConsulta(
        int anio,
        int mes,
        int dia)
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        await using var context = bd.CrearContexto();

        var service = new GestionCobrosService(context);

        var resultado = await service.ObtenerDashboardAsync(
            1,
            new DateOnly(anio, mes, dia)
        );

        VerificarError(
            resultado,
            "El período debe ser el primer día de un mes válido."
        );
    }

    // ==========================================
    // LISTADO DE DEUDORES
    // ==========================================

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CuotasPendientes_NpgsqlFiltraElSaldoEnSql(bool deudores)
    {
        var opciones = new DbContextOptionsBuilder<NutriAppDbContext>()
            .UseNpgsql("Host=localhost;Database=prueba")
            .Options;
        using var contexto = new NutriAppDbContext(opciones);
        var servicio = new GestionCobrosService(contexto);
        var hoy = new DateOnly(2026, 12, 15);
        var consulta = deudores
            ? servicio.ConsultarCuotasPendientes(1, "Ana", true, hoy)
            : servicio.ConsultarCuotasPendientes(1, desdeVencimiento: hoy, hastaVencimiento: hoy.AddDays(7))
                .OrderBy(c => c.FechaVencimiento).ThenBy(c => c.CuotaId);

        var sql = consulta.ToQueryString();
        Assert.Contains("LEFT JOIN", sql);
        Assert.Contains("HAVING", sql);
        Assert.Contains("sum(", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(deudores ? "ILIKE" : "ORDER BY", sql);
    }

    [Fact]
    public async Task CuotasPendientes_ExcluyeSaldadasYConservaAbonosParcialesYFuturos()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();
        var (hoy, mes) = await CrearEscenarioAsync(bd);
        await using var contexto = bd.CrearContexto();
        contexto.PagosPacientes.AddRange(
            CrearPago(9, 3, hoy, 20000m, cuotaId: 1),
            CrearPago(10, 3, hoy, 1000m, cuotaId: 6),
            CrearPago(11, 3, hoy, null, cuotaId: 6),
            CrearPago(12, 7, hoy, 10000m, cuotaId: 7)
        );
        contexto.CuotasPacientes.Add(CrearCuota(10, 3, mes.AddMonths(1), hoy.AddDays(2), 3000m));
        await contexto.SaveChangesAsync();

        var servicio = new GestionCobrosService(contexto);
        var deudores = await servicio.ObtenerDeudoresAsync(1, activo: true);
        var deudor = Assert.Single(deudores.Datos!);
        Assert.Equal(5, Assert.Single(deudor.CuotasVencidas).CuotaId);
        Assert.Equal(5000m, deudor.TotalVencido);
        Assert.Equal(15000m, deudor.TotalPendiente);

        var proximas = await servicio.ObtenerVencimientosAsync(1);
        Assert.NotNull(proximas.Datos);
        Assert.Equal(new[] { 6, 10 }, proximas.Datos.Select(c => c.CuotaId));
        Assert.Equal(7000m, proximas.Datos[0].SaldoPendiente);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ObtenerDeudoresAsync_FiltroActivo_RetornaDeudores(
        bool? activo)
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        var (hoy, _) = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        var service = new GestionCobrosService(context);

        var resultado = await service.ObtenerDeudoresAsync(
            1,
            buscar: null,
            activo: activo
        );

        Assert.True(resultado.Exitoso);
        Assert.NotNull(resultado.Datos);

        var deudores = resultado.Datos!;

        var idsEsperados = activo switch
        {
            true => new[] { 3 },
            false => new[] { 4 },
            null => new[] { 4, 3 }
        };

        Assert.Equal(
            idsEsperados,
            deudores.Select(d => d.PacienteId).ToArray()
        );

        foreach (var deudor in deudores)
        {
            if (deudor.PacienteId == 3)
            {
                Assert.Equal("Ana", deudor.Nombre);
                Assert.Equal("Álvarez", deudor.Apellido);
                Assert.True(deudor.Activo);

                Assert.Equal(25000m, deudor.TotalVencido);
                Assert.Equal(33000m, deudor.TotalPendiente);

                Assert.Equal(2, deudor.CantidadCuotasVencidas);

                Assert.Equal(
                    hoy.AddDays(-15),
                    deudor.VencimientoMasAntiguo
                );

                Assert.Equal(15, deudor.DiasVencido);

                Assert.Equal(
                    new[] { 5, 1 },
                    deudor.CuotasVencidas
                        .Select(c => c.CuotaId)
                        .ToArray()
                );

                Assert.Equal(
                    new[] { 5000m, 20000m },
                    deudor.CuotasVencidas
                        .Select(c => c.SaldoPendiente)
                        .ToArray()
                );
            }
            else
            {
                Assert.Equal("Bruno", deudor.Nombre);
                Assert.False(deudor.Activo);

                Assert.Equal(40000m, deudor.TotalVencido);
                Assert.Equal(40000m, deudor.TotalPendiente);

                Assert.Equal(1, deudor.CantidadCuotasVencidas);
                Assert.Equal(10, deudor.DiasVencido);

                var cuota = Assert.Single(deudor.CuotasVencidas);

                Assert.Equal(2, cuota.CuotaId);
                Assert.Equal(40000m, cuota.SaldoPendiente);
            }
        }
    }

    // ==========================================
    // PROXIMOS VENCIMIENTOS
    // ==========================================

    [Theory]
    [InlineData(1, 1)]
    [InlineData(7, 2)]
    [InlineData(8, 3)]
    [InlineData(90, 3)]
    public async Task ObtenerVencimientosAsync_RangoValido_RespetaLimites(
        int dias,
        int cantidadEsperada)
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        var (hoy, _) = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        var service = new GestionCobrosService(context);

        var resultado = await service.ObtenerVencimientosAsync(
            1,
            dias
        );

        Assert.True(resultado.Exitoso);
        Assert.NotNull(resultado.Datos);

        var cuotas = resultado.Datos!;

        Assert.Equal(cantidadEsperada, cuotas.Count);

        Assert.Equal(
            new[] { 6, 7, 8 }.Take(cantidadEsperada).ToArray(),
            cuotas.Select(c => c.CuotaId).ToArray()
        );

        Assert.Equal(
            new[] { 8000m, 10000m, 9000m }
                .Take(cantidadEsperada)
                .ToArray(),
            cuotas.Select(c => c.SaldoPendiente).ToArray()
        );

        Assert.All(cuotas, cuota =>
        {
            Assert.True(cuota.FechaVencimiento >= hoy);

            Assert.True(
                cuota.FechaVencimiento < hoy.AddDays(dias)
            );

            Assert.True(cuota.SaldoPendiente > 0m);
            Assert.NotEqual(9, cuota.PacienteId);
        });
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(91)]
    public async Task ObtenerVencimientosAsync_RangoInvalido_RechazaConsulta(
        int dias)
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        await using var context = bd.CrearContexto();

        var service = new GestionCobrosService(context);

        var resultado = await service.ObtenerVencimientosAsync(
            1,
            dias
        );

        VerificarError(
            resultado,
            "El rango debe ser de 1 a 90 días."
        );
    }

    // ==========================================
    // GESTION MENSUAL COMPLETA
    // ==========================================

    [Fact]
    public void ObtenerPacientesMensualAsync_NpgsqlUneCuotasYAgregaPagosEnSql()
    {
        var opciones = new DbContextOptionsBuilder<NutriAppDbContext>()
            .UseNpgsql("Host=localhost;Database=prueba")
            .Options;
        using var contexto = new NutriAppDbContext(opciones);
        var sql = new GestionCobrosService(contexto)
            .ConsultarGestionMensual(1, new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 15))
            .ToQueryString();

        Assert.Contains("LEFT JOIN", sql);
        Assert.Contains("sum(", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("count(", sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("PasswordHash", sql);
    }

    [Fact]
    public async Task ObtenerPacientesMensualAsync_DatosValidos_CalculaResumen()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        var (hoy, mes) = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        var service = new GestionCobrosService(context);

        var resultado = await service.ObtenerPacientesMensualAsync(
            1,
            mes
        );

        Assert.True(resultado.Exitoso);
        Assert.NotNull(resultado.Datos);

        var datos = resultado.Datos!;

        Assert.Equal(mes, datos.Periodo);
        Assert.Equal(hoy, datos.FechaCorte);

        Assert.Equal(7, datos.Pacientes.Count);

        Assert.DoesNotContain(
            datos.Pacientes,
            p => p.PacienteId == 9
        );

        var resumen = datos.Resumen;

        Assert.Equal(7, resumen.TotalPacientes);
        Assert.Equal(1, resumen.PacientesActivosSinCuota);

        Assert.Equal(4, resumen.CantidadCuotasEmitidas);
        Assert.Equal(1, resumen.CantidadCuotasAnuladas);

        Assert.Equal(94000m, resumen.TotalCuotasEmitidas);
        Assert.Equal(25000m, resumen.TotalAbonado);
        Assert.Equal(69000m, resumen.TotalPendiente);
        Assert.Equal(60000m, resumen.TotalVencido);

        var pacientes = datos.Pacientes
            .ToDictionary(p => p.PacienteId);

        var parcial = pacientes[3];

        Assert.Equal("Parcial", parcial.Estado);
        Assert.False(parcial.PuedeGenerarCuota);
        Assert.True(parcial.PuedeRegistrarCobro);

        Assert.NotNull(parcial.Cuota);
        Assert.True(parcial.Cuota!.Vencida);
        Assert.Equal(20000m, parcial.Cuota.SaldoPendiente);

        var vencida = pacientes[4];

        Assert.Equal("Vencida", vencida.Estado);
        Assert.False(vencida.Activo);
        Assert.True(vencida.PuedeRegistrarCobro);

        var pagada = pacientes[5];

        Assert.Equal("Pagada", pagada.Estado);
        Assert.False(pagada.PuedeRegistrarCobro);

        var anulada = pacientes[6];

        Assert.Equal("Anulada", anulada.Estado);
        Assert.False(anulada.PuedeGenerarCuota);
        Assert.False(anulada.PuedeRegistrarCobro);

        var sinCuota = pacientes[7];

        Assert.Equal("SinCuota", sinCuota.Estado);
        Assert.True(sinCuota.PuedeGenerarCuota);
        Assert.False(sinCuota.PuedeRegistrarCobro);
        Assert.Null(sinCuota.Cuota);

        var inactivoSinCuota = pacientes[8];

        Assert.Equal("SinCuota", inactivoSinCuota.Estado);
        Assert.False(inactivoSinCuota.Activo);
        Assert.False(inactivoSinCuota.PuedeGenerarCuota);

        var pendiente = pacientes[10];

        Assert.Equal("Pendiente", pendiente.Estado);
        Assert.True(pendiente.PuedeRegistrarCobro);

        Assert.NotNull(pendiente.Cuota);
        Assert.Equal(9000m, pendiente.Cuota!.SaldoPendiente);
    }

    // ==========================================
    // FILTROS POR ESTADO FINANCIERO
    // ==========================================

    [Theory]
    [InlineData("SinCuota", 7, 8)]
    [InlineData("Pendiente", 10, 0)]
    [InlineData("Parcial", 3, 0)]
    [InlineData("Pagada", 5, 0)]
    [InlineData("  VENCIDA  ", 3, 4)]
    [InlineData("Anulada", 6, 0)]
    public async Task ObtenerPacientesMensualAsync_FiltroEstado_FiltraPacientes(
        string estado,
        int paciente1,
        int paciente2)
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        var (_, mes) = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        var service = new GestionCobrosService(context);

        var resultado = await service.ObtenerPacientesMensualAsync(
            1,
            mes,
            estado: estado
        );

        Assert.True(resultado.Exitoso);
        Assert.NotNull(resultado.Datos);

        var idsEsperados = paciente2 == 0
            ? new[] { paciente1 }
            : new[] { paciente1, paciente2 };

        Assert.Equal(
            idsEsperados.OrderBy(id => id).ToArray(),
            resultado.Datos!.Pacientes
                .Select(p => p.PacienteId)
                .OrderBy(id => id)
                .ToArray()
        );

        VerificarResumenGeneral(resultado.Datos.Resumen);
    }

    // ==========================================
    // FILTROS POR ESTADO DEL PACIENTE
    // ==========================================

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ObtenerPacientesMensualAsync_FiltroActivo_FiltraPacientes(
        bool activo)
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        var (_, mes) = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        var service = new GestionCobrosService(context);

        var resultado = await service.ObtenerPacientesMensualAsync(
            1,
            mes,
            activo: activo
        );

        Assert.True(resultado.Exitoso);
        Assert.NotNull(resultado.Datos);

        var pacientes = resultado.Datos!.Pacientes;

        var idsEsperados = activo
            ? new[] { 3, 5, 6, 7, 10 }
            : new[] { 4, 8 };

        Assert.Equal(
            idsEsperados,
            pacientes.Select(p => p.PacienteId)
                .OrderBy(id => id)
                .ToArray()
        );

        Assert.All(
            pacientes,
            p => Assert.Equal(activo, p.Activo)
        );

        VerificarResumenGeneral(resultado.Datos.Resumen);
    }

    // ==========================================
    // BUSCADOR MENSUAL
    // ==========================================

    [Theory]
    [InlineData("  ANA ALVAREZ  ")]
    [InlineData("alvarez ana")]
    public async Task ObtenerPacientesMensualAsync_BusquedaNormalizada_EncuentraPaciente(
        string buscar)
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        var (_, mes) = await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        var service = new GestionCobrosService(context);

        var resultado = await service.ObtenerPacientesMensualAsync(
            1,
            mes,
            buscar: buscar
        );

        Assert.True(resultado.Exitoso);
        Assert.NotNull(resultado.Datos);

        var paciente = Assert.Single(resultado.Datos!.Pacientes);

        Assert.Equal(3, paciente.PacienteId);
        Assert.Equal("Ana", paciente.Nombre);
        Assert.Equal("Álvarez", paciente.Apellido);

        VerificarResumenGeneral(resultado.Datos.Resumen);
    }

    // ==========================================
    // VALIDACIONES DE GESTION MENSUAL
    // ==========================================

    [Theory]
    [InlineData("PeriodoVacio")]
    [InlineData("PeriodoInvalido")]
    [InlineData("EstadoInvalido")]
    public async Task ObtenerPacientesMensualAsync_DatosInvalidos_RechazaConsulta(
        string escenario)
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        await using var context = bd.CrearContexto();

        var service = new GestionCobrosService(context);

        var periodo = new DateOnly(2026, 12, 1);

        string? estado = null;

        string mensaje;

        switch (escenario)
        {
            case "PeriodoVacio":
                periodo = default;

                mensaje =
                    "El período debe ser el primer día del mes.";

                break;

            case "PeriodoInvalido":
                periodo = periodo.AddDays(1);

                mensaje =
                    "El período debe ser el primer día del mes.";

                break;

            case "EstadoInvalido":
                estado = "EstadoDesconocido";

                mensaje =
                    "El estado financiero no es válido.";

                break;

            default:
                throw new ArgumentException(nameof(escenario));
        }

        var resultado = await service.ObtenerPacientesMensualAsync(
            1,
            periodo,
            estado: estado
        );

        VerificarError(resultado, mensaje);
    }

    // ==========================================
    // AUSENCIA DE REGISTROS
    // ==========================================

    [Fact]
    public async Task Consultas_SinRegistros_RetornanResultadosVacios()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        await using var context = bd.CrearContexto();

        var service = new GestionCobrosService(context);

        var dashboard = await service.ObtenerDashboardAsync(1);

        var deudores = await service.ObtenerDeudoresAsync(1);

        var vencimientos = await service.ObtenerVencimientosAsync(1);

        var mensual = await service.ObtenerPacientesMensualAsync(1);

        Assert.True(dashboard.Exitoso);
        Assert.NotNull(dashboard.Datos);

        var datos = dashboard.Datos!;

        Assert.Equal(0m, datos.TotalCobradoPeriodo);
        Assert.Equal(0m, datos.TotalCuotasEmitidasPeriodo);
        Assert.Equal(0m, datos.TotalPendiente);
        Assert.Equal(0m, datos.TotalVencido);
        Assert.Equal(0m, datos.TotalPorVencer);

        Assert.Equal(0, datos.CantidadPagosPeriodo);
        Assert.Equal(0, datos.CantidadPacientesDeudores);
        Assert.Equal(0, datos.CantidadCuotasVencidas);
        Assert.Equal(0, datos.CantidadCuotasPorVencer);

        Assert.Equal(6, datos.IngresosMensuales.Count);

        Assert.All(datos.IngresosMensuales, ingreso =>
        {
            Assert.Equal(0m, ingreso.TotalCobrado);
            Assert.Equal(0, ingreso.CantidadPagos);
            Assert.Equal(0, ingreso.PagosSinMonto);
        });

        Assert.True(deudores.Exitoso);
        Assert.NotNull(deudores.Datos);
        Assert.Empty(deudores.Datos!);

        Assert.True(vencimientos.Exitoso);
        Assert.NotNull(vencimientos.Datos);
        Assert.Empty(vencimientos.Datos!);

        Assert.True(mensual.Exitoso);
        Assert.NotNull(mensual.Datos);
        Assert.Empty(mensual.Datos!.Pacientes);

        Assert.Equal(0, mensual.Datos.Resumen.TotalPacientes);
        Assert.Equal(0m, mensual.Datos.Resumen.TotalPendiente);
        Assert.Equal(0m, mensual.Datos.Resumen.TotalVencido);

        Assert.Equal(datos.Periodo, mensual.Datos.Periodo);
    }

    // ==========================================
    // ASERCIONES AUXILIARES
    // ==========================================

    private static void VerificarError<T>(
        ResultadoPago<T> resultado,
        string mensaje)
    {
        Assert.False(resultado.Exitoso);

        Assert.Equal(
            TipoErrorPago.Validacion,
            resultado.TipoError
        );

        Assert.Equal(mensaje, resultado.Error);
        Assert.Null(resultado.Datos);
    }

    private static void VerificarResumenGeneral(
        NutriApi.DTOs.Pagos.ResumenGestionMensualDto resumen)
    {
        Assert.Equal(7, resumen.TotalPacientes);
        Assert.Equal(1, resumen.PacientesActivosSinCuota);

        Assert.Equal(4, resumen.CantidadCuotasEmitidas);
        Assert.Equal(1, resumen.CantidadCuotasAnuladas);

        Assert.Equal(94000m, resumen.TotalCuotasEmitidas);
        Assert.Equal(25000m, resumen.TotalAbonado);
        Assert.Equal(69000m, resumen.TotalPendiente);
        Assert.Equal(60000m, resumen.TotalVencido);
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

    // ==========================================
    // ENTIDADES AUXILIARES
    // ==========================================

    private static Paciente CrearPaciente(
        int id,
        Nutricionista nutricionista,
        string nombre,
        string apellido,
        bool activo = true)
    {
        return new Paciente
        {
            Id = id,
            Nombre = nombre,
            Apellido = apellido,

            UserName = $"paciente{id}@test.local",
            NormalizedUserName = $"PACIENTE{id}@TEST.LOCAL",

            Nutricionista = nutricionista,
            Activo = activo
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
        DateOnly fecha,
        decimal? monto,
        int? cuotaId = null)
    {
        return new PagoPaciente
        {
            Id = id,
            PacienteId = pacienteId,

            FechaPago = fecha,
            ProximoVencimiento = fecha.AddDays(30),

            Monto = monto,
            CuotaPacienteId = cuotaId,

            MetodoPago = "Transferencia",

            ClaveIdempotencia = cuotaId.HasValue
                ? Guid.NewGuid()
                : null
        };
    }

    // ==========================================
    // ESCENARIO FINANCIERO
    // ==========================================

    private static async Task<(DateOnly Hoy, DateOnly Mes)>
        CrearEscenarioAsync(BaseDatosPruebas bd)
    {
        await using var context = bd.CrearContexto();

        var hoy = ObtenerHoy();

        var mes = new DateOnly(
            hoy.Year,
            hoy.Month,
            1
        ).AddMonths(-1);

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

        context.AddRange(
            nutricionista,
            otroNutricionista,

            CrearPaciente(3, nutricionista, "Ana", "Álvarez"),

            CrearPaciente(
                4, nutricionista, "Bruno", "Benitez",
                activo: false
            ),

            CrearPaciente(5, nutricionista, "Carla", "Cruz"),

            CrearPaciente(6, nutricionista, "Diego", "Diaz"),

            CrearPaciente(7, nutricionista, "Elena", "Estevez"),

            CrearPaciente(
                8, nutricionista, "Fabio", "Flores",
                activo: false
            ),

            CrearPaciente(
                9, otroNutricionista, "Paciente", "Ajeno"
            ),

            CrearPaciente(10, nutricionista, "Gina", "Gomez")
        );

        context.CuotasPacientes.AddRange(

            // Cuota parcialmente pagada y vencida.

            CrearCuota(
                1, 3, mes,
                hoy.AddDays(-5), 30000m
            ),

            // Cuota vencida de paciente inactivo.

            CrearCuota(
                2, 4, mes,
                hoy.AddDays(-10), 40000m
            ),

            // Cuota completamente pagada.

            CrearCuota(
                3, 5, mes,
                hoy.AddDays(-5), 15000m
            ),

            // Cuota anulada.

            CrearCuota(
                4, 6, mes,
                hoy.AddDays(-20), 12000m,
                anulada: true
            ),

            // Otra cuota vencida de Ana.

            CrearCuota(
                5, 3, mes.AddMonths(-1),
                hoy.AddDays(-15), 5000m
            ),

            // Cuota que vence hoy.

            CrearCuota(
                6, 3, mes.AddMonths(-2),
                hoy, 8000m
            ),

            // Cuota que vence dentro de seis días.

            CrearCuota(
                7, 7, mes.AddMonths(-1),
                hoy.AddDays(6), 10000m
            ),

            // Cuota que vence exactamente en siete días.

            CrearCuota(
                8, 10, mes,
                hoy.AddDays(7), 9000m
            ),

            // Cuota de otro nutricionista.

            CrearCuota(
                9, 9, mes,
                hoy.AddDays(-10), 999999m
            )
        );

        context.PagosPacientes.AddRange(

            // Pagos del período seleccionado.

            CrearPago(1, 3, mes, 10000m, cuotaId: 1),

            CrearPago(2, 5, mes, 15000m, cuotaId: 3),

            CrearPago(3, 3, mes, 2000m),

            CrearPago(4, 3, mes, null),

            // Pago dentro del historial de seis meses.

            CrearPago(5, 3, mes.AddMonths(-2), 3000m),

            // Pago anterior al historial consultado.

            CrearPago(6, 3, mes.AddMonths(-6), 999m),

            // Pago posterior al período consultado.

            CrearPago(7, 3, mes.AddMonths(1), 777m),

            // Pago perteneciente a otro nutricionista.

            CrearPago(8, 9, mes, 99999m)
        );

        await context.SaveChangesAsync();

        return (hoy, mes);
    }
}