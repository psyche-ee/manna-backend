namespace manna_backend.DTOs;

public record RegisterRequest(string Email, string Password, string FullName, string? ReturnUrl = null);
public record LoginRequest(string Email, string Password);
public record ActivateAccountRequest(string Token);
public record ResendActivationRequest(string Email, string? ReturnUrl = null);
public record RegisterResponse(string Email, bool EmailSent, string Message);
public record MessageResponse(string Message);
public record AuthResponse(string Token, Guid UserId, string Email, string FullName);
public record AuthUserResponse(Guid UserId, string Email, string FullName);
public record AuthProvidersResponse(bool Google);
