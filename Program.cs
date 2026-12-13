using System.Text;
using System.Text.Json.Serialization;
using manna_backend.Data;
using manna_backend.Exceptions;
using manna_backend.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authentication.OAuth.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection")
    ?? "";
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(connectionString));

builder.Services.AddCors(options =>
{
    options.AddPolicy("DevCors", policy =>
    {
        policy.WithOrigins("http://localhost:5173", "http://localhost:3000")
            .AllowAnyHeader()
            .AllowAnyMethod();
    });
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
    var frontendBaseUrl = (builder.Configuration["App:FrontendBaseUrl"] ?? "http://localhost:5173").TrimEnd('/');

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

var emailProviderRequested =
    !string.IsNullOrWhiteSpace(emailSettings.Provider) || emailSettings.Mailjet.IsConfigured;
if (emailProviderRequested && !emailSettings.UsesMailjet)
{
    app.Logger.LogWarning(
        "The email provider is not fully configured. Activation and invitation emails will be written to " +
        "the development outbox. Set Email:Mailjet:ApiKey, Email:Mailjet:SecretKey, and Email:FromEmail " +
        "to send real email.");
}

if (app.Environment.IsDevelopment())
{
    app.UseCors("DevCors");
}

app.UseMiddleware<ApiExceptionMiddleware>();
app.UseHttpsRedirection();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

app.Run();
