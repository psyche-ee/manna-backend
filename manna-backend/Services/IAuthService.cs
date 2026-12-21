using manna_backend.DTOs;

namespace manna_backend.Services;

public enum LoginOutcome
{
    Success,
    InvalidCredentials,
    AccountNotActivated
}

public record LoginResult(LoginOutcome Outcome, AuthResponse? Session);

public enum PasswordChangeOutcome
{
    Success,
    UserNotFound,
    IncorrectPassword,
    PasswordUnchanged
}

public record PasswordChangeResult(PasswordChangeOutcome Outcome, EmailDeliveryResult? Email = null);

public enum PasswordResetOutcome
{
    Success,
    InvalidToken
}

public record PasswordResetResult(PasswordResetOutcome Outcome, EmailDeliveryResult? Email = null);

public interface IAuthService
{
    Task<LoginResult> LoginAsync(LoginRequest request);
    Task<RegisterResponse?> RegisterAsync(RegisterRequest request);
    Task<AuthResponse?> ActivateAsync(string token);
    Task<EmailDeliveryResult> ResendActivationAsync(string email, string? returnUrl);
    Task<AuthResponse?> LoginWithGoogleAsync(string email, string? fullName);
    Task<PasswordChangeResult> ChangePasswordAsync(Guid userId, string? currentPassword, string newPassword);
    Task<EmailDeliveryResult> RequestPasswordResetAsync(string email);
    Task<PasswordResetResult> ResetPasswordAsync(string token, string newPassword);
}
