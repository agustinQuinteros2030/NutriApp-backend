using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Npgsql;
using NutriApi.Configuracion;
using NutriApi.Inicializadores;
using NutriApi.Services.ActivacionCuenta;
using NutriApi.Services.Alimentos;
using NutriApi.Services.Auth;
using NutriApi.Services.Calendario;
using NutriApi.Services.CatalogoInicial;
using NutriApi.Services.Competencias;
using NutriApi.Services.ControlSeguimiento;
using NutriApi.Services.Dashboard;
using NutriApi.Services.Dietas;
using NutriApi.Services.Equivalencias;
using NutriApi.Services.Mensajes;
using NutriApi.Services.MiPerfil;
using NutriApi.Services.Notas;
using NutriApi.Services.Notificaciones;
using NutriApi.Services.Pacientes;
using NutriApi.Services.Pagos;
using NutriApi.Services.Pdf;
using NutriApi.Services.PlanPaciente;
using NutriApi.Services.PlantillasDietas;
using NutriApi.Services.RecuperacionPassword;
using NutriApi.Services.RegistroDiario;
using NutriApi.Services.SeguimientoSemanal;
using NutriApi.Services.SolicitudesCompetencias;
using NutriApi.Services.SustitucionesNutricionales;
using NutriApi.Services.Turnos;
using NutriApp.Data;
using QuestPDF.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

QuestPDF.Settings.License = LicenseType.Community;

// =====================================
// CONFIGURACIÓN DE EMAIL
// =====================================

builder.Services.Configure<EmailOpciones>(builder.Configuration.GetSection(EmailOpciones.Seccion));

// =====================================
// CONTROLLERS
// =====================================

builder.Services.AddControllers();

builder.Services.AddProblemDetails();

// =====================================
// OPEN API
// =====================================

builder.Services.AddOpenApi();

// =====================================
// BASE DE DATOS - SUPABASE
// =====================================

// =====================================
// BASE DE DATOS - SUPABASE
// =====================================

var connectionString =
    builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("No se encontró DefaultConnection.");

// =====================================
// CONFIGURACIÓN DEL POOL NPGSQL
// =====================================

var connectionBuilder = new NpgsqlConnectionStringBuilder(connectionString)
{
    // Reutilizar conexiones.
    Pooling = true,

    // Límite inicial conservador para desarrollo.
    MaxPoolSize = 5,

    // No mantener conexiones mínimas obligatorias.
    MinPoolSize = 0,

    // Liberar conexiones inactivas después de 30 segundos.
    ConnectionIdleLifetime = 30,
};

// =====================================
// ENTITY FRAMEWORK CORE
// =====================================

builder.Services.AddDbContext<NutriAppDbContext>(options =>
{
    options.UseNpgsql(
        connectionBuilder.ConnectionString,
        npgsqlOptions =>
        {
            npgsqlOptions.EnableRetryOnFailure(
                maxRetryCount: 5,
                maxRetryDelay: TimeSpan.FromSeconds(5),
                errorCodesToAdd: null
            );
        }
    );
});

// =====================================
// IDENTITY
// =====================================

builder
    .Services.AddIdentity<UsuarioAplicacion, IdentityRole<int>>(options =>
    {
        // -----------------------------
        // USUARIO
        // -----------------------------

        options.User.RequireUniqueEmail = true;

        // -----------------------------
        // PASSWORD
        // -----------------------------

        options.Password.RequiredLength = 8;

        options.Password.RequireDigit = true;

        options.Password.RequireLowercase = true;

        options.Password.RequireUppercase = true;

        options.Password.RequireNonAlphanumeric = false;

        // -----------------------------
        // BLOQUEO DE CUENTA
        // -----------------------------

        options.Lockout.AllowedForNewUsers = true;

        options.Lockout.MaxFailedAccessAttempts = 5;

        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
    })
    .AddEntityFrameworkStores<NutriAppDbContext>()
    .AddDefaultTokenProviders();

// =====================================
// TOKENS DE IDENTITY
// =====================================
//
// Aplica a los tokens generados mediante
// los providers por defecto de Identity.
//
// Actualmente:
// - activación de cuenta
// - recuperación de contraseña
//
// Ambos utilizan password reset tokens.
// =====================================

builder.Services.Configure<DataProtectionTokenProviderOptions>(options =>
{
    options.TokenLifespan = TimeSpan.FromHours(24);
});

// =====================================
// JWT
// =====================================

var jwtKey =
    builder.Configuration["Jwt:Key"]
    ?? throw new InvalidOperationException("No se encontró Jwt:Key.");

var jwtIssuer =
    builder.Configuration["Jwt:Issuer"]
    ?? throw new InvalidOperationException("No se encontró Jwt:Issuer.");

var jwtAudience =
    builder.Configuration["Jwt:Audience"]
    ?? throw new InvalidOperationException("No se encontró Jwt:Audience.");

var jwtExpirationMinutes = builder.Configuration.GetValue<int?>("Jwt:ExpirationMinutes") ?? 60;

if (string.IsNullOrWhiteSpace(jwtIssuer))
{
    throw new InvalidOperationException("Jwt:Issuer no puede estar vacío.");
}

if (string.IsNullOrWhiteSpace(jwtAudience))
{
    throw new InvalidOperationException("Jwt:Audience no puede estar vacío.");
}

if (jwtExpirationMinutes <= 0)
{
    throw new InvalidOperationException("Jwt:ExpirationMinutes debe ser mayor a cero.");
}

byte[] jwtKeyBytes;

try
{
    jwtKeyBytes = Convert.FromBase64String(jwtKey);
}
catch (FormatException)
{
    throw new InvalidOperationException("Jwt:Key debe tener un formato Base64 válido.");
}

if (jwtKeyBytes.Length < 32)
{
    throw new InvalidOperationException("Jwt:Key debe contener al menos 256 bits.");
}

builder
    .Services.AddAuthentication(options =>
    {
        options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;

        options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;

        options.DefaultScheme = JwtBearerDefaults.AuthenticationScheme;
    })
    .AddJwtBearer(options =>
    {
        // =====================================
        // VALIDACIÓN NORMAL DEL JWT
        // =====================================

        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,

            ValidateAudience = true,

            ValidateLifetime = true,

            ValidateIssuerSigningKey = true,

            RequireSignedTokens = true,

            RequireExpirationTime = true,

            ValidIssuer = jwtIssuer,

            ValidAudience = jwtAudience,

            IssuerSigningKey = new SymmetricSecurityKey(jwtKeyBytes),

            ValidAlgorithms = new[] { SecurityAlgorithms.HmacSha256 },

            ClockSkew = TimeSpan.Zero,
        };

        // =====================================
        // VALIDACIÓN DEL USUARIO
        // =====================================

        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = async context =>
            {
                // -------------------------
                // USER ID DEL TOKEN
                // -------------------------

                var usuarioId = context.Principal?.FindFirst(ClaimTypes.NameIdentifier)?.Value;

                // -------------------------
                // SECURITY STAMP DEL TOKEN
                // -------------------------

                var stampToken = context.Principal?.FindFirst("security_stamp")?.Value;

                if (string.IsNullOrWhiteSpace(usuarioId) || string.IsNullOrWhiteSpace(stampToken))
                {
                    context.Fail("Token inválido.");

                    return;
                }

                // -------------------------
                // USER MANAGER
                // -------------------------

                var userManager = context.HttpContext.RequestServices.GetRequiredService<
                    UserManager<UsuarioAplicacion>
                >();

                // -------------------------
                // USUARIO ACTUAL
                // -------------------------

                var usuario = await userManager.FindByIdAsync(usuarioId);

                if (usuario is null)
                {
                    context.Fail("Usuario inválido.");

                    return;
                }

                // -------------------------
                // USUARIO DESACTIVADO
                // -------------------------

                /*
                 * Esto hace que desactivar
                 * una cuenta invalide también
                 * los JWT existentes.
                 */

                if (!usuario.Activo)
                {
                    context.Fail("Usuario desactivado.");

                    return;
                }

                // -------------------------
                // SECURITY STAMP ACTUAL
                // -------------------------

                var stampActual = await userManager.GetSecurityStampAsync(usuario);

                /*
                 * JWT:
                 * security_stamp = ABC
                 *
                 * Identity actual:
                 * security_stamp = XYZ
                 *
                 * Si no coinciden, hubo un
                 * cambio de seguridad.
                 *
                 * Ejemplo:
                 * cambio/reset de contraseña.
                 */

                if (!string.Equals(stampToken, stampActual, StringComparison.Ordinal))
                {
                    context.Fail("Token revocado.");

                    return;
                }
            },
        };
    });

// =====================================
// AUTORIZACIÓN
// =====================================

builder.Services.AddAuthorization(options =>
{
    /*
     * Todos los endpoints requieren un
     * usuario autenticado por defecto.
     *
     * Solamente quedan públicos aquellos
     * marcados explícitamente con
     * [AllowAnonymous].
     */

    options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
});

// =====================================
// RATE LIMITING
// =====================================
//
// Esta política NO se aplica globalmente.
//
// Solamente se aplica a endpoints que tengan:
//
// [EnableRateLimiting("AuthSensitive")]
//
// Ejemplo:
// - login
// - solicitar recuperación
// - restablecer contraseña
// - activar cuenta
//
// Límite actual:
// 5 requests / minuto / IP
// =====================================

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    options.AddPolicy(
        "AuthSensitive",
        httpContext =>
        {
            var ip = httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

            return RateLimitPartition.GetFixedWindowLimiter(
                partitionKey: ip,
                factory: _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 5,

                    Window = TimeSpan.FromMinutes(1),

                    QueueLimit = 0,

                    QueueProcessingOrder = QueueProcessingOrder.OldestFirst,

                    AutoReplenishment = true,
                }
            );
        }
    );
});

// =====================================
// SERVICIOS
// =====================================

// -----------------------------
// AUTENTICACIÓN
// -----------------------------

builder.Services.AddScoped<ITokenService, TokenService>();

builder.Services.AddScoped<IAuthService, AuthService>();

// -----------------------------
// EMAIL
// -----------------------------

// -----------------------------
// PACIENTES
// -----------------------------

builder.Services.AddScoped<IPacienteService, PacienteService>();

// -----------------------------
// CATEGORÍAS DE ALIMENTOS
// -----------------------------

builder.Services.AddScoped<ICategoriaAlimentoService, CategoriaAlimentoService>();

// -----------------------------
// ALIMENTOS
// -----------------------------

builder.Services.AddScoped<IAlimentoService, AlimentoService>();

// -----------------------------
// EQUIVALENCIAS
// -----------------------------

builder.Services.AddScoped<IEquivalenciaService, EquivalenciaService>();

// -----------------------------
// DIETAS
// -----------------------------

builder.Services.AddScoped<IDietaService, DietaService>();

// -----------------------------
// COMIDAS
// -----------------------------

builder.Services.AddScoped<IComidaService, ComidaService>();

// -----------------------------
// OPCIONES / ITEMS
// -----------------------------

builder.Services.AddScoped<IOpcionComidaService, OpcionComidaService>();

// -----------------------------
// ALTERNATIVAS
// -----------------------------

builder.Services.AddScoped<IAlternativaItemComidaService, AlternativaItemComidaService>();

// -----------------------------
// NOTAS DE PACIENTES
// -----------------------------

builder.Services.AddScoped<INotaPacienteService, NotaPacienteService>();

// -----------------------------
// COMPLEMENTOS DE DIETA
// -----------------------------

builder.Services.AddScoped<IComplementoDietaService, ComplementoDietaService>();

// -----------------------------
// PAGOS
// -----------------------------

builder.Services.AddScoped<IPagoPacienteService, PagoPacienteService>();

// -----------------------------
// PLAN DEL PACIENTE
// -----------------------------

builder.Services.AddScoped<IPlanPacienteService, PlanPacienteService>();

// -----------------------------
// ACTIVACIÓN DE CUENTA
// -----------------------------

builder.Services.AddScoped<IActivacionCuentaService, ActivacionCuentaService>();

// -----------------------------
// PERFIL DEL PACIENTE
// -----------------------------

builder.Services.AddScoped<IPerfilPacienteService, PerfilPacienteService>();

// -----------------------------
// REGISTRO DIARIO DEL PACIENTE
// -----------------------------

builder.Services.AddScoped<IRegistroDiarioService, RegistroDiarioService>();

// -----------------------------
// SEGUIMIENTO SEMANAL
// -----------------------------

builder.Services.AddScoped<ISeguimientoSemanalService, SeguimientoSemanalService>();

// -----------------------------
// RECUPERACIÓN DE PASSWORD
// -----------------------------

builder.Services.AddScoped<IRecuperacionPasswordService, RecuperacionPasswordService>();

// -----------------------------
// CONFIGURACIÓN DE APLICACIÓN
// -----------------------------

builder.Services.Configure<AplicacionOpciones>(
    builder.Configuration.GetSection(AplicacionOpciones.Seccion)
);

// -----------------------------
// DASHBOARD NUTRICIONISTA
// -----------------------------

builder.Services.AddScoped<IDashboardNutricionistaService, DashboardNutricionistaService>();

// -----------------------------
// NOTIFICACIONES
// -----------------------------

builder.Services.AddScoped<INotificacionService, NotificacionService>();

// -----------------------------
// TURNOS
// -----------------------------

builder.Services.AddScoped<ITurnoService, TurnoService>();

// -----------------------------
// DIETAPDF
//
builder.Services.AddScoped<IDietaPdfService, DietaPdfService>();

// -----------------------------
// PLANTILLAS DE DIETA
// -----------------------------

builder.Services.AddScoped<IPlantillaDietaService, PlantillaDietaService>();

// -----------------------------
// CONTROL DE SEGUIMIENTO
// -----------------------------

builder.Services.AddScoped<IControlSeguimientoService, ControlSeguimientoService>();

builder.Services.AddScoped<IMensajePacienteService, MensajePacienteService>();

builder.Services.AddHostedService<ActivacionProgramadaDietasWorker>();

builder.Services.AddScoped<ISustitucionNutricionalService, SustitucionNutricionalService>();

builder.Services.AddScoped<IAplicarSustitucionService, AplicarSustitucionService>();

builder.Services.AddScoped<ICompetenciaService, CompetenciaService>();

// ==========================================
// CATÁLOGO INICIAL DE NUTRICIONISTAS
// ==========================================

builder.Services.AddScoped<ICatalogoInicialService, CatalogoInicialService>();

builder.Services.AddScoped<ICalendarioService, CalendarioService>();

builder.Services.AddScoped<ISolicitudCompetenciaService, SolicitudCompetenciaService>();

// -----------------------------
// PAGOS Y COBROS
// -----------------------------

builder.Services.AddScoped<IPagoPacienteService, PagoPacienteService>();

builder.Services.AddScoped<ICuotaPacienteService, CuotaPacienteService>();

builder.Services.AddScoped<IGestionCobrosService, GestionCobrosService>();
builder.Services.AddScoped<IAvisoCobroPacienteService, AvisoCobroPacienteService>();

// =====================================
// CORS
// =====================================

var allowedOrigins =
    builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
    ?? Array.Empty<string>();

if (allowedOrigins.Length == 0)
{
    throw new InvalidOperationException("No se configuraron orígenes permitidos para CORS.");
}

builder.Services.AddCors(options =>
{
    options.AddPolicy(
        "Frontend",
        policy =>
        {
            policy.WithOrigins(allowedOrigins).AllowAnyHeader().AllowAnyMethod();
        }
    );
});

// =====================================
// BUILD
// =====================================

var app = builder.Build();

// =====================================
// ROLES INICIALES
// =====================================

try
{
    await InicializadorRoles.InicializarAsync(app.Services);
}
catch (Exception ex)
{
    Console.WriteLine("No se pudieron inicializar los roles.");

    Console.WriteLine(ex.ToString());

    /*
     * En desarrollo permitimos continuar para
     * poder diagnosticar el problema.
     *
     * En producción no queremos que la API
     * arranque sin sus roles básicos.
     */

    if (!app.Environment.IsDevelopment())
    {
        throw;
    }
}

// =====================================
// USUARIOS DE PRUEBA
// SOLO DESARROLLO
// =====================================

if (app.Environment.IsDevelopment())
{
    try
    {
        await InicializadorUsuariosPrueba.InicializarAsync(app.Services, app.Configuration);
    }
    catch (Exception ex)
    {
        Console.WriteLine("No se pudieron inicializar los usuarios de prueba.");

        Console.WriteLine(ex.ToString());
    }
}

// =====================================
// OPEN API
// SOLO DESARROLLO
// =====================================

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

// =====================================
// PIPELINE HTTP
// =====================================

if (!app.Environment.IsDevelopment())
{
    /*
     * Evita devolver excepciones internas
     * directamente al cliente.
     */

    app.UseExceptionHandler();

    /*
     * Fuerza políticas HSTS para navegadores
     * en entornos que no sean Development.
     */

    app.UseHsts();
}

// -----------------------------
// HTTPS
// -----------------------------

app.UseHttpsRedirection();

// -----------------------------
// ROUTING
// -----------------------------

app.UseRouting();

// -----------------------------
// CORS
// -----------------------------

app.UseCors("Frontend");

// -----------------------------
// RATE LIMITING
// -----------------------------

app.UseRateLimiter();

// -----------------------------
// AUTENTICACIÓN
// -----------------------------

app.UseAuthentication();

// -----------------------------
// AUTORIZACIÓN
// -----------------------------

app.UseAuthorization();

// -----------------------------
// CONTROLLERS
// -----------------------------

app.MapControllers();

app.Run();
