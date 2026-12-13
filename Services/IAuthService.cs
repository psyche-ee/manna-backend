using manna_backend.DTOs;

namespace manna_backend.Services;

public enum LoginOutcome
{
    Success,
    InvalidCredentials,
    AccountNotActivated
}

public record LoginResult(LoginOutcome Outcome, AuthResponse? Session);

public interface IAuthService
{
    Task<LoginResult> LoginAsync(LoginRequest request);
    Task<RegisterResponse?> RegisterAsync(RegisterRequest request);
    Task<AuthResponse?> ActivateAsync(string token);
    Task<EmailDeliveryResult> ResendActivationAsync(string email, string? returnUrl);
    Task<AuthResponse?> LoginWithGoogleAsync(string email, string? fullName);
}
