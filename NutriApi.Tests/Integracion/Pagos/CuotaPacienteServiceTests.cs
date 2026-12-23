using Microsoft.EntityFrameworkCore;
using NutriApi.Configuracion;
using NutriApi.DTOs.Pagos;
using NutriApi.Services.Pagos;
using NutriApi.Tests.Infraestructura;
using NutriApp.Data;
using NutriApp.Enums.Pagos;
using NutriApp.Models.Pagos;
using NutriApp.Models.Usuarios;
using Xunit;

namespace NutriApi.Tests.Integracion.Pagos;

[Trait("Categoria", "Integracion")]
public class CuotaPacienteServiceTests
{
    [Fact]
    public void ConsultaCobro_NpgsqlAgregaPagosYBuscaClaveEnUnaConsulta()
    {
        using var db = new NutriAppDbContext(new DbContextOptionsBuilder<NutriAppDbContext>()
            .UseNpgsql("Host=localhost;Database=prueba").Options);
        var sql = new CuotaPacienteService(db).ConsultarCobro(1, 3, 1, Guid.NewGuid()).ToQueryString();
        Assert.Contains("sum(", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("count(", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("ClaveIdempotencia", sql);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(null)]
    public async Task ConsultaCobro_SeparaSaldoDeCuotaYClaveDelPaciente(int? cuotaPrevia)
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();
        await CrearEscenarioAsync(bd);
        await using var db = bd.CrearContexto();
        var hoy = ObtenerHoy();
        var mes = PrimerDiaMes(hoy);
        var clave = Guid.NewGuid();
        db.CuotasPacientes.AddRange(
            CrearCuota(1, 3, mes, hoy, 30000m, false),
            CrearCuota(2, 3, mes.AddMonths(1), hoy, 30000m, false));
        var primero = CrearPago(1, 3, 1, 5000m, hoy);
        var segundo = CrearPago(2, 3, 2, 7000m, hoy);
        if (cuotaPrevia == 1) primero.ClaveIdempotencia = clave;
        if (cuotaPrevia == 2) segundo.ClaveIdempotencia = clave;
        db.PagosPacientes.AddRange(primero, segundo, CrearPago(3, 3, 1, null, hoy));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var servicio = new CuotaPacienteService(db);
        Assert.Null(await servicio.ConsultarCobro(2, 3, 1, clave).SingleOrDefaultAsync());
        var datos = await servicio.ConsultarCobro(1, 3, 1, clave).SingleAsync();
        Assert.Equal(5000m, datos.Abonado);
        Assert.Equal(2, datos.Cantidad);
        if (cuotaPrevia is null) Assert.Null(datos.PagoExistente);
        else Assert.Equal(cuotaPrevia, datos.PagoExistente?.CuotaPacienteId);
        Assert.Same(datos.Cuota, Assert.Single(db.ChangeTracker.Entries()).Entity);
    }

    // ==========================================
    // ESTADOS FINANCIEROS
    // ==========================================

    [Theory]
    [InlineData(10, 0, false, EstadoCuotaPaciente.Pendiente, 30000, false)]
    [InlineData(0, 0, false, EstadoCuotaPaciente.Pendiente, 30000, false)]
    [InlineData(-5, 0, false, EstadoCuotaPaciente.Vencida, 30000, true)]
    [InlineData(10, 10000, false, EstadoCuotaPaciente.Parcial, 20000, false)]
    [InlineData(-5, 10000, false, EstadoCuotaPaciente.Parcial, 20000, true)]
    [InlineData(-5, 30000, false, EstadoCuotaPaciente.Pagada, 0, false)]
    [InlineData(-5, 35000, false, EstadoCuotaPaciente.Pagada, 0, false)]
    [InlineData(-5, 0, true, EstadoCuotaPaciente.Anulada, 0, false)]
    public async Task ObtenerPorIdAsync_DiferentesSaldos_ClasificaEstado(
        int dias,
        int abonado,
        bool anulada,
        EstadoCuotaPaciente estadoEsperado,
        int saldoEsperado,
        bool vencida)
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        await CrearEscenarioAsync(bd);

        var hoy = ObtenerHoy();
        var periodo = PrimerDiaMes(hoy);

        await using (var inicial = bd.CrearContexto())
        {
            inicial.CuotasPacientes.Add(
                CrearCuota(
                    1, 3, periodo,
                    hoy.AddDays(dias),
                    30000m,
                    anulada
                )
            );

            if (abonado > 0)
            {
                inicial.PagosPacientes.Add(
                    CrearPago(1, 3, 1, abonado, hoy)
                );
            }

            await inicial.SaveChangesAsync();
        }

        await using var context = bd.CrearContexto();

        var service = new CuotaPacienteService(context);

        var resultado = await service.ObtenerPorIdAsync(1, 3, 1);

        Assert.True(resultado.Exitoso);
        Assert.Equal(TipoErrorPago.Ninguno, resultado.TipoError);
        Assert.NotNull(resultado.Datos);

        var cuota = resultado.Datos!;

        Assert.Equal(1, cuota.Id);
        Assert.Equal(3, cuota.PacienteId);
        Assert.Equal("Cuota mensual", cuota.Concepto);
        Assert.Equal(periodo, cuota.Periodo);

        Assert.Equal(30000m, cuota.Monto);
        Assert.Equal((decimal)abonado, cuota.MontoAbonado);
        Assert.Equal((decimal)saldoEsperado, cuota.SaldoPendiente);

        Assert.Equal(estadoEsperado, cuota.Estado);
        Assert.Equal(vencida, cuota.Vencida);

        Assert.Equal(
            hoy.AddDays(dias),
            cuota.FechaVencimiento
        );

        Assert.Equal(
            vencida ? -dias : 0,
            cuota.DiasVencida
        );

        Assert.Equal(
            abonado > 0 ? 1 : 0,
            cuota.CantidadPagos
        );
    }

    // ==========================================
    // LISTADO DE CUOTAS
    // ==========================================

    [Fact]
    public async Task ObtenerTodasAsync_PacienteValido_OrdenaPorPeriodo()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        await CrearEscenarioAsync(bd);

        var hoy = ObtenerHoy();
        var periodo = PrimerDiaMes(hoy);

        await using (var inicial = bd.CrearContexto())
        {
            inicial.CuotasPacientes.AddRange(
                CrearCuota(
                    1, 3, periodo.AddMonths(-2),
                    hoy.AddDays(-20), 20000m
                ),

                CrearCuota(
                    2, 3, periodo.AddMonths(-1),
                    hoy.AddDays(-5), 30000m
                ),

                CrearCuota(
                    3, 3, periodo,
                    hoy.AddDays(10), 40000m
                ),

                CrearCuota(
                    4, 4, periodo,
                    hoy.AddDays(-10), 99999m
                )
            );

            inicial.PagosPacientes.AddRange(
                CrearPago(1, 3, 2, 10000m, hoy),
                CrearPago(2, 3, 2, 5000m, hoy),
                CrearPago(3, 3, 2, null, hoy),
                CrearPago(4, 3, 1, 20000m, hoy)
            );

            await inicial.SaveChangesAsync();
        }

        await using var context = bd.CrearContexto();

        var service = new CuotaPacienteService(context);

        var resultado = await service.ObtenerTodasAsync(1, 3);

        Assert.True(resultado.Exitoso);
        Assert.NotNull(resultado.Datos);

        var cuotas = resultado.Datos!;

        Assert.Equal(3, cuotas.Count);

        Assert.Equal(
            new[] { 3, 2, 1 },
            cuotas.Select(c => c.Id).ToArray()
        );

        Assert.Equal(
            new[]
            {
                EstadoCuotaPaciente.Pendiente,
                EstadoCuotaPaciente.Parcial,
                EstadoCuotaPaciente.Pagada
            },
            cuotas.Select(c => c.Estado).ToArray()
        );

        Assert.Equal(40000m, cuotas[0].SaldoPendiente);
        Assert.Equal(15000m, cuotas[1].SaldoPendiente);
        Assert.Equal(0m, cuotas[2].SaldoPendiente);

        Assert.Equal(15000m, cuotas[1].MontoAbonado);
        Assert.Equal(3, cuotas[1].CantidadPagos);

        Assert.True(cuotas[1].Vencida);
        Assert.Equal(5, cuotas[1].DiasVencida);

        Assert.False(cuotas[2].Vencida);

        Assert.All(cuotas, c => Assert.Equal(3, c.PacienteId));
        Assert.DoesNotContain(cuotas, c => c.Id == 4);
    }

    [Fact]
    public async Task ObtenerTodasAsync_SinCuotas_RetornaListaVacia()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        await CrearEscenarioAsync(bd);

        await using var context = bd.CrearContexto();

        var service = new CuotaPacienteService(context);

        var resultado = await service.ObtenerTodasAsync(1, 3);

        Assert.True(resultado.Exitoso);
        Assert.NotNull(resultado.Datos);
        Assert.Empty(resultado.Datos!);
    }

    // ==========================================
    // AISLAMIENTO DE CONSULTAS
    // ==========================================

    [Theory]
    [InlineData("Listado", 1, 4, 1)]
    [InlineData("Listado", 1, 999, 1)]
    [InlineData("Detalle", 2, 3, 1)]
    [InlineData("Detalle", 1, 5, 1)]
    [InlineData("Detalle", 1, 3, 999)]
    public async Task Consultas_PertenenciaIncorrecta_RechazaSolicitud(
        string operacion,
        int nutricionistaId,
        int pacienteId,
        int cuotaId)
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        await CrearEscenarioAsync(bd);
        await InsertarCuotaAsync(bd);

        await using var context = bd.CrearContexto();

        var service = new CuotaPacienteService(context);

        if (operacion == "Listado")
        {
            var resultado = await service.ObtenerTodasAsync(
                nutricionistaId,
                pacienteId
            );

            VerificarError(
                resultado,
                TipoErrorPago.NoEncontrado,
                "Paciente no encontrado."
            );
        }
        else
        {
            var resultado = await service.ObtenerPorIdAsync(
                nutricionistaId,
                pacienteId,
                cuotaId
            );

            VerificarError(
                resultado,
                TipoErrorPago.NoEncontrado,
                "Cuota no encontrada."
            );
        }
    }

    // ==========================================
    // MODIFICACIONES NO AUTORIZADAS
    // ==========================================

    [Theory]
    [InlineData("Crear", true)]
    [InlineData("Crear", false)]
    [InlineData("Editar", true)]
    [InlineData("Editar", false)]
    [InlineData("Anular", true)]
    [InlineData("Anular", false)]
    [InlineData("RegistrarPago", true)]
    [InlineData("RegistrarPago", false)]
    public async Task Modificaciones_PacienteNoAutorizado_NoModificaDatos(
        string operacion,
        bool nutricionistaAjeno)
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        await CrearEscenarioAsync(bd);
        await InsertarCuotaAsync(bd);

        await using var context = bd.CrearContexto();

        var service = new CuotaPacienteService(context);

        int n = nutricionistaAjeno ? 2 : 1;
        int p = nutricionistaAjeno ? 3 : int.MaxValue;

        var dto = CrearDtoValido();

        dto.Monto = 99999m;
        dto.Concepto = "Cuota modificada";

        switch (operacion)
        {
            case "Crear":
                VerificarError(
                    await service.CrearAsync(n, p, dto),
                    TipoErrorPago.NoEncontrado,
                    "Paciente no encontrado."
                );
                break;

            case "Editar":
                VerificarError(
                    await service.EditarAsync(n, p, 1, dto),
                    TipoErrorPago.NoEncontrado,
                    "Cuota no encontrada."
                );
                break;

            case "Anular":
                VerificarError(
                    await service.AnularAsync(n, p, 1),
                    TipoErrorPago.NoEncontrado,
                    "Cuota no encontrada."
                );
                break;

            case "RegistrarPago":
                VerificarError(
                    await service.RegistrarPagoAsync(
                        n, p, 1,
                        new RegistrarPagoCuotaDto
                        {
                            ClaveIdempotencia = Guid.NewGuid(),
                            Monto = 10000m,
                            FechaPago = ObtenerHoy(),
                            MetodoPago = "Transferencia"
                        }
                    ),
                    TipoErrorPago.NoEncontrado,
                    "Cuota no encontrada."
                );
                break;

            default:
                throw new ArgumentException(nameof(operacion));
        }

        await using var verificacion = bd.CrearContexto();

        var cuota = await verificacion.CuotasPacientes
            .SingleAsync();

        Assert.Equal(1, cuota.Id);
        Assert.Equal(3, cuota.PacienteId);
        Assert.Equal(30000m, cuota.Monto);
        Assert.Equal("Cuota mensual", cuota.Concepto);

        Assert.False(cuota.Anulada);
        Assert.Null(cuota.FechaActualizacion);

        Assert.Empty(
            await verificacion.PagosPacientes.ToListAsync()
        );
    }

    // ==========================================
    // GENERACION MASIVA: VALIDACIONES
    // ==========================================

    [Theory]
    [InlineData("PacientesNulos", "Seleccioná entre 1 y 100 pacientes.")]
    [InlineData("PacientesVacios", "Seleccioná entre 1 y 100 pacientes.")]
    [InlineData("DemasiadosPacientes", "Seleccioná entre 1 y 100 pacientes.")]
    [InlineData("PacienteNulo", "La selección contiene pacientes inválidos o repetidos.")]
    [InlineData("PacienteCero", "La selección contiene pacientes inválidos o repetidos.")]
    [InlineData("PacienteNegativo", "La selección contiene pacientes inválidos o repetidos.")]
    [InlineData("PacienteRepetido", "La selección contiene pacientes inválidos o repetidos.")]
    [InlineData("ConceptoVacio", "El concepto es obligatorio.")]
    [InlineData("ConceptoLargo", "El concepto no puede superar los 150 caracteres.")]
    [InlineData("PeriodoVacio", "El período debe representar el primer día del mes.")]
    [InlineData("PeriodoInvalido", "El período debe representar el primer día del mes.")]
    [InlineData("MontoCero", "El monto de la cuota no es válido.")]
    [InlineData("MontoNegativo", "El monto de la cuota no es válido.")]
    [InlineData("MontoExcesivo", "El monto de la cuota no es válido.")]
    [InlineData("MontoTresDecimales", "El monto admite hasta dos decimales.")]
    [InlineData("VencimientoVacio", "La fecha de vencimiento es obligatoria.")]
    [InlineData("ObservacionesLargas", "Las observaciones no pueden superar los 1000 caracteres.")]
    public async Task GenerarMasivasAsync_DatosInvalidos_RechazaSolicitud(
        string escenario,
        string mensajeEsperado)
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        await CrearEscenarioAsync(bd);

        var dto = CrearDtoMasivoValido();

        switch (escenario)
        {
            case "PacientesNulos":
                dto.Pacientes = null;
                break;

            case "PacientesVacios":
                dto.Pacientes!.Clear();
                break;

            case "DemasiadosPacientes":
                dto.Pacientes = Enumerable.Range(1, 101)
                    .Select(id => new GenerarCuotaPacienteItemDto
                    {
                        PacienteId = id
                    })
                    .ToList();
                break;

            case "PacienteNulo":
                dto.Pacientes!.Add(null!);
                break;

            case "PacienteCero":
                dto.Pacientes![0].PacienteId = 0;
                break;

            case "PacienteNegativo":
                dto.Pacientes![0].PacienteId = -1;
                break;

            case "PacienteRepetido":
                dto.Pacientes!.Add(
                    new GenerarCuotaPacienteItemDto
                    {
                        PacienteId = 3
                    }
                );
                break;

            case "ConceptoVacio":
                dto.Concepto = "   ";
                break;

            case "ConceptoLargo":
                dto.Concepto = new string('A', 151);
                break;

            case "PeriodoVacio":
                dto.Periodo = default;
                break;

            case "PeriodoInvalido":
                dto.Periodo = dto.Periodo.AddDays(1);
                break;

            case "MontoCero":
                dto.Monto = 0m;
                break;

            case "MontoNegativo":
                dto.Monto = -100m;
                break;

            case "MontoExcesivo":
                dto.Monto = 10000000000000000m;
                break;

            case "MontoTresDecimales":
                dto.Monto = 10000.123m;
                break;

            case "VencimientoVacio":
                dto.FechaVencimiento = default;
                break;

            case "ObservacionesLargas":
                dto.Observaciones = new string('A', 1001);
                break;

            default:
                throw new ArgumentException(nameof(escenario));
        }

        await using var context = bd.CrearContexto();

        var service = new CuotaPacienteService(context);

        var resultado = await service.GenerarMasivasAsync(
            1,
            dto
        );

        VerificarError(
            resultado,
            TipoErrorPago.Validacion,
            mensajeEsperado
        );

        Assert.Empty(
            await context.CuotasPacientes.ToListAsync()
        );

        Assert.Empty(
            await context.PagosPacientes.ToListAsync()
        );
    }

    // ==========================================
    // GENERACION MASIVA: AISLAMIENTO
    // ==========================================

    [Fact]
    public async Task GenerarMasivasAsync_PacientesNoAutorizados_RechazaCadaItem()
    {
        await using var bd = await BaseDatosPruebas.CrearAsync();

        await CrearEscenarioAsync(bd);

        var dto = CrearDtoMasivoValido();

        dto.Pacientes = new List<GenerarCuotaPacienteItemDto>
        {
            new GenerarCuotaPacienteItemDto
            {
                PacienteId = 4
            },

            new GenerarCuotaPacienteItemDto
            {
                PacienteId = 999
            }
        };

        await using var context = bd.CrearContexto();

        var service = new CuotaPacienteService(context);

        var resultado = await service.GenerarMasivasAsync(
            1,
            dto
        );

        Assert.True(resultado.Exitoso);
        Assert.Equal(TipoErrorPago.Ninguno, resultado.TipoError);
        Assert.NotNull(resultado.Datos);

        var datos = resultado.Datos!;

        Assert.Equal(dto.Periodo, datos.Periodo);

        Assert.Equal(2, datos.TotalSolicitadas);
        Assert.Equal(0, datos.Creadas);
        Assert.Equal(0, datos.Omitidas);
        Assert.Equal(2, datos.Rechazadas);

        Assert.Equal(0m, datos.TotalEmitido);

        Assert.Equal(
            new[] { 4, 999 },
            datos.Resultados.Select(r => r.PacienteId).ToArray()
        );

        Assert.All(datos.Resultados, item =>
        {
            Assert.Equal("Rechazada", item.Estado);
            Assert.Equal("Paciente no encontrado.", item.Mensaje);
            Assert.Null(item.Cuota);
        });

        await using var verificacion = bd.CrearContexto();

        Assert.Empty(
            await verificacion.CuotasPacientes.ToListAsync()
        );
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

    private static GuardarCuotaPacienteDto CrearDtoValido()
    {
        var hoy = ObtenerHoy();

        return new GuardarCuotaPacienteDto
        {
            Concepto = "Cuota mensual",
            Periodo = PrimerDiaMes(hoy),
            Monto = 30000m,
            FechaVencimiento = hoy.AddDays(10),
            Observaciones = "Observaciones de prueba"
        };
    }

    private static GenerarCuotasMasivasDto CrearDtoMasivoValido()
    {
        var dto = CrearDtoValido();

        return new GenerarCuotasMasivasDto
        {
            Concepto = dto.Concepto,
            Periodo = dto.Periodo,
            Monto = dto.Monto,
            FechaVencimiento = dto.FechaVencimiento,
            Observaciones = dto.Observaciones,

            Pacientes = new List<GenerarCuotaPacienteItemDto>
            {
                new GenerarCuotaPacienteItemDto
                {
                    PacienteId = 3
                }
            }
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
            FechaVencimiento = vencimiento,
            Concepto = "Cuota mensual",
            Monto = monto,
            Anulada = anulada
        };
    }

    private static PagoPaciente CrearPago(
        int id,
        int pacienteId,
        int cuotaId,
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
            ClaveIdempotencia = Guid.NewGuid()
        };
    }

    private static async Task InsertarCuotaAsync(
        BaseDatosPruebas bd)
    {
        await using var context = bd.CrearContexto();

        var hoy = ObtenerHoy();

        context.CuotasPacientes.Add(
            CrearCuota(
                1,
                3,
                PrimerDiaMes(hoy),
                hoy.AddDays(10),
                30000m
            )
        );

        await context.SaveChangesAsync();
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
            Activo = true
        };

        var pacienteAjeno = new Paciente
        {
            Id = 4,
            Nombre = "Paciente B",
            Apellido = "Prueba",
            UserName = "paciente.b@test.local",
            NormalizedUserName = "PACIENTE.B@TEST.LOCAL",
            Nutricionista = otroNutricionista,
            Activo = true
        };

        var otroPacientePropio = new Paciente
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
            pacienteAjeno,
            otroPacientePropio
        );

        await context.SaveChangesAsync();
    }
}
