using System.Net.Mail;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using NutriApi.Configuracion;
using NutriApi.Services.Email;
using NutriApp.Data;
using NutriApp.Models.Pagos;

namespace NutriApi.Services.Pagos;

public class RecordatorioCuotaService
{
    private readonly NutriAppDbContext _context;

    private readonly IEmailService _emailService;

    private readonly AplicacionOpciones _aplicacion;

    private readonly EmailOpciones _emailOpciones;

    private readonly RecordatoriosCuotasOpciones _opciones;

    private readonly IHostEnvironment _environment;

    private readonly ILogger<RecordatorioCuotaService> _logger;

    public RecordatorioCuotaService(
        NutriAppDbContext context,
        IEmailService emailService,
        IOptions<AplicacionOpciones> aplicacion,
        IOptions<EmailOpciones> emailOpciones,
        IOptions<RecordatoriosCuotasOpciones> opciones,
        IHostEnvironment environment,
        ILogger<RecordatorioCuotaService> logger
    )
    {
        _context = context;

        _emailService = emailService;

        _aplicacion = aplicacion.Value;

        _emailOpciones = emailOpciones.Value;

        _opciones = opciones.Value;

        _environment = environment;

        _logger = logger;
    }

    public async Task ProcesarAsync(
        CancellationToken cancellationToken
    )
    {
        if (
            !_opciones.Habilitado
            || !_emailOpciones.Habilitado
            || string.IsNullOrWhiteSpace(
                _emailOpciones.ApiKey
            )
            || !MailAddress.TryCreate(
                _emailOpciones.FromEmail,
                out _
            )
            || string.IsNullOrWhiteSpace(
                _emailOpciones.FromName
            )
        )
        {
            return;
        }

        if (
            _environment.IsDevelopment()
            && _opciones.CorreosPrueba.Length == 0
        )
        {
            return;
        }

        var ahoraLocal = ObtenerFechaLocal();

        if (ahoraLocal.Hour < 9)
        {
            return;
        }

        var hoy = DateOnly.FromDateTime(ahoraLocal);

        var vencimiento = hoy.AddDays(3);

        var enlace = _aplicacion.FrontendUrl
            .Trim()
            .TrimEnd('/');

        if (
            !Uri.TryCreate(
                enlace,
                UriKind.Absolute,
                out var uri
            )
            || !string.IsNullOrEmpty(uri.UserInfo)
            || !string.IsNullOrEmpty(uri.Query)
            || !string.IsNullOrEmpty(uri.Fragment)
            || (
                uri.Scheme != Uri.UriSchemeHttps
                && !(
                    _environment.IsDevelopment()
                    && uri.Scheme == Uri.UriSchemeHttp
                    && uri.IsLoopback
                )
            )
        )
        {
            _logger.LogWarning(
                "URL inválida para recordatorios de cuotas."
            );

            return;
        }

        // ==========================================
        // BUSCAR CUOTAS ELEGIBLES
        // ==========================================

        var candidatos = await CuotasElegibles(
                vencimiento
            )
            .Where(c =>
                !_context.RecordatoriosCuotas.Any(r =>
                    r.CuotaPacienteId == c.Id
                    && r.FechaVencimiento == vencimiento
                )
            )
            .OrderBy(c => c.Id)
            .Select(c => new
            {
                c.Id,
                c.Paciente.Email
            })
            .ToListAsync(cancellationToken);

        var intentos = 0;

        foreach (var candidato in candidatos)
        {
            cancellationToken
                .ThrowIfCancellationRequested();

            if (intentos >= 20)
            {
                break;
            }

            if (
                DateOnly.FromDateTime(
                    ObtenerFechaLocal()
                ) != hoy
            )
            {
                break;
            }

            if (!CorreoPermitido(candidato.Email))
            {
                continue;
            }

            try
            {
                // ======================================
                // RESERVAR ENVÍO EN POSTGRESQL
                // ======================================

                var reservado = await ReservarAsync(
                    candidato.Id,
                    vencimiento,
                    cancellationToken
                );

                if (!reservado)
                {
                    continue;
                }

                intentos++;

                // ======================================
                // REVALIDAR ANTES DE ENVIAR
                // ======================================

                var cuota = await CuotasElegibles(
                        vencimiento
                    )
                    .Where(c => c.Id == candidato.Id)
                    .Select(c => new
                    {
                        c.Paciente.Email
                    })
                    .FirstOrDefaultAsync(
                        cancellationToken
                    );

                if (
                    cuota is null
                    || !CorreoPermitido(cuota.Email)
                    || !string.Equals(
                        cuota.Email,
                        candidato.Email,
                        StringComparison.OrdinalIgnoreCase
                    )
                    || DateOnly.FromDateTime(
                        ObtenerFechaLocal()
                    ) != hoy
                )
                {
                    await ActualizarEstadoAsync(
                        candidato.Id,
                        vencimiento,
                        "Omitido",
                        cancellationToken
                    );

                    continue;
                }

                // ======================================
                // ENVIAR CORREO
                // ======================================

                var resultado =
                    await _emailService.EnviarAsync(
                        cuota.Email!,
                        "Recordatorio de vencimiento - THRESH",
                        PlantillasEmail.RecordatorioCuota(
                            vencimiento,
                            enlace
                        ),
                        cancellationToken
                    );

                var estado = resultado switch
                {
                    ResultadoEnvioEmail.Aceptado =>
                        "Aceptado",

                    ResultadoEnvioEmail.Rechazado =>
                        "Rechazado",

                    ResultadoEnvioEmail.NoConfigurado =>
                        "NoConfigurado",

                    _ => "Incierto"
                };

                await ActualizarEstadoAsync(
                    candidato.Id,
                    vencimiento,
                    estado,
                    cancellationToken
                );

                _logger.LogInformation(
                    "Recordatorio de cuota {CuotaId}: {Estado}.",
                    candidato.Id,
                    estado
                );
            }
            catch (OperationCanceledException)
                when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    "Error procesando recordatorio de cuota "
                    + "{CuotaId}: {Tipo}.",
                    candidato.Id,
                    ex.GetType().Name
                );
            }
        }
    }

    // ==========================================
    // CUOTAS ELEGIBLES
    // ==========================================

    private IQueryable<CuotaPaciente> CuotasElegibles(
     DateOnly vencimiento
 )
    {
        return _context.CuotasPacientes
            .AsNoTracking()
            .Where(c =>
                !c.Anulada
                && c.FechaVencimiento == vencimiento
                && c.Paciente.Activo
                && c.Paciente.EmailConfirmed
                && c.Paciente.Email != null
                && c.Paciente.Email != ""
                && c.Monto >
                    (c.Pagos.Sum(p => p.Monto) ?? 0m)
            );
    }
    // ==========================================
    // RESERVA ATÓMICA
    // ==========================================

    private async Task<bool> ReservarAsync(
        int cuotaId,
        DateOnly vencimiento,
        CancellationToken cancellationToken
    )
    {
        var ahora = DateTime.UtcNow;

        var filas = await _context.Database
            .ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO "RecordatoriosCuotas"
                (
                    "CuotaPacienteId",
                    "FechaVencimiento",
                    "Estado",
                    "FechaReservaUtc"
                )
                VALUES
                (
                    {cuotaId},
                    {vencimiento},
                    'Reservado',
                    {ahora}
                )
                ON CONFLICT
                (
                    "CuotaPacienteId",
                    "FechaVencimiento"
                )
                DO NOTHING
                """,
                cancellationToken
            );

        return filas == 1;
    }

    // ==========================================
    // ACTUALIZAR ESTADO
    // ==========================================

    private async Task ActualizarEstadoAsync(
        int cuotaId,
        DateOnly vencimiento,
        string estado,
        CancellationToken cancellationToken
    )
    {
        var ahora = DateTime.UtcNow;

        await _context.RecordatoriosCuotas
            .Where(r =>
                r.CuotaPacienteId == cuotaId
                && r.FechaVencimiento == vencimiento
                && r.Estado == "Reservado"
            )
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(
                        r => r.Estado,
                        estado
                    )
                    .SetProperty(
                        r => r.FechaProcesamientoUtc,
                        (DateTime?)ahora
                    ),
                cancellationToken
            );
    }

    // ==========================================
    // VALIDACIÓN DEL DESTINATARIO
    // ==========================================

    private bool CorreoPermitido(string? email)
    {
        if (
            string.IsNullOrWhiteSpace(email)
            || !MailAddress.TryCreate(
                email,
                out var direccion
            )
            || !string.Equals(
                direccion.Address,
                email.Trim(),
                StringComparison.OrdinalIgnoreCase
            )
        )
        {
            return false;
        }

        if (_opciones.CorreosPrueba.Length == 0)
        {
            return !_environment.IsDevelopment();
        }

        return _opciones.CorreosPrueba.Any(c =>
            string.Equals(
                c.Trim(),
                email.Trim(),
                StringComparison.OrdinalIgnoreCase
            )
        );
    }

    // ==========================================
    // FECHA LOCAL
    // ==========================================

    private static DateTime ObtenerFechaLocal()
    {
        var zona = TimeZoneInfo.FindSystemTimeZoneById(
            ConfiguracionSeguimientoSemanal.ZonaHorariaId
        );

        return TimeZoneInfo.ConvertTimeFromUtc(
            DateTime.UtcNow,
            zona
        );
    }
}