using System.IdentityModel.Tokens.Jwt;
using System.Net.Mail;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using manna_backend.Data;
using manna_backend.DTOs;
using manna_backend.Entities;
using manna_backend.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

namespace manna_backend.Services;

public class AuthService : IAuthService
{
    private const int ActivationExpiryHoursDefault = 24;
    private const int ResendCooldownSecondsDefault = 60;
    private const int PasswordResetExpiryHoursDefault = 1;
    private const int PasswordResetCooldownSecondsDefault = 60;
    private const string GenericPasswordResetMessage =
        "If that email belongs to an account, a password reset email is on its way.";

    private readonly AppDbContext _db;
    private readonly IConfiguration _config;
    private readonly IEmailService _emailService;
    private readonly ILogger<AuthService> _logger;

    public AuthService(
        AppDbContext db,
        IConfiguration config,
        IEmailService emailService,
        ILogger<AuthService> logger)
    {
        _db = db;
        _config = config;
        _emailService = emailService;
        _logger = logger;
    }

    public async Task<RegisterResponse?> RegisterAsync(RegisterRequest request)
    {
        var email = NormalizeEmail(request.Email);
        var fullName = NormalizeFullName(request.FullName);
        ValidatePassword(request.Password);

        if (await _db.Users.AnyAsync(u => u.Email == email))
            return null;

        var now = DateTime.UtcNow;
        var activation = CreateActivation(now);

        var user = new User
        {
            Email = email,
            FullName = fullName,
            PasswordHash = HashPassword(request.Password),
            IsActive = false,
            ActivatedAt = null,
            ActivationTokenHash = activation.Hash,
            ActivationTokenExpiresAt = activation.ExpiresAt,
            ActivationSentAt = now,
            CreatedAt = now,
            UpdatedAt = now
        };

        _db.Users.Add(user);
        await _db.SaveChangesAsync();

        var delivery = await DeliverActivationAsync(
            user,
            activation.RawToken,
            request.ReturnUrl);

        return new RegisterResponse(user.Email, delivery.Sent, delivery.Message);
    }

    public async Task<LoginResult> LoginAsync(LoginRequest request)
    {
        if (request is null)
            return new LoginResult(LoginOutcome.InvalidCredentials, null);

        var normalizedEmail = (request.Email ?? string.Empty).Trim().ToLowerInvariant();
        if (normalizedEmail.Length == 0 || string.IsNullOrEmpty(request.Password))
            return new LoginResult(LoginOutcome.InvalidCredentials, null);

        var user = await _db.Users.FirstOrDefaultAsync(u => u.Email == normalizedEmail);
        if (user == null || string.IsNullOrEmpty(user.PasswordHash) || !VerifyPassword(request.Password, user.PasswordHash))
            return new LoginResult(LoginOutcome.InvalidCredentials, null);

        if (!user.IsActive)
            return new LoginResult(LoginOutcome.AccountNotActivated, null);

        return new LoginResult(LoginOutcome.Success, BuildAuthResponse(user));
    }

    public async Task<AuthResponse?> ActivateAsync(string token)
    {
        var normalizedToken = (token ?? string.Empty).Trim();
        if (normalizedToken.Length == 0)
            return null;

        var hash = SecureToken.Hash(normalizedToken);
        var user = await _db.Users.FirstOrDefaultAsync(u => u.ActivationTokenHash == hash);
        if (user == null)
            return null;

        var now = DateTime.UtcNow;

        if (user.IsActive)
            return null;

        if (user.ActivationTokenExpiresAt is null || user.ActivationTokenExpiresAt <= now)
        {
            // Expired links cannot be reused; a new token is created by the resend endpoint.
            user.ActivationTokenHash = null;
            user.ActivationTokenExpiresAt = null;
            user.UpdatedAt = now;
            await _db.SaveChangesAsync();
            return null;
        }

        user.IsActive = true;
        user.ActivatedAt = now;
        user.ActivationTokenHash = null;
        user.ActivationTokenExpiresAt = null;
        user.ActivationSentAt = null;
        user.UpdatedAt = now;

        await _db.SaveChangesAsync();

        return BuildAuthResponse(user);
    }

    public async Task<EmailDeliveryResult> ResendActivationAsync(string email, string? returnUrl)
    {
        var normalizedEmail = NormalizeEmail(email);
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Email == normalizedEmail);

        if (user == null || user.IsActive)
        {
            // Do not reveal whether an account exists or is already active.
            return new EmailDeliveryResult(true, "No activation email was sent.");
        }

        var now = DateTime.UtcNow;
        var cooldownSeconds = int.TryParse(
            _config["AccountActivation:ResendCooldownSeconds"],
            out var configuredCooldown) && configuredCooldown >= 0
            ? configuredCooldown
            : ResendCooldownSecondsDefault;

        if (user.ActivationSentAt is not null &&
            user.ActivationSentAt > now.AddSeconds(-cooldownSeconds))
        {
            return new EmailDeliveryResult(
                true,
                "An activation email was sent recently. Check your inbox before trying again.");
        }

        var activation = CreateActivation(now);
        user.ActivationTokenHash = activation.Hash;
        user.ActivationTokenExpiresAt = activation.ExpiresAt;
        user.ActivationSentAt = now;
        user.UpdatedAt = now;

        await _db.SaveChangesAsync();

        return await DeliverActivationAsync(user, activation.RawToken, returnUrl);
    }

    public async Task<AuthResponse?> LoginWithGoogleAsync(string email, string? fullName)
    {
        if (string.IsNullOrWhiteSpace(email)) return null;

        var normalizedEmail = email.Trim().ToLowerInvariant();
        if (normalizedEmail.Length > 320) return null;

        var user = await _db.Users.FirstOrDefaultAsync(u => u.Email == normalizedEmail);
        if (user == null)
        {
            // External accounts never receive a password, so password login cannot be used for them.
            var now = DateTime.UtcNow;
            user = new User
            {
                Email = normalizedEmail,
                FullName = BuildFullName(normalizedEmail, fullName),
                IsActive = true,
                ActivatedAt = now,
                CreatedAt = now,
                UpdatedAt = now
            };

            _db.Users.Add(user);
            await _db.SaveChangesAsync();
        }
        else if (!user.IsActive)
        {
            // Google has verified this email address, so a pending local registration can be completed.
            var now = DateTime.UtcNow;
            user.IsActive = true;
            user.ActivatedAt = now;
            user.ActivationTokenHash = null;
            user.ActivationTokenExpiresAt = null;
            user.ActivationSentAt = null;
            user.UpdatedAt = now;
            await _db.SaveChangesAsync();
        }

        return BuildAuthResponse(user);
    }

    public async Task<PasswordChangeResult> ChangePasswordAsync(
        Guid userId,
        string? currentPassword,
        string newPassword)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId);
        if (user == null)
            return new PasswordChangeResult(PasswordChangeOutcome.UserNotFound);

        ValidatePassword(newPassword);

        if (!string.IsNullOrEmpty(user.PasswordHash))
        {
            if (string.IsNullOrEmpty(currentPassword) || !VerifyPassword(currentPassword, user.PasswordHash))
                return new PasswordChangeResult(PasswordChangeOutcome.IncorrectPassword);

            if (VerifyPassword(newPassword, user.PasswordHash))
                return new PasswordChangeResult(PasswordChangeOutcome.PasswordUnchanged);
        }

        var now = DateTime.UtcNow;
        user.PasswordHash = HashPassword(newPassword);
        user.PasswordChangedAt = now;
        ClearPasswordReset(user);
        user.UpdatedAt = now;

        await _db.SaveChangesAsync();

        var delivery = await DeliverPasswordChangedAsync(user, now);
        return new PasswordChangeResult(PasswordChangeOutcome.Success, delivery);
    }

    public async Task<EmailDeliveryResult> RequestPasswordResetAsync(string email)
    {
        var normalizedEmail = NormalizeEmail(email);
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Email == normalizedEmail);

        // Unknown, inactive, and external-only accounts get the same response but no email.
        if (user == null || !user.IsActive || string.IsNullOrEmpty(user.PasswordHash))
            return new EmailDeliveryResult(true, GenericPasswordResetMessage);

        var now = DateTime.UtcNow;
        var cooldownSeconds = int.TryParse(
            _config["PasswordReset:ResendCooldownSeconds"],
            out var configuredCooldown) && configuredCooldown >= 0
            ? configuredCooldown
            : PasswordResetCooldownSecondsDefault;

        if (user.PasswordResetSentAt is not null &&
            user.PasswordResetSentAt > now.AddSeconds(-cooldownSeconds))
        {
            return new EmailDeliveryResult(
                true,
                "A password reset email was sent recently. Check your inbox before trying again.");
        }

        var expiresHours = int.TryParse(
            _config["PasswordReset:ExpiresHours"],
            out var configuredHours) && configuredHours > 0
            ? configuredHours
            : PasswordResetExpiryHoursDefault;

        var rawToken = SecureToken.Create();
        user.PasswordResetTokenHash = SecureToken.Hash(rawToken);
        user.PasswordResetTokenExpiresAt = now.AddHours(expiresHours);
        user.PasswordResetSentAt = now;
        user.UpdatedAt = now;

        await _db.SaveChangesAsync();

        return await DeliverPasswordResetAsync(user, rawToken);
    }

    public async Task<PasswordResetResult> ResetPasswordAsync(string token, string newPassword)
    {
        var normalizedToken = (token ?? string.Empty).Trim();
        if (normalizedToken.Length == 0)
            return new PasswordResetResult(PasswordResetOutcome.InvalidToken);

        var hash = SecureToken.Hash(normalizedToken);
        var user = await _db.Users.FirstOrDefaultAsync(u => u.PasswordResetTokenHash == hash);
        if (user == null)
            return new PasswordResetResult(PasswordResetOutcome.InvalidToken);

        var now = DateTime.UtcNow;

        if (!user.IsActive || user.PasswordResetTokenExpiresAt is null || user.PasswordResetTokenExpiresAt <= now)
        {
            // Expired links cannot be reused; requesting a new reset email issues a fresh token.
            ClearPasswordReset(user);
            user.UpdatedAt = now;
            await _db.SaveChangesAsync();
            return new PasswordResetResult(PasswordResetOutcome.InvalidToken);
        }

        ValidatePassword(newPassword);

        if (!string.IsNullOrEmpty(user.PasswordHash) && VerifyPassword(newPassword, user.PasswordHash))
            throw new ValidationFailedException("Choose a password different from your current one.");

        user.PasswordHash = HashPassword(newPassword);
        user.PasswordChangedAt = now;
        ClearPasswordReset(user);
        user.UpdatedAt = now;

        await _db.SaveChangesAsync();

        var delivery = await DeliverPasswordChangedAsync(user, now);
        return new PasswordResetResult(PasswordResetOutcome.Success, delivery);
    }

    private async Task<EmailDeliveryResult> DeliverActivationAsync(
        User user,
        string rawToken,
        string? returnUrl)
    {
        var frontendBaseUrl = (_config["App:FrontendBaseUrl"] ?? "http://localhost:5173").TrimEnd('/');
        var normalizedReturnUrl = AuthRedirects.NormalizeReturnUrl(returnUrl);
        var activationLink = $"{frontendBaseUrl}/activate?token={Uri.EscapeDataString(rawToken)}";

        if (!string.Equals(normalizedReturnUrl, "/dashboard", StringComparison.Ordinal))
            activationLink += $"&returnUrl={Uri.EscapeDataString(normalizedReturnUrl)}";

        try
        {
            return await _emailService.SendAccountActivationAsync(new AccountActivationEmailMessage(
                user.Email,
                user.FullName,
                activationLink,
                user.ActivationTokenExpiresAt ?? DateTime.UtcNow.AddHours(ActivationExpiryHoursDefault)));
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Failed to deliver the account activation email for user {UserId}", user.Id);
            return new EmailDeliveryResult(
                false,
                "Your account was created, but the activation email could not be sent. Try resending it from the sign-in page.");
        }
    }

    private (string RawToken, string Hash, DateTime ExpiresAt) CreateActivation(DateTime now)
    {
        var rawToken = SecureToken.Create();
        var expiresHours = int.TryParse(
            _config["AccountActivation:ExpiresHours"],
            out var configuredHours) && configuredHours > 0
            ? configuredHours
            : ActivationExpiryHoursDefault;

        return (rawToken, SecureToken.Hash(rawToken), now.AddHours(expiresHours));
    }

    private async Task<EmailDeliveryResult> DeliverPasswordResetAsync(User user, string rawToken)
    {
        var frontendBaseUrl = (_config["App:FrontendBaseUrl"] ?? "http://localhost:5173").TrimEnd('/');
        var resetLink = $"{frontendBaseUrl}/reset-password?token={Uri.EscapeDataString(rawToken)}";

        try
        {
            return await _emailService.SendPasswordResetAsync(new PasswordResetEmailMessage(
                user.Email,
                user.FullName,
                resetLink,
                user.PasswordResetTokenExpiresAt ?? DateTime.UtcNow.AddHours(PasswordResetExpiryHoursDefault)));
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Failed to deliver the password reset email for user {UserId}", user.Id);
            return new EmailDeliveryResult(
                false,
                "The password reset email could not be sent. Try again later.");
        }
    }

    private async Task<EmailDeliveryResult> DeliverPasswordChangedAsync(User user, DateTime changedAt)
    {
        var frontendBaseUrl = (_config["App:FrontendBaseUrl"] ?? "http://localhost:5173").TrimEnd('/');
        var securityUrl = $"{frontendBaseUrl}/forgot-password";

        try
        {
            return await _emailService.SendPasswordChangedAsync(new PasswordChangedEmailMessage(
                user.Email,
                user.FullName,
                changedAt,
                securityUrl));
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Failed to deliver the password changed email for user {UserId}", user.Id);
            return new EmailDeliveryResult(
                false,
                "Your password was changed, but the confirmation email could not be sent.");
        }
    }

    private static void ClearPasswordReset(User user)
    {
        user.PasswordResetTokenHash = null;
        user.PasswordResetTokenExpiresAt = null;
        user.PasswordResetSentAt = null;
    }

    private AuthResponse BuildAuthResponse(User user) =>
        new(GenerateToken(user), user.Id, user.Email, user.FullName, !string.IsNullOrEmpty(user.PasswordHash));

    private static string NormalizeEmail(string? email)
    {
        var trimmed = (email ?? string.Empty).Trim();
        if (trimmed.Length == 0)
            throw new ValidationFailedException("Email address is required.");
        if (trimmed.Length > 320)
            throw new ValidationFailedException("Email address is too long.");

        try
        {
            var address = new MailAddress(trimmed);
            if (!string.Equals(address.Address, trimmed, StringComparison.OrdinalIgnoreCase))
                throw new ValidationFailedException("Enter a valid email address.");
            return address.Address.ToLowerInvariant();
        }
        catch (FormatException)
        {
            throw new ValidationFailedException("Enter a valid email address.");
        }
    }

    private static string NormalizeFullName(string? fullName)
    {
        var trimmed = (fullName ?? string.Empty).Trim();
        if (trimmed.Length == 0)
            throw new ValidationFailedException("Full name is required.");
        if (trimmed.Length > 200)
            throw new ValidationFailedException("Full name must be 200 characters or fewer.");
        return trimmed;
    }

    private static void ValidatePassword(string? password)
    {
        if (string.IsNullOrWhiteSpace(password) || password.Length < 6)
            throw new ValidationFailedException("Password must be at least 6 characters.");
        if (password.Length > 128)
            throw new ValidationFailedException("Password must be 128 characters or fewer.");
    }

    private static string BuildFullName(string email, string? fullName)
    {
        var name = string.IsNullOrWhiteSpace(fullName)
            ? email.Split('@', 2)[0]
            : fullName.Trim();

        return name.Length > 200 ? name[..200] : name;
    }

    private string GenerateToken(User user)
    {
        var key = _config["Jwt:Key"] ?? Environment.GetEnvironmentVariable("Jwt__Key") ?? throw new InvalidOperationException("JWT Key not configured");
        var issuer = _config["Jwt:Issuer"] ?? "ManNa.Api";
        var audience = _config["Jwt:Audience"] ?? "ManNa.Client";
        var expiresMinutes = int.TryParse(_config["Jwt:ExpiresMinutes"], out var m) ? m : 60;

        var claims = new List<Claim>
        {
            new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new Claim(JwtRegisteredClaimNames.Email, user.Email),
            new Claim("fullName", user.FullName),
            new Claim("hasPassword", (!string.IsNullOrEmpty(user.PasswordHash)).ToString().ToLowerInvariant())
        };

        var signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key));
        var creds = new SigningCredentials(signingKey, SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            expires: DateTime.UtcNow.AddMinutes(expiresMinutes),
            signingCredentials: creds
        );
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private static string HashPassword(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, 100000, HashAlgorithmName.SHA256, 32);
        return $"{Convert.ToBase64String(salt)}.{Convert.ToBase64String(hash)}";
    }

    private static bool VerifyPassword(string password, string stored)
    {
        var parts = stored.Split('.');
        if (parts.Length != 2) return false;
        var salt = Convert.FromBase64String(parts[0]);
        var hash = Convert.FromBase64String(parts[1]);
        var test = Rfc2898DeriveBytes.Pbkdf2(password, salt, 100000, HashAlgorithmName.SHA256, 32);
        return CryptographicOperations.FixedTimeEquals(hash, test);
    }
}
