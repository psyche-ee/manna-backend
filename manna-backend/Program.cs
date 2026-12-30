using System.Text;
using System.Text.Json.Serialization;
using manna_backend.Data;
using manna_backend.Exceptions;
using manna_backend.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authentication.OAuth.Claims;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);

var port = Environment.GetEnvironmentVariable("PORT");
if (!string.IsNullOrWhiteSpace(port))
{
    // Render assigns the listening port at runtime.
    builder.WebHost.UseUrls($"http://0.0.0.0:{port}");
}

var connectionString = NormalizeConnectionString(
    builder.Configuration.GetConnectionString("DefaultConnection")
    ?? Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection")
    ?? "");
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(connectionString));

var frontendBaseUrl = (builder.Configuration["App:FrontendBaseUrl"] ?? "http://localhost:5173").TrimEnd('/');
var configuredOrigins = builder.Configuration["Cors:AllowedOrigins"];
var corsOrigins = (string.IsNullOrWhiteSpace(configuredOrigins) ? frontendBaseUrl : configuredOrigins)
    .Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
    .Append(frontendBaseUrl)
    .Where(origin => !string.IsNullOrWhiteSpace(origin))
    .Distinct(StringComparer.OrdinalIgnoreCase)
    .ToArray();

builder.Services.AddCors(options =>
{
    options.AddPolicy("FrontendCors", policy =>
    {
        policy.WithOrigins(corsOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod();
    });
});

// Render (and other hosts) terminate TLS at the proxy. Trust forwarded headers so the app
// sees the original scheme/host, which keeps Google OAuth redirects and URL generation correct.
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

var jwtKey = builder.Configuration["Jwt:Key"] ?? Environment.GetEnvironmentVariable("Jwt__Key") ?? "";
var jwtIssuer = builder.Configuration["Jwt:Issuer"] ?? "ManNa.Api";
var jwtAudience = builder.Configuration["Jwt:Audience"] ?? "ManNa.Client";

var googleSettings = builder.Configuration
    .GetSection(GoogleAuthSettings.SectionName)
    .Get<GoogleAuthSettings>() ?? new GoogleAuthSettings();
builder.Services.Configure<GoogleAuthSettings>(
    builder.Configuration.GetSection(GoogleAuthSettings.SectionName));

var authentication = builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtIssuer,
            ValidAudience = jwtAudience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey))
        };
    });

// Google sign-in stays disabled until both credentials are configured. This lets the API run
// locally without Google secrets while making the provider discoverable at /api/auth/providers.
if (googleSettings.IsConfigured)
{
    authentication
        .AddCookie(GoogleAuthSettings.ExternalCookieScheme)
        .AddGoogle(options =>
        {
            options.ClientId = googleSettings.ClientId!;
            options.ClientSecret = googleSettings.ClientSecret!;
            options.SignInScheme = GoogleAuthSettings.ExternalCookieScheme;
            options.CallbackPath = GoogleAuthSettings.CallbackPath;

            // The callback rejects accounts whose email Google has not verified.
            options.ClaimActions.MapJsonKey("email_verified", "email_verified");

            // Consent denial and provider errors must return to the app instead of surfacing a raw API error.
            options.Events.OnRemoteFailure = context =>
            {
                var message = Uri.EscapeDataString("Google sign-in was cancelled or failed.");
                context.Response.Redirect($"{frontendBaseUrl}/auth/callback#error={message}");
                context.HandleResponse();
                return Task.CompletedTask;
            };
        });
}

builder.Services.AddAuthorization();

var emailSettings = builder.Configuration
    .GetSection(EmailSettings.SectionName)
    .Get<EmailSettings>() ?? new EmailSettings();
builder.Services.Configure<EmailSettings>(
    builder.Configuration.GetSection(EmailSettings.SectionName));

builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IProjectAuthorizationService, ProjectAuthorizationService>();
builder.Services.AddScoped<IProjectService, ProjectService>();
builder.Services.AddScoped<IInvitationService, InvitationService>();
builder.Services.AddScoped<ITaskService, TaskService>();
builder.Services.AddScoped<INotificationService, NotificationService>();
builder.Services.AddScoped<ITaskLabelService, TaskLabelService>();
builder.Services.AddScoped<ITaskChecklistService, TaskChecklistService>();
builder.Services.AddScoped<ITaskDependencyService, TaskDependencyService>();
builder.Services.AddScoped<ITaskWatcherService, TaskWatcherService>();
builder.Services.AddScoped<ITaskAttachmentService, TaskAttachmentService>();
builder.Services.AddScoped<ITaskTemplateService, TaskTemplateService>();
builder.Services.AddScoped<IRecurringTaskService, RecurringTaskService>();
builder.Services.AddHostedService<RecurringTaskBackgroundService>();

if (emailSettings.UsesMailjet)
{
    builder.Services.AddHttpClient(MailjetEmailService.HttpClientName, client =>
    {
        client.BaseAddress = new Uri("https://api.mailjet.com/");
        client.Timeout = TimeSpan.FromSeconds(20);
    });
    builder.Services.AddScoped<MailjetEmailService>();
    builder.Services.AddScoped<IEmailService>(services => services.GetRequiredService<MailjetEmailService>());
}
else
{
    builder.Services.AddScoped<IEmailService, DevelopmentFileEmailService>();
}

builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false));
    });

var app = builder.Build();

var applyMigrationsOnStartup = app.Configuration.GetValue<bool>("Database:ApplyMigrationsOnStartup");
if (applyMigrationsOnStartup)
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await db.Database.MigrateAsync();
}

var emailProviderRequested =
    !string.IsNullOrWhiteSpace(emailSettings.Provider) || emailSettings.Mailjet.IsConfigured;
if (emailProviderRequested && !emailSettings.UsesMailjet)
{
    app.Logger.LogWarning(
        "The email provider is not fully configured. Activation and invitation emails will be written to " +
        "the development outbox. Set Email:Mailjet:ApiKey, Email:Mailjet:SecretKey, and Email:FromEmail " +
        "to send real email.");
}

app.UseForwardedHeaders();

if (string.IsNullOrWhiteSpace(port))
{
    // Local development can use HTTPS redirection. On Render the container listens on HTTP
    // behind a TLS-terminating proxy, so redirecting here would break requests.
    app.UseHttpsRedirection();
}

app.UseCors("FrontendCors");
app.UseMiddleware<ApiExceptionMiddleware>();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/", () => Results.Ok(new { name = "ManNa API", status = "ok" }));
app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
app.MapGet("/ping", () => Results.Ok(new { status = "ok", utc = DateTime.UtcNow }));
app.MapGet("/api/ping", () => Results.Ok(new { status = "ok", utc = DateTime.UtcNow }));
app.MapControllers();

app.Run();

static string NormalizeConnectionString(string connectionString)
{
    if (string.IsNullOrWhiteSpace(connectionString))
    {
        return connectionString;
    }

    if (!connectionString.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase) &&
        !connectionString.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase))
    {
        return connectionString;
    }

    // Render exposes Postgres URLs as postgres://user:pass@host:port/db.
    // Convert them to Npgsql's key-value format so EF Core can use them directly.
    var uri = new Uri(connectionString);
    var userInfo = uri.UserInfo.Split(':', 2);
    var user = Uri.UnescapeDataString(userInfo[0]);
    var password = userInfo.Length > 1 ? Uri.UnescapeDataString(userInfo[1]) : string.Empty;
    var database = uri.AbsolutePath.TrimStart('/');
    var port = uri.IsDefaultPort ? 5432 : uri.Port;

    var parts = new List<string>
    {
        $"Host={uri.Host}",
        $"Port={port}",
        $"Database={database}",
        $"Username={user}",
        $"Password={password}"
    };

    var query = uri.Query.TrimStart('?');
    var hasSslMode = false;
    if (!string.IsNullOrWhiteSpace(query))
    {
        foreach (var pair in query.Split('&', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var kv = pair.Split('=', 2);
            var key = Uri.UnescapeDataString(kv[0]);
            var value = kv.Length > 1 ? Uri.UnescapeDataString(kv[1]) : string.Empty;

            if (key.Equals("sslmode", StringComparison.OrdinalIgnoreCase))
            {
                hasSslMode = true;
                parts.Add($"SSL Mode={value}");
            }
            else
            {
                parts.Add($"{key}={value}");
            }
        }
    }

    if (!hasSslMode && !uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase) &&
        !uri.Host.Equals("127.0.0.1", StringComparison.OrdinalIgnoreCase))
    {
        // Render Postgres connections require SSL.
        parts.Add("SSL Mode=Require");
        parts.Add("Trust Server Certificate=true");
    }

    return string.Join(';', parts);
}

public class RecurringTaskBackgroundService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<RecurringTaskBackgroundService> _logger;

    public RecurringTaskBackgroundService(IServiceScopeFactory scopeFactory, ILogger<RecurringTaskBackgroundService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Process recurring task occurrences every minute.
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var recurringTaskService = scope.ServiceProvider.GetRequiredService<IRecurringTaskService>();
                await recurringTaskService.ProcessDueOccurrencesAsync();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error processing recurring task occurrences.");
            }

            await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
        }
    }
}