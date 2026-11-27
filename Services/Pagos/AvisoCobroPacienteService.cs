using Microsoft.EntityFrameworkCore;
using NutriApi.Configuracion;
using NutriApi.DTOs.Pagos;
using NutriApp.Data;

namespace NutriApi.Services.Pagos;

public class AvisoCobroPacienteService : IAvisoCobroPacienteService
{
    private readonly NutriAppDbContext _context;

    private const int DiasAvisoVencimiento = 7;

    public AvisoCobroPacienteService(NutriAppDbContext context)
    {
        _context = context;
    }

    // ==========================================
    // OBTENER AVISO FINANCIERO
    // ==========================================

    public async Task<ResultadoPago<AvisoCobroPacienteDto>> ObtenerAsync(
        int pacienteId,
        CancellationToken cancellationToken = default
    )
    {
        // ==========================================
        // VALIDAR PACIENTE
        // ==========================================

        var pacienteExiste = await _context
            .Pacientes.AsNoTracking()
            .AnyAsync(p => p.Id == pacienteId, cancellationToken);

        if (!pacienteExiste)
        {
            return new ResultadoPago<AvisoCobroPacienteDto>
            {
                Exitoso = false,

                Error = "Paciente no encontrado.",

                TipoError = TipoErrorPago.NoEncontrado,
            };
        }

        // ==========================================
        // FECHA ACTUAL
        // ==========================================

        var hoy = ObtenerHoy();

        var limiteAviso = hoy.AddDays(DiasAvisoVencimiento);

        // ==========================================
        // CONSULTAR CUOTAS
        // ==========================================

        var cuotas = await _context
            .CuotasPacientes.AsNoTracking()
            .Where(c =>
                c.PacienteId == pacienteId && !c.Anulada && c.FechaVencimiento <= limiteAviso
            )
            .Select(c => new
            {
                c.Id,

                c.Periodo,

                c.FechaVencimiento,

                SaldoPendiente = c.Monto - (c.Pagos.Sum(p => p.Monto) ?? 0m),
            })
            .ToListAsync(cancellationToken);

        // ==========================================
        // CUOTAS CON SALDO PENDIENTE
        // ==========================================

        var pendientes = cuotas
            .Where(c => c.SaldoPendiente > 0m)
            .OrderBy(c => c.FechaVencimiento)
            .ThenBy(c => c.Id)
            .ToList();

        // ==========================================
        // CUOTAS VENCIDAS
        // ==========================================

        var vencidas = pendientes.Where(c => c.FechaVencimiento < hoy).ToList();

        var saldoVencido = vencidas.Sum(c => c.SaldoPendiente);

        // ==========================================
        // RESPUESTA INICIAL
        // ==========================================

        var respuesta = new AvisoCobroPacienteDto
        {
            MostrarAviso = false,

            TipoAviso = "Ninguno",

            FechaCorte = hoy,

            SaldoVencido = saldoVencido,

            CantidadCuotasVencidas = vencidas.Count,
        };

        // ==========================================
        // SELECCIONAR CUOTA PRIORITARIA
        // ==========================================

        var cuota = pendientes.FirstOrDefault();

        if (cuota is null)
        {
            return Exito(respuesta);
        }

        var diferenciaDias = cuota.FechaVencimiento.DayNumber - hoy.DayNumber;

        // ==========================================
        // INFORMACIÓN DEL AVISO
        // ==========================================

        respuesta.MostrarAviso = true;

        respuesta.CuotaId = cuota.Id;

        respuesta.Periodo = cuota.Periodo;

        respuesta.FechaVencimiento = cuota.FechaVencimiento;

        respuesta.SaldoPendiente = cuota.SaldoPendiente;

        respuesta.DiasParaVencer = Math.Max(0, diferenciaDias);

        respuesta.DiasVencido = Math.Max(0, -diferenciaDias);

        // ==========================================
        // DETERMINAR TIPO DE AVISO
        // ==========================================

        if (diferenciaDias < 0)
        {
            respuesta.TipoAviso = "Vencida";
        }
        else if (diferenciaDias == 0)
        {
            respuesta.TipoAviso = "VenceHoy";
        }
        else
        {
            respuesta.TipoAviso = "ProximoVencimiento";
        }

        return Exito(respuesta);
    }

    // ==========================================
    // FECHA LOCAL
    // ==========================================

    private static DateOnly ObtenerHoy()
    {
        var zonaHoraria = TimeZoneInfo.FindSystemTimeZoneById(
            ConfiguracionSeguimientoSemanal.ZonaHorariaId
        );

        var fechaLocal = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, zonaHoraria);

        return DateOnly.FromDateTime(fechaLocal);
    }

    // ==========================================
    // RESPUESTA EXITOSA
    // ==========================================

    private static ResultadoPago<AvisoCobroPacienteDto> Exito(AvisoCobroPacienteDto datos)
    {
        return new ResultadoPago<AvisoCobroPacienteDto>
        {
            Exitoso = true,

            Datos = datos,

            TipoError = TipoErrorPago.Ninguno,
        };
    }
}
