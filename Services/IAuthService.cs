using manna_backend.DTOs;

namespace manna_backend.Services;

public interface IAuthService
{
    Task<AuthResponse?> LoginAsync(LoginRequest request);
    Task<AuthResponse?> RegisterAsync(RegisterRequest request);
    Task<AuthResponse?> LoginWithGoogleAsync(string email, string? fullName);
}
