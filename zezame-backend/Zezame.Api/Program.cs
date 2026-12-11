using FluentValidation;
using FluentValidation.AspNetCore;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Resend;
using System.Security.Claims;
using System.Text;
using System.Threading.RateLimiting;
using Zezame.Api.Email;
using Zezame.Api.Hubs;
using Zezame.Api.Middleware;
using Zezame.Api.Monitoring;
using Zezame.Api.Multitenancy;
using Zezame.Api.Services;
using Zezame.Api.Services.Interfaces;
using Zezame.Domain.Interfaces;
using Zezame.Infrastructure.Persistence;
using Zezame.Infrastructure.Repositories;

var builder = WebApplication.CreateBuilder(args);

// Sin cabecera "Server" (no anuncia la tecnología) y cuerpos de petición limitados a 1 MB:
// la API solo recibe JSON pequeño (los webhooks de Stripe incluidos).
builder.WebHost.ConfigureKestrel(o => {
    o.AddServerHeader = false;
    o.Limits.MaxRequestBodySize = builder.Configuration.GetValue("Limits:MaxRequestBodyBytes", 1_048_576L);
});

// En producción, logs en JSON de una línea: los agregadores (Loki, CloudWatch, Datadog…)
// los indexan por campos y se pueden crear alertas, p. ej. por el evento EmailDeliveryFailed.
if (builder.Environment.IsProduction()) {
    builder.Logging.ClearProviders();
    builder.Logging.AddJsonConsole(o => {
        o.IncludeScopes = false;
        o.TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffZ";
        o.UseUtcTimestamp = true;
    });
}

// Detrás de un proxy inverso (nginx, Traefik, un balanceador…) la IP de la conexión es la del
// proxy: sin esto, todos los usuarios comparten el límite de peticiones y los logs no sirven.
// Solo se confía en X-Forwarded-For/Proto de los proxies indicados (ReverseProxy:KnownProxies,
// IPs, o ReverseProxy:KnownNetworks, redes CIDR, separadas por comas).
var forwardedOptions = ReverseProxySettings.Build(builder.Configuration);

var frontendUrl = builder.Configuration["FrontendUrl"] ?? "http://localhost:4200";

// Los enlaces de los emails (recuperar contraseña, invitaciones, verificación) se construyen
// con FrontendUrl. En producción, un valor ausente o local genera enlaces que no abren nada.
if (builder.Environment.IsProduction() &&
    (!Uri.TryCreate(frontendUrl, UriKind.Absolute, out var frontendUri) || frontendUri.IsLoopback ||
     frontendUri.Scheme != Uri.UriSchemeHttps))
    throw new InvalidOperationException(
        "En Production 'FrontendUrl' (FRONTEND_URL) debe ser la URL pública https del frontend; " +
        "si no, los enlaces de los emails apuntan a una dirección que no existe.");

var jwtKey = builder.Configuration["Jwt:Key"]
    ?? throw new InvalidOperationException(
        "Falta la configuración 'Jwt:Key'. Defínela en user-secrets o en una variable de entorno.");

if (jwtKey.Length < 32)
    throw new InvalidOperationException("'Jwt:Key' debe tener al menos 32 caracteres.");

// Email: "Resend" envía de verdad; "Log" solo escribe en el log (desarrollo/tests).
// Si no se indica proveedor, se usa Resend cuando hay API key y Log en otro caso.
var emailOptions = builder.Configuration.GetSection(EmailOptions.Section).Get<EmailOptions>() ?? new EmailOptions();
var resendKey = builder.Configuration["RESEND_APITOKEN"];
if (builder.Configuration[$"{EmailOptions.Section}:Provider"] is null)
    emailOptions.Provider = string.IsNullOrWhiteSpace(resendKey) ? "Log" : "Resend";
if (builder.Environment.IsProduction() && !emailOptions.Provider.Equals("Resend", StringComparison.OrdinalIgnoreCase))
    throw new InvalidOperationException(
        "En Production el proveedor de email debe ser Resend (Email:Provider) con RESEND_APITOKEN configurado.");

builder.Services.AddCors(o => o.AddPolicy("CorsPolicy", p => p
    .WithOrigins(frontendUrl) // Origen específico, no wildcard
    .AllowAnyMethod()
    .AllowAnyHeader()
    .AllowCredentials()));

builder.Services.AddControllers();

// Errores de validación (FluentValidation / model binding) con el mismo formato que
// GlobalExceptionMiddleware ({ statusCode, message, traceId }) más el detalle por campo.
builder.Services.Configure<Microsoft.AspNetCore.Mvc.ApiBehaviorOptions>(o => {
    o.InvalidModelStateResponseFactory = ctx => {
        // BL-26: los errores de lectura del JSON (model binding) llegan de ASP.NET en inglés.
        var errors = ctx.ModelState
            .Where(kv => kv.Value?.Errors.Count > 0)
            .ToDictionary(kv => kv.Key, kv => kv.Value!.Errors
                .Select(e => Zezame.Api.Validation.SpanishValidation.Translate(kv.Key, e)).Distinct().ToArray());
        // Si hay un error concreto de un campo, se muestra ese y no el genérico de «falta el cuerpo»
        // que ASP.NET añade cuando no puede leer el JSON.
        const string missingBody = Zezame.Api.Validation.SpanishValidation.MissingBody;
        var first = errors.Values.SelectMany(v => v).OrderBy(m => m == missingBody ? 1 : 0).FirstOrDefault() ?? "Datos no válidos.";
        return new Microsoft.AspNetCore.Mvc.BadRequestObjectResult(new {
            statusCode = 400,
            message = first,
            errors,
            traceId = ctx.HttpContext.TraceIdentifier
        });
    };
});

Zezame.Api.Validation.SpanishValidation.Configure();
builder.Services.AddFluentValidationAutoValidation();
builder.Services.AddValidatorsFromAssemblyContaining<Program>();

builder.Services.AddDbContext<ZezameDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("Default")));

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(opts => {
        opts.TokenValidationParameters = new TokenValidationParameters {
            ValidateIssuer = true,
            ValidateAudience = true,
            // Los access tokens caducan (Jwt:AccessTokenMinutes); el cliente los renueva
            // con el refresh token rotatorio.
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30),
            ValidateIssuerSigningKey = true,
            ValidIssuer = builder.Configuration["Jwt:Issuer"],
            ValidAudience = builder.Configuration["Jwt:Audience"],
            IssuerSigningKey = new SymmetricSecurityKey(
                Encoding.UTF8.GetBytes(jwtKey)),
            RoleClaimType = ClaimTypes.Role
        };
        // Configurar JWT para SignalR
        opts.Events = new JwtBearerEvents {
            OnMessageReceived = context => {
                var accessToken = context.Request.Query["access_token"];

                // Si el request es para SignalR hub
                var path = context.HttpContext.Request.Path;
                if (!string.IsNullOrEmpty(accessToken) &&
                    path.StartsWithSegments("/timeHub")) {
                    context.Token = accessToken;
                }
                return Task.CompletedTask;
            },
            OnAuthenticationFailed = context => {
                var logger = context.HttpContext.RequestServices
                    .GetRequiredService<ILogger<Program>>();
                logger.LogWarning(context.Exception,
                    "JWT RECHAZADO: {Message}", context.Exception.Message);
                return Task.CompletedTask;
            },
            OnChallenge = context => {
                // Cada petición anónima a un endpoint protegido pasa por aquí: nivel Debug.
                var logger = context.HttpContext.RequestServices
                    .GetRequiredService<ILogger<Program>>();
                logger.LogDebug(
                    "JWT CHALLENGE: error={Error} desc={Description}",
                    context.Error, context.ErrorDescription);
                return Task.CompletedTask;
            }
        };
    });

builder.Services.AddAuthorization(options => {
    // Managers, Admins y Owners pueden gestionar proyectos/actividades/equipo.
    options.AddPolicy("RequireManager", policy =>
        policy.RequireRole("Manager", "Admin", "Owner"));
    // Admins y Owners: administración de la organización.
    options.AddPolicy("RequireAdmin", policy =>
        policy.RequireRole("Admin", "Owner"));
    // Solo el propietario (p. ej. transferir la propiedad).
    options.AddPolicy("RequireOwner", policy =>
        policy.RequireRole("Owner"));
    // Administración de plataforma (Fase 9). El claim lo pone TenantResolutionMiddleware
    // a partir de la BD; el del token se descarta.
    options.AddPolicy("RequirePlatformAdmin", policy =>
        policy.RequireClaim(TenantResolutionMiddleware.PlatformAdminClaim, "true"));
});

// Rate limiting: limita los intentos en endpoints de autenticación por IP
// para mitigar fuerza bruta y abuso. Política "auth" aplicada en AuthController.
builder.Services.AddRateLimiter(options => {
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (context, ct) => {
        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
            context.HttpContext.Response.Headers.RetryAfter = ((int)retryAfter.TotalSeconds).ToString();
        context.HttpContext.Response.ContentType = "application/json";
        await context.HttpContext.Response.WriteAsync(System.Text.Json.JsonSerializer.Serialize(new {
            statusCode = 429,
            message = "Demasiadas peticiones. Espera un momento y vuelve a intentarlo.",
            traceId = context.HttpContext.TraceIdentifier
        }), ct);
    };
    // Límite general por usuario autenticado (o por IP si es anónimo) para frenar abusos y
    // scraping. Los webhooks de Stripe quedan fuera: llegan en ráfagas y van firmados.
    var apiPermitLimit = builder.Configuration.GetValue("RateLimiting:ApiPermitLimit", 300);
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(ctx => {
        if (ctx.Request.Path.StartsWithSegments("/api/billing/webhook"))
            return RateLimitPartition.GetNoLimiter("webhook");
        var userId = ctx.User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        var key = userId is not null ? "u:" + userId : "ip:" + (ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown");
        return RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions {
            PermitLimit = apiPermitLimit,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        });
    });
    options.AddPolicy("auth", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions {
                PermitLimit = builder.Configuration.GetValue("RateLimiting:AuthPermitLimit", 10),
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));
});

builder.Services.AddSignalR();

builder.Services.Configure<EmailOptions>(o => {
    o.Provider = emailOptions.Provider;
    o.From = emailOptions.From;
});
if (emailOptions.Provider.Equals("Resend", StringComparison.OrdinalIgnoreCase)) {
    if (string.IsNullOrWhiteSpace(resendKey))
        throw new InvalidOperationException("Email:Provider=Resend requiere RESEND_APITOKEN.");
    builder.Services.AddOptions();
    builder.Services.AddHttpClient<ResendClient>();
    builder.Services.Configure<ResendClientOptions>(o => o.ApiToken = resendKey);
    builder.Services.AddTransient<IResend, ResendClient>();
    builder.Services.AddScoped<ResendEmailSender>();
    builder.Services.AddScoped<IEmailSender>(sp => new MonitoredEmailSender(
        sp.GetRequiredService<ResendEmailSender>(),
        sp.GetRequiredService<EmailDeliveryMonitor>(),
        sp.GetRequiredService<ILogger<MonitoredEmailSender>>()));
} else {
    builder.Services.AddScoped<IEmailSender, LogEmailSender>();
}

// Monitorización: estado de los envíos de email y comprobaciones de salud (/health/*).
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<EmailDeliveryMonitor>();
builder.Services.AddHealthChecks()
    .AddCheck<DatabaseHealthCheck>("database", tags: [HealthEndpoints.ReadyTag])
    .AddCheck<EmailHealthCheck>("email", tags: [HealthEndpoints.ReadyTag]);

// Repositorios
builder.Services.AddScoped(typeof(IRepository<>), typeof(Repository<>));
builder.Services.AddScoped<IUserRepository, UserRepository>();
builder.Services.AddScoped<IProjectRepository, ProjectRepository>();
builder.Services.AddScoped<IActivityRepository, ActivityRepository>();
builder.Services.AddScoped<ITimeEntryRepository, TimeEntryRepository>();
builder.Services.AddScoped<ITimeCorrectionRequestRepository, TimeCorrectionRequestRepository>();
builder.Services.AddScoped<IAvatarRepository, AvatarRepository>();
builder.Services.AddScoped<IRefreshTokenRepository, RefreshTokenRepository>();
builder.Services.AddScoped<IUserTokenRepository, UserTokenRepository>();
builder.Services.AddScoped<IInvitationRepository, InvitationRepository>();
builder.Services.AddScoped<INotificationRepository, NotificationRepository>();
builder.Services.AddScoped<IOrganizationRepository, OrganizationRepository>();
builder.Services.AddScoped<ISubscriptionRepository, SubscriptionRepository>();
builder.Services.AddScoped<IPlanRepository, PlanRepository>();
builder.Services.AddScoped<IPlatformRepository, PlatformRepository>();
builder.Services.AddScoped<IUnitOfWork, UnitOfWork>();

// Contexto de tenant (organización de la petición), consumido por el query filter de EF.
builder.Services.AddScoped<ITenantContext, TenantContext>();


// Servicios
builder.Services.AddScoped<IAuthorizationService, AuthorizationService>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<LinkedAccountService>();
builder.Services.AddScoped<ITokenIssuer>(sp => sp.GetRequiredService<AuthService>());
builder.Services.AddScoped<InvitationService>();
builder.Services.AddScoped<SubscriptionService>();
builder.Services.Configure<Zezame.Api.Billing.StripeOptions>(builder.Configuration.GetSection("Stripe"));
// La clave secreta puede venir como Stripe:SecretKey o como ApiKeys:Stripe (nombre usado en user-secrets).
builder.Services.PostConfigure<Zezame.Api.Billing.StripeOptions>(o => {
    if (string.IsNullOrWhiteSpace(o.SecretKey)) o.SecretKey = builder.Configuration["ApiKeys:Stripe"];
});
builder.Services.AddSingleton<Zezame.Api.Billing.IPaymentGateway, Zezame.Api.Billing.StripePaymentGateway>();
builder.Services.AddScoped<PaymentService>();
builder.Services.AddScoped<SeatService>();
builder.Services.AddScoped<PlatformService>();
builder.Services.AddScoped<MemberService>();
builder.Services.AddScoped<AccountRemovalService>();
builder.Services.AddScoped<AccountService>();
builder.Services.AddScoped<IAccountRemovalRepository, AccountRemovalRepository>();
// Anonimiza a diario las bajas cuyo plazo de conservación terminó (no en los tests).
if (!builder.Environment.IsEnvironment("Testing"))
    builder.Services.AddHostedService<RetentionAnonymizationJob>();
// BL-31: aviso de temporizador olvidado (cada 10 min; no en los tests).
builder.Services.AddScoped<ForgottenTimerService>();
if (!builder.Environment.IsEnvironment("Testing"))
    builder.Services.AddHostedService<ForgottenTimerJob>();
// BL-38: cumpleaños del equipo (felicitación en la campana, cada hora; no en los tests).
builder.Services.AddScoped<BirthdayService>();
builder.Services.AddScoped<BirthdayGreetingService>();
if (!builder.Environment.IsEnvironment("Testing"))
    builder.Services.AddHostedService<BirthdayJob>();
builder.Services.AddScoped<IProjectService, ProjectService>();
builder.Services.AddScoped<ActivityService>();
builder.Services.AddScoped<TimeService>();
builder.Services.AddScoped<ReportService>();
builder.Services.AddScoped<TimeAccessService>();
builder.Services.AddScoped<RequestTimeZone>();
builder.Services.AddScoped<RangeReportService>();
builder.Services.AddScoped<TeamStatusService>();
builder.Services.AddScoped<CorrectionService>();
// BL-32: verificación en dos pasos (TOTP).
builder.Services.AddSingleton<Zezame.Api.Security.TwoFactorSecretProtector>();
builder.Services.AddScoped<TwoFactorService>();
builder.Services.AddScoped<AvatarService>();
builder.Services.AddScoped<WorkWeekService>();
builder.Services.AddScoped<NotificationService>();

builder.Services.AddHttpContextAccessor();

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();

if (forwardedOptions is not null)
    app.UseForwardedHeaders(forwardedOptions);

LogProductionWarnings(app, forwardedOptions is not null);

// El middleware de excepciones va primero para envolver toda la tubería.
app.UseMiddleware<GlobalExceptionMiddleware>();
app.UseMiddleware<Zezame.Api.Security.SecurityHeadersMiddleware>();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}
if (!app.Environment.IsDevelopment())
    app.UseHsts();
app.UseHttpsRedirection();
app.UseCors("CorsPolicy");

app.UseAuthentication();
// Valida la sesión contra la BD (usuario/organización activos, rol vigente) y fija el
// tenant. Va ANTES de UseAuthorization para que las policies usen el rol real.
app.UseMiddleware<TenantResolutionMiddleware>();
app.UseAuthorization();

app.UseRateLimiter();

app.MapHub<TimeHub>("/timeHub");
app.MapControllers();
app.MapZezameHealth();

app.Run();

// Configuración que no impide arrancar pero conviene revisar antes de abrir al público.
static void LogProductionWarnings(WebApplication app, bool proxyConfigured) {
    if (!app.Environment.IsProduction()) return;
    var cfg = app.Configuration;
    if (!proxyConfigured)
        app.Logger.LogWarning("ReverseProxy no configurado: si la API está detrás de un proxy, el límite de peticiones " +
                              "y los logs verán la IP del proxy. Define ReverseProxy__KnownProxies o ReverseProxy__KnownNetworks.");
    if (string.IsNullOrWhiteSpace(cfg["TwoFactor:EncryptionKey"]))
        app.Logger.LogWarning("TwoFactor:EncryptionKey no definida: los secretos de la verificación en dos pasos se cifran con " +
                              "una clave derivada de Jwt:Key; cambiar Jwt:Key obligaría a todos a volver a activarla.");
    var stripeKey = cfg["Stripe:SecretKey"] ?? cfg["ApiKeys:Stripe"];
    if (string.IsNullOrWhiteSpace(stripeKey) || string.IsNullOrWhiteSpace(cfg["Stripe:WebhookSecret"]))
        app.Logger.LogWarning("Stripe sin SecretKey o WebhookSecret: los planes de pago no funcionarán.");
    else if (stripeKey.StartsWith("sk_test_", StringComparison.Ordinal))
        app.Logger.LogWarning("Stripe usa una clave de PRUEBAS (sk_test_) en Production: no se cobrará de verdad.");
}

// Visible para WebApplicationFactory en los tests de integración.
public partial class Program { }
