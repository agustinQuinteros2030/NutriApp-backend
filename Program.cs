using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using NutriApi.Configuracion;
using NutriApi.Inicializadores;
using NutriApi.Middlewares;
using NutriApi.Services.ActivacionCuenta;
using NutriApi.Services.Alimentos;
using NutriApi.Services.Auth;
using NutriApi.Services.Calendario;
using NutriApi.Services.CatalogoInicial;
using NutriApi.Services.Competencias;
using NutriApi.Services.ConfirmacionEmail;
using NutriApi.Services.ControlSeguimiento;
using NutriApi.Services.Dashboard;
using NutriApi.Services.Dietas;
using NutriApi.Services.Email;
using NutriApi.Services.Equivalencias;
using NutriApi.Services.InteligenciaArtificial;
using NutriApi.Services.Mensajes;
using NutriApi.Services.MiPerfil;
using NutriApi.Services.Notas;
using NutriApi.Services.Notificaciones;
using NutriApi.Services.Pacientes;
using NutriApi.Services.Pagos;
using NutriApi.Services.Pdf;
using NutriApi.Services.PlanPaciente;
using NutriApi.Services.PlantillasDietas;
using NutriApi.Services.PlantillasIniciales;
using NutriApi.Services.RecuperacionPassword;
using NutriApi.Services.RegistroDiario;
using NutriApi.Services.SeguimientoIA;
using NutriApi.Services.SeguimientoSemanal;
using NutriApi.Services.SolicitudesCompetencias;
using NutriApi.Services.SustitucionesNutricionales;
using NutriApi.Services.Turnos;
using NutriApp.Data;
using QuestPDF.Infrastructure;
using System.Security.Claims;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);

// Estas categorías pueden incluir URLs, comandos o excepciones completas.
builder.Logging
    .AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning)
    .AddFilter("Microsoft.AspNetCore.Mvc.ModelBinding", LogLevel.Warning)
    .AddFilter("Microsoft.AspNetCore.Authentication.JwtBearer", LogLevel.Warning)
    .AddFilter("Microsoft.AspNetCore.Identity", LogLevel.Warning)
    .AddFilter("Microsoft.EntityFrameworkCore.Database.Command", LogLevel.None)
    .AddFilter("Microsoft.EntityFrameworkCore.Update", LogLevel.None)
    .AddFilter("Microsoft.EntityFrameworkCore.Query", LogLevel.None)
    .AddFilter("Npgsql.Command", LogLevel.None);

QuestPDF.Settings.License = LicenseType.Community;

// =====================================
// CONFIGURACIÓN
// =====================================

builder.Services.Configure<EmailOpciones>(
    builder.Configuration.GetSection(
        EmailOpciones.Seccion
    )
);

builder.Services.Configure<AplicacionOpciones>(
    builder.Configuration.GetSection(
        AplicacionOpciones.Seccion
    )
);

builder.Services.AddControllers(options => options.Filters.Add<NormalizarErroresApi>());

builder.Services.AddProblemDetails();
builder.Services.AddHealthChecks();

builder.Services.AddOpenApi();

builder.Services
    .AddOptions<ControlConsumoIAOpciones>()
    .Bind(
        builder.Configuration.GetSection(
            ControlConsumoIAOpciones.Seccion
        )
    )
    .Validate(
        opciones => opciones.EsValida(),

        "Los límites de consumo de IA no son válidos."
    )
    .ValidateOnStart();

// =====================================
// BASE DE DATOS - SUPABASE
// =====================================

var connectionString =
    builder.Configuration.GetConnectionString(
        "DefaultConnection"
    )
    ?? throw new InvalidOperationException(
        "No se encontró DefaultConnection."
    );

var conexionPostgreSql = PoolPostgreSql.PrepararConexion(connectionString);

// =====================================
// ENTITY FRAMEWORK CORE
// =====================================

builder.Services.AddDbContext<NutriAppDbContext>(
    options =>
    {
        options.UseNpgsql(
            conexionPostgreSql,
            npgsqlOptions =>
            {
                npgsqlOptions.ConfigureDataSource(PoolPostgreSql.Identificar);
                npgsqlOptions.EnableRetryOnFailure(
                    maxRetryCount: 5,
                    maxRetryDelay: TimeSpan.FromSeconds(5),
                    errorCodesToAdd: null
                );
            }
        );
    }
);

// =====================================
// IDENTITY
// =====================================

builder.Services
    .AddIdentity<UsuarioAplicacion, IdentityRole<int>>(
        options =>
        {
            options.User.RequireUniqueEmail = true;

            // PASSWORD

            options.Password.RequiredLength = 8;

            options.Password.RequireDigit = true;

            options.Password.RequireLowercase = true;

            options.Password.RequireUppercase = true;

            options.Password.RequireNonAlphanumeric = false;

            // BLOQUEO DE CUENTA

            options.Lockout.AllowedForNewUsers = true;

            options.Lockout.MaxFailedAccessAttempts = 5;

            options.Lockout.DefaultLockoutTimeSpan =
                TimeSpan.FromMinutes(15);

            // PROVEEDOR DE RECUPERACIÓN

            options.Tokens.PasswordResetTokenProvider =
                RecuperacionPasswordTokenProvider.NombreProveedor;
        }
    )
    .AddEntityFrameworkStores<NutriAppDbContext>()
    .AddDefaultTokenProviders()
    .AddTokenProvider<RecuperacionPasswordTokenProvider>(
        RecuperacionPasswordTokenProvider.NombreProveedor
    );

// =====================================
// TOKENS DE IDENTITY
// =====================================

// Proveedor predeterminado: activación de cuenta.

builder.Services.Configure<DataProtectionTokenProviderOptions>(
    options =>
    {
        options.TokenLifespan = TimeSpan.FromHours(24);
    }
);

// Proveedor personalizado: recuperación de contraseña.

builder.Services.AddOptions<
    RecuperacionPasswordTokenOptions
>();

// =====================================
// JWT
// =====================================

var jwtKey =
    builder.Configuration["Jwt:Key"]
    ?? throw new InvalidOperationException(
        "No se encontró Jwt:Key."
    );

var jwtIssuer =
    builder.Configuration["Jwt:Issuer"]
    ?? throw new InvalidOperationException(
        "No se encontró Jwt:Issuer."
    );

var jwtAudience =
    builder.Configuration["Jwt:Audience"]
    ?? throw new InvalidOperationException(
        "No se encontró Jwt:Audience."
    );

var jwtExpirationMinutes =
    builder.Configuration.GetValue<int?>(
        "Jwt:ExpirationMinutes"
    ) ?? 60;

if (string.IsNullOrWhiteSpace(jwtIssuer))
{
    throw new InvalidOperationException(
        "Jwt:Issuer no puede estar vacío."
    );
}

if (string.IsNullOrWhiteSpace(jwtAudience))
{
    throw new InvalidOperationException(
        "Jwt:Audience no puede estar vacío."
    );
}

if (jwtExpirationMinutes <= 0)
{
    throw new InvalidOperationException(
        "Jwt:ExpirationMinutes debe ser mayor a cero."
    );
}

byte[] jwtKeyBytes;

try
{
    jwtKeyBytes = Convert.FromBase64String(jwtKey);
}
catch (FormatException)
{
    throw new InvalidOperationException(
        "Jwt:Key debe tener un formato Base64 válido."
    );
}

if (jwtKeyBytes.Length < 32)
{
    throw new InvalidOperationException(
        "Jwt:Key debe contener al menos 256 bits."
    );
}

// =====================================
// AUTENTICACIÓN JWT
// =====================================

builder.Services
    .AddAuthentication(options =>
    {
        options.DefaultAuthenticateScheme =
            JwtBearerDefaults.AuthenticationScheme;

        options.DefaultChallengeScheme =
            JwtBearerDefaults.AuthenticationScheme;

        options.DefaultScheme =
            JwtBearerDefaults.AuthenticationScheme;
    })
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters =
            new TokenValidationParameters
            {
                ValidateIssuer = true,

                ValidateAudience = true,

                ValidateLifetime = true,

                ValidateIssuerSigningKey = true,

                RequireSignedTokens = true,

                RequireExpirationTime = true,

                ValidIssuer = jwtIssuer,

                ValidAudience = jwtAudience,

                IssuerSigningKey =
                    new SymmetricSecurityKey(jwtKeyBytes),

                ValidAlgorithms =
                    new[]
                    {
                        SecurityAlgorithms.HmacSha256
                    },

                ClockSkew = TimeSpan.Zero
            };

        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                // Las acciones públicas de AuthSensitive no consumen la sesión del remitente.
                if (EsLimitePorIp(context.HttpContext)
                    && context.HttpContext.GetEndpoint()?.Metadata.GetMetadata<IAllowAnonymous>() is not null)
                    context.NoResult();

                return Task.CompletedTask;
            },

            OnTokenValidated = async context =>
            {
                var cancellationToken =
                    context.HttpContext.RequestAborted;

                try
                {
                    static string? ClaimUnico(ClaimsPrincipal? principal, string tipo)
                    {
                        if (principal is null) return null;
                        using var valores = principal.FindAll(tipo).GetEnumerator();
                        if (!valores.MoveNext()) return null;
                        var valor = valores.Current.Value;
                        return valores.MoveNext() ? null : valor;
                    }

                    var usuarioIdClaim = ClaimUnico(context.Principal, ClaimTypes.NameIdentifier);
                    var stampToken = ClaimUnico(context.Principal, "security_stamp");
                    var rolToken = ClaimUnico(context.Principal, ClaimTypes.Role);

                    // ======================================
                    // VALIDAR CLAIMS
                    // ======================================

                    if (
                        !int.TryParse(usuarioIdClaim, out var usuarioId)
                        || usuarioId <= 0
                        || string.IsNullOrWhiteSpace(stampToken)
                        || (rolToken != Roles.Nutricionista && rolToken != Roles.Paciente)
                    )
                    {
                        context.Fail("Token inválido.");

                        return;
                    }

                    // ======================================
                    // CONSULTAR ESTADO ACTUAL DEL USUARIO
                    // ======================================

                    var dbContext =
                        context.HttpContext.RequestServices
                            .GetRequiredService<NutriAppDbContext>();

                    // Dos filas bastan para descartar asignaciones múltiples en la misma consulta.
                    var sesiones = await (
                        from u in dbContext.Users
                        join asignacion in dbContext.UserRoles on u.Id equals asignacion.UserId
                        join rol in dbContext.Roles on asignacion.RoleId equals rol.Id
                        where u.Id == usuarioId
                        select new { u.Activo, u.SecurityStamp, Rol = rol.Name }
                    ).Take(2).ToListAsync(cancellationToken);

                    cancellationToken.ThrowIfCancellationRequested();

                    // ======================================
                    // VALIDAR EXISTENCIA
                    // ======================================

                    if (sesiones.Count != 1 || sesiones[0].Rol != rolToken)
                    {
                        context.Fail("Usuario inválido.");

                        return;
                    }

                    // ======================================
                    // VALIDAR ESTADO DE LA CUENTA
                    // ======================================

                    var usuario = sesiones[0];
                    if (!usuario.Activo)
                    {
                        context.Fail("Usuario desactivado.");

                        return;
                    }

                    // ======================================
                    // VALIDAR SECURITY STAMP
                    // ======================================

                    if (
                        !string.Equals(
                            stampToken,
                            usuario.SecurityStamp,
                            StringComparison.Ordinal
                        )
                    )
                    {
                        context.Fail("Token revocado.");

                        return;
                    }
                }
                catch (OperationCanceledException)
                    when (cancellationToken.IsCancellationRequested)
                {
                    // La solicitud HTTP fue cancelada.
                    // No se considera una autenticación exitosa.

                    context.NoResult();

                    return;
                }
            }
        };
    });

// =====================================
// AUTORIZACIÓN
// =====================================

builder.Services.AddAuthorization(options =>
{
    options.FallbackPolicy =
        new AuthorizationPolicyBuilder()
            .RequireAuthenticatedUser()
            .Build();
});

// =====================================
// RATE LIMITING
// =====================================

// =====================================
// RATE LIMITING
// =====================================

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode =
        StatusCodes.Status429TooManyRequests;

    // =====================================
    // AUTENTICACION SENSIBLE
    // =====================================

    options.AddPolicy(
        "AuthSensitive",

        httpContext =>
        {
            var ip =
                httpContext.Connection.RemoteIpAddress?
                    .ToString()

                ?? "unknown";

            return RateLimitPartition.GetFixedWindowLimiter(
                partitionKey: ip,

                factory: _ =>
                    new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = 5,

                        Window =
                            TimeSpan.FromMinutes(1),

                        QueueLimit = 0,

                        QueueProcessingOrder =
                            QueueProcessingOrder.OldestFirst,

                        AutoReplenishment = true
                    }
            );
        }
    );

    // =====================================
    // GENERACION DE DIETAS CON IA
    // =====================================

    options.AddPolicy(
        "IAGeneracion",

        httpContext =>
        {
            var usuarioId =
                httpContext.User.Identity?.IsAuthenticated
                    == true

                ? httpContext.User.FindFirstValue(
                    ClaimTypes.NameIdentifier
                )

                : null;

            var particion =
                !string.IsNullOrWhiteSpace(usuarioId)

                    ? $"usuario:{usuarioId}"

                    : $"ip:{httpContext.Connection.RemoteIpAddress}";

            return RateLimitPartition.GetFixedWindowLimiter(
                partitionKey:
                    $"ia-generacion:{particion}",

                factory: _ =>
                    new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = 6,

                        Window =
                            TimeSpan.FromMinutes(1),

                        QueueLimit = 0,

                        QueueProcessingOrder =
                            QueueProcessingOrder.OldestFirst,

                        AutoReplenishment = true
                    }
            );
        }
    );

    options.AddPolicy("IAAnalisisSemanal", contexto =>
    {
        var usuario = contexto.User;
        if (usuario.Identity?.IsAuthenticated != true
            || !usuario.IsInRole(Roles.Nutricionista)
            || !int.TryParse(usuario.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
            || id <= 0)
        {
            // La autorización del endpoint conserva las respuestas 401 y 403.
            return RateLimitPartition.GetNoLimiter("ia-semanal:sin-profesional");
        }

        return RateLimitPartition.GetFixedWindowLimiter(
            $"ia-semanal:{id}",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 6,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            });
    });

    // =====================================
    // CONFIRMACION DE DIETAS CON IA
    // =====================================

    options.AddPolicy(
        "IAConfirmacion",

        httpContext =>
        {
            var usuarioId =
                httpContext.User.Identity?.IsAuthenticated
                    == true

                ? httpContext.User.FindFirstValue(
                    ClaimTypes.NameIdentifier
                )

                : null;

            var particion =
                !string.IsNullOrWhiteSpace(usuarioId)

                    ? $"usuario:{usuarioId}"

                    : $"ip:{httpContext.Connection.RemoteIpAddress}";

            return RateLimitPartition.GetFixedWindowLimiter(
                partitionKey:
                    $"ia-confirmacion:{particion}",

                factory: _ =>
                    new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = 12,

                        Window =
                            TimeSpan.FromMinutes(1),

                        QueueLimit = 0,

                        QueueProcessingOrder =
                            QueueProcessingOrder.OldestFirst,

                        AutoReplenishment = true
                    }
            );
        }
    );
});


// =====================================
// AUTENTICACIÓN
// =====================================

builder.Services.AddScoped<
    ITokenService,
    TokenService
>();

builder.Services.AddScoped<
    IAuthService,
    AuthService
>();

// =====================================
// EMAIL - BREVO
// =====================================

builder.Services
    .AddHttpClient<IEmailService, BrevoEmailService>(
        client =>
        {
            client.BaseAddress =
                new Uri("https://api.brevo.com/");

            client.Timeout =
                TimeSpan.FromSeconds(15);

            client.MaxResponseContentBufferSize = 65536;
        }
    )
    .ConfigurePrimaryHttpMessageHandler(() =>
        new HttpClientHandler
        {
            AllowAutoRedirect = false
        }
    )
    .RedactLoggedHeaders(_ => true);

builder.Services
.AddOptions<InteligenciaArtificialOpciones>()
.Bind(
    builder.Configuration.GetSection(
        InteligenciaArtificialOpciones.Seccion
    )
)
.Validate(
    opciones =>
        opciones.TimeoutSegundos is >= 5 and <= 120
        && opciones.MaxTokensSalida is >= 100 and <= 6000,
    "Los límites de inteligencia artificial son inválidos."
)
.Validate(
    opciones =>
        !opciones.Habilitada
        || (
            opciones.Proveedor == "Groq"
            && opciones.Modelo == "openai/gpt-oss-120b"
        ),
    "La configuración del proveedor de IA es inválida."
)
.ValidateOnStart();


// =====================================
// INTELIGENCIA ARTIFICIAL - GROQ
// =====================================

ConfigurarTransporteGroq(builder.Services
    .AddHttpClient<IProveedorIA, GroqProvider>(
        (serviceProvider, client) =>
        {
            var opciones = serviceProvider
                .GetRequiredService<
                    IOptions<InteligenciaArtificialOpciones>
                >()
                .Value;

            ConfigurarClienteGroq(client, opciones.TimeoutSegundos);
        }
    ));

builder.Services.AddOptions<SeguimientoIAOpciones>()
    .Bind(builder.Configuration.GetSection(SeguimientoIAOpciones.Seccion))
    .Validate(o => o.EsValida(), "La configuración de análisis semanal con IA es inválida.")
    .ValidateOnStart();

ConfigurarTransporteGroq(builder.Services.AddHttpClient(SeguimientoIAOpciones.Seccion, (servicios, cliente) =>
    ConfigurarClienteGroq(cliente, servicios.GetRequiredService<IOptions<SeguimientoIAOpciones>>().Value.TimeoutSegundos)));

builder.Services.AddKeyedTransient<IProveedorIA>(SeguimientoIAOpciones.Seccion, (servicios, _) =>
{
    var semanal = servicios.GetRequiredService<IOptions<SeguimientoIAOpciones>>().Value;
    var groq = servicios.GetRequiredService<IOptions<InteligenciaArtificialOpciones>>().Value;
    var cliente = servicios.GetRequiredService<IHttpClientFactory>().CreateClient(SeguimientoIAOpciones.Seccion);
    return new GroqProvider(cliente, Options.Create(new InteligenciaArtificialOpciones
    {
        Habilitada = semanal.Habilitada,
        ApiKey = groq.ApiKey,
        Modelo = semanal.Modelo,
        MaxTokensSalida = semanal.MaxTokensSalida,
        TimeoutSegundos = semanal.TimeoutSegundos
    }));
});
builder.Services.AddScoped<ControlConsumoSeguimientoIA>();
builder.Services.AddScoped<IHistorialSeguimientoIAService>(s => s.GetRequiredService<ControlConsumoSeguimientoIA>());
builder.Services.AddScoped<IAnalisisSeguimientoIAService, AnalisisSeguimientoIAService>();

static void ConfigurarClienteGroq(HttpClient cliente, int timeoutSegundos)
{
    cliente.BaseAddress = new Uri("https://api.groq.com/openai/v1/");
    cliente.Timeout = TimeSpan.FromSeconds(timeoutSegundos);
    cliente.MaxResponseContentBufferSize = 262144;
}

static IHttpClientBuilder ConfigurarTransporteGroq(IHttpClientBuilder cliente) => cliente
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false })
    .RedactLoggedHeaders(_ => true);
// =====================================
// PACIENTES
// =====================================

builder.Services.AddScoped<
    IPacienteService,
    PacienteService
>();

// =====================================
// CATEGORÍAS Y ALIMENTOS
// =====================================

builder.Services.AddScoped<
    ICategoriaAlimentoService,
    CategoriaAlimentoService
>();

builder.Services.AddScoped<
    IAlimentoService,
    AlimentoService
>();

builder.Services.AddScoped<GrupoNutricionalService>();

builder.Services.AddScoped<
    IEquivalenciaService,
    EquivalenciaService
>();

// =====================================
// DIETAS
// =====================================

builder.Services.AddScoped<
    IDietaService,
    DietaService
>();
builder.Services.AddScoped<SnapshotNutricionalDietaService>();

builder.Services.AddScoped<
    IComidaService,
    ComidaService
>();

builder.Services.AddScoped<
    IOpcionComidaService,
    OpcionComidaService
>();

builder.Services.AddScoped<
    IAlternativaItemComidaService,
    AlternativaItemComidaService
>();

builder.Services.AddScoped<
    IComplementoDietaService,
    ComplementoDietaService
>();

builder.Services.AddScoped<
    CreadorDietaDesdeContenido
>();

// =====================================
// NOTAS
// =====================================

builder.Services.AddScoped<
    INotaPacienteService,
    NotaPacienteService
>();

// =====================================
// PAGOS
// =====================================

builder.Services.AddScoped<
    IPagoPacienteService,
    PagoPacienteService
>();

// =====================================
// PLAN DEL PACIENTE
// =====================================

builder.Services.AddScoped<
    IPlanPacienteService,
    PlanPacienteService
>();

// =====================================
// ACTIVACIÓN DE CUENTA
// =====================================

builder.Services.AddScoped<
    IActivacionCuentaService,
    ActivacionCuentaService
>();

// =====================================
// PERFIL DEL PACIENTE
// =====================================

builder.Services.AddScoped<
    IPerfilPacienteService,
    PerfilPacienteService
>();

// =====================================
// REGISTRO DIARIO
// =====================================

builder.Services.AddScoped<RegistroDiarioService>();
builder.Services.AddScoped<IRegistroDiarioService>(s => s.GetRequiredService<RegistroDiarioService>());
builder.Services.AddScoped<ISeguimientoDiarioService>(s => s.GetRequiredService<RegistroDiarioService>());

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<IPlanificacionNutricionalService, PlanificacionNutricionalService>();
builder.Services.AddScoped<ComplementosSeguimientoService>();

// =====================================
// SEGUIMIENTO SEMANAL
// =====================================

builder.Services.AddScoped<
    ISeguimientoSemanalService,
    SeguimientoSemanalService
>();
builder.Services.AddScoped<IResumenSeguimientoSemanalService, ResumenSeguimientoSemanalService>();

// =====================================
// RECUPERACIÓN DE CONTRASEÑA
// =====================================

builder.Services.AddScoped<
    IRecuperacionPasswordService,
    RecuperacionPasswordService
>();

builder.Services.AddSingleton<
    ColaRecuperacionPassword
>();

builder.Services.AddHostedService<
    RecuperacionPasswordWorker
>();

// =====================================
// DASHBOARD
// =====================================

builder.Services.AddScoped<
    IDashboardNutricionistaService,
    DashboardNutricionistaService
>();

// =====================================
// NOTIFICACIONES
// =====================================

builder.Services.AddScoped<
    INotificacionService,
    NotificacionService
>();

// =====================================
// TURNOS
// =====================================

builder.Services.AddScoped<
    ITurnoService,
    TurnoService
>();

// =====================================
// PDF
// =====================================

builder.Services.AddScoped<
    IDietaPdfService,
    DietaPdfService
>();

// =====================================
// CONTROL DE SEGUIMIENTO
// =====================================

builder.Services.AddScoped<
    IControlSeguimientoService,
    ControlSeguimientoService
>();

builder.Services.AddScoped<
    IMensajePacienteService,
    MensajePacienteService
>();

// =====================================
// ACTIVACIÓN PROGRAMADA DE DIETAS
// =====================================

builder.Services.AddHostedService<
    ActivacionProgramadaDietasWorker
>();

// =====================================
// SUSTITUCIONES NUTRICIONALES
// =====================================

builder.Services.AddScoped<
    ISustitucionNutricionalService,
    SustitucionNutricionalService
>();

builder.Services.AddScoped<
    IAplicarSustitucionService,
    AplicarSustitucionService
>();

// =====================================
// COMPETENCIAS
// =====================================

builder.Services.AddScoped<
    ICompetenciaService,
    CompetenciaService
>();

builder.Services.AddScoped<
    ISolicitudCompetenciaService,
    SolicitudCompetenciaService
>();

// =====================================
// CATÁLOGO INICIAL
// =====================================

builder.Services.AddSingleton<
    CatalogoInicialProvider
>();

builder.Services.AddScoped<
    ICatalogoInicialService,
    CatalogoInicialService
>();

// =====================================
// CALENDARIO
// =====================================

builder.Services.AddScoped<
    ICalendarioService,
    CalendarioService
>();

// =====================================
// PAGOS Y COBROS
// =====================================

builder.Services.AddScoped<
    ICuotaPacienteService,
    CuotaPacienteService
>();

builder.Services.AddScoped<
    IGestionCobrosService,
    GestionCobrosService
>();

builder.Services.AddScoped<
    IAvisoCobroPacienteService,
    AvisoCobroPacienteService
>();


// ==========================================
// RECORDATORIOS AUTOMÁTICOS DE CUOTAS
// ==========================================

builder.Services.Configure<
    RecordatoriosCuotasOpciones
>(
    builder.Configuration.GetSection(
        RecordatoriosCuotasOpciones.Seccion
    )
);

builder.Services.AddScoped<
    RecordatorioCuotaService
>();

builder.Services.AddHostedService<
    RecordatorioCuotaWorker
>();

// ==========================================
// CONFIRMACIÓN DE EMAIL
// ==========================================

builder.Services.AddScoped<
    IConfirmacionEmailService,
    ConfirmacionEmailService
>();

builder.Services.AddSingleton<
    LimitadorConfirmacionEmail
>();

builder.Services.AddSingleton<
    ColaConfirmacionEmail
>();

builder.Services.AddHostedService<
    ConfirmacionEmailWorker
>();

builder.Services.AddSingleton<
    PresupuestoEmailService
>();

builder.Services.AddSingleton<PlantillasInicialesProvider>();
builder.Services.AddScoped<
    IPlantillasInicialesService,
    PlantillasInicialesService
>();

builder.Services.AddScoped<
    ConstructorContextoNutricional
>();

// =====================================
// PLANTILLAS DE DIETAS
// =====================================

builder.Services.AddScoped<ValidadorPlantillaDieta>();

builder.Services.AddScoped<
    IPlantillaDietaService,
    PlantillaDietaService
>();

// =====================================
// CONTROL DE CONSUMO - THRESH AI
// =====================================

builder.Services.AddSingleton<
    ControlConsumoIAService
>();

builder.Services.AddScoped<
    GeneracionNutricionalService
>();

builder.Services.AddScoped<
    GeneracionNutricionalProtegidaService
>();


// =====================================
// CORS
// =====================================

var allowedOrigins =
    builder.Configuration
        .GetSection("Cors:AllowedOrigins")
        .Get<string[]>()
    ?? Array.Empty<string>();

if (allowedOrigins.Length == 0)
{
    throw new InvalidOperationException(
        "No se configuraron orígenes permitidos para CORS."
    );
}
if (!builder.Environment.IsDevelopment())
{
    var frontendUrl =
        builder.Configuration["Aplicacion:FrontendUrl"];

    static bool EsOrigenHttpsValido(string? valor)
    {
        return Uri.TryCreate(
                valor,
                UriKind.Absolute,
                out var uri
            )
            && uri.Scheme == Uri.UriSchemeHttps
            && !uri.IsLoopback
            && string.IsNullOrEmpty(uri.UserInfo)
            && string.Equals(
                valor,
                uri.GetLeftPart(UriPartial.Authority),
                StringComparison.OrdinalIgnoreCase
            );
    }

    if (!EsOrigenHttpsValido(frontendUrl))
    {
        throw new InvalidOperationException(
            "Aplicacion:FrontendUrl debe contener "
            + "un origen HTTPS válido en producción."
        );
    }

    if (allowedOrigins.Any(
        origen => !EsOrigenHttpsValido(origen)))
    {
        throw new InvalidOperationException(
            "Los orígenes CORS deben utilizar HTTPS "
            + "y no pueden apuntar a localhost."
        );
    }

    if (!allowedOrigins.Contains(
        frontendUrl!,
        StringComparer.Ordinal))
    {
        throw new InvalidOperationException(
            "El frontend configurado debe estar "
            + "entre los orígenes permitidos por CORS."
        );
    }
}

builder.Services.AddCors(options =>
{
    options.AddPolicy(
        "Frontend",
        policy =>
        {
            policy
                .WithOrigins(allowedOrigins)
                .WithExposedHeaders("ETag")
                .AllowAnyHeader()
                .AllowAnyMethod();
        }
    );
});

// =====================================
// BUILD
// =====================================

var clavesPersistentes = PersistenciaClaves.Configurar(builder.Services, builder.Configuration);
var app = builder.Build();
if (clavesPersistentes)
{
    PersistenciaClaves.Verificar(app.Services);
}
else if (app.Environment.IsProduction())
{
    app.Logger.LogWarning("Data Protection usa el almacenamiento predeterminado. Los enlaces de cuenta podrían invalidarse al recrear el contenedor.");
}
var proxyRender = ProxyRender.Leer(app.Configuration);

// El host ejecuta ValidateOnStart al iniciar, después de estos inicializadores.
// Adelantamos las mismas validaciones de opciones antes de acceder a PostgreSQL.
app.Services.GetRequiredService<IStartupValidator>().Validate();

// =====================================
// ROLES INICIALES
// =====================================

try
{
    await InicializadorRoles.InicializarAsync(
        app.Services
    );
}
catch (Exception ex)
{
    app.Logger.LogError("No se pudieron inicializar los roles. Tipo {Tipo}.", ex.GetType().Name);

    if (!app.Environment.IsDevelopment())
    {
        // El host imprime las excepciones de arranque antes de instalar el manejador HTTP.
        throw new InvalidOperationException("No se pudieron inicializar los roles.");
    }
}

// =====================================
// USUARIOS DE PRUEBA
// =====================================

if (app.Environment.IsDevelopment())
{
    try
    {
        await InicializadorUsuariosPrueba.InicializarAsync(
            app.Services,
            app.Configuration
        );
    }
    catch (Exception ex)
    {
        app.Logger.LogError("No se pudieron inicializar los usuarios de prueba. Tipo {Tipo}.", ex.GetType().Name);
    }
}

// =====================================
// OPEN API
// =====================================

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

// =====================================
// PIPELINE HTTP
// =====================================

if (proxyRender is not null)
    app.UseForwardedHeaders(proxyRender);
else if (app.Configuration.GetValue<bool>("RENDER"))
    app.Logger.LogWarning("Render sin proxies de confianza configurados. Se utilizará la IP de la conexión.");

app.UseExceptionHandler(new ExceptionHandlerOptions
{
    SuppressDiagnosticsCallback = contexto =>
    {
        app.Logger.LogError(
            "Error HTTP {Estado}. Tipo {TipoError}. Traza {TraceId}.",
            contexto.HttpContext.Response.StatusCode,
            contexto.Exception.GetType().Name,
            contexto.HttpContext.TraceIdentifier
        );
        return true;
    }
});

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}
// =====================================
// CANCELACIÓN DE SOLICITUDES
// =====================================

app.UseMiddleware<CancelacionSolicitudMiddleware>();

app.UseHttpsRedirection();

app.UseRouting();

app.UseCors("Frontend");

// AuthSensitive usa exclusivamente la IP ya resuelta por el middleware de proxy.
// Las políticas por usuario requieren que se haya verificado la sesión completa.
static bool EsLimitePorIp(HttpContext contexto) =>
    contexto.GetEndpoint()?.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName == "AuthSensitive";

app.UseWhen(EsLimitePorIp, rama => rama.UseRateLimiter());

app.UseAuthentication();

app.UseWhen(contexto => !EsLimitePorIp(contexto), rama => rama.UseRateLimiter());

app.UseAuthorization();

app.MapControllers();

// La comprobación de vida no debe depender de PostgreSQL ni de proveedores externos.
app.MapHealthChecks("/health/live", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
{
    Predicate = _ => false
}).AllowAnonymous();

app.Run();

public partial class Program
{

}
