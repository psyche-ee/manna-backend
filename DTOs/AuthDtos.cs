namespace manna_backend.DTOs;

public record RegisterRequest(string Email, string Password, string FullName);
public record LoginRequest(string Email, string Password);
public record AuthResponse(string Token, Guid UserId, string Email, string FullName);
public record AuthUserResponse(Guid UserId, string Email, string FullName);
public record AuthProvidersResponse(bool Google);
