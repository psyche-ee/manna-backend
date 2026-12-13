using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using manna_backend.DTOs;
using manna_backend.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace manna_backend.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AuthController : ControllerBase
{
    private readonly IAuthService _authService;
    private readonly GoogleAuthSettings _google;
    private readonly string _frontendBaseUrl;
    private readonly ILogger<AuthController> _logger;

    public AuthController(
        IAuthService authService,
        IOptions<GoogleAuthSettings> google,
        IConfiguration configuration,
        ILogger<AuthController> logger)
    {
        _authService = authService;
        _google = google.Value;
        _frontendBaseUrl = (configuration["App:FrontendBaseUrl"] ?? "http://localhost:5173").TrimEnd('/');
        _logger = logger;
    }

    [AllowAnonymous]
    [HttpPost("register")]
    public async Task<ActionResult<RegisterResponse>> Register([FromBody] RegisterRequest request)
    {
        if (request is null)
            return BadRequest("Email, password, and full name are required.");

        var result = await _authService.RegisterAsync(request);
        if (result == null) return Conflict("Email already registered.");
        return Ok(result);
    }

    [AllowAnonymous]
    [HttpPost("login")]
    public async Task<ActionResult<AuthResponse>> Login([FromBody] LoginRequest request)
    {
        if (request is null) return Unauthorized("Invalid credentials.");

        var result = await _authService.LoginAsync(request);

        if (result.Outcome == LoginOutcome.AccountNotActivated)
        {
            return StatusCode(
                StatusCodes.Status403Forbidden,
                new
                {
                    message = "Activate your email address before signing in. Check your inbox or resend the activation email."
                });
        }

        if (result.Outcome != LoginOutcome.Success || result.Session is null)
            return Unauthorized("Invalid credentials.");

        return Ok(result.Session);
    }

    /// <summary>
    /// Consumes a single-use activation token from the registration email and signs the user in.
    /// </summary>
    [AllowAnonymous]
    [HttpPost("activate")]
    public async Task<ActionResult<AuthResponse>> Activate([FromBody] ActivateAccountRequest request)
    {
        if (request is null || string.IsNullOrWhiteSpace(request.Token))
            return BadRequest(new { message = "Activation token is required." });

        var result = await _authService.ActivateAsync(request.Token);
        if (result is null)
        {
            return BadRequest(new
            {
                message = "This activation link is invalid or has expired. Request a new activation email from the sign-in page."
            });
        }

        return Ok(result);
    }

    /// <summary>
    /// Replaces an inactive account's activation token and sends a new email. The response is
    /// intentionally generic so it cannot be used to discover registered addresses.
    /// </summary>
    [AllowAnonymous]
    [HttpPost("resend-activation")]
    public async Task<ActionResult<MessageResponse>> ResendActivation([FromBody] ResendActivationRequest request)
    {
        if (request is null || string.IsNullOrWhiteSpace(request.Email))
            return BadRequest(new { message = "Email address is required." });

        await _authService.ResendActivationAsync(request.Email, request.ReturnUrl);

        return Ok(new MessageResponse(
            "If that email belongs to an inactive account, a new activation email is on its way."));
    }

    [AllowAnonymous]
    [HttpGet("providers")]
    public ActionResult<AuthProvidersResponse> Providers()
    {
        return Ok(new AuthProvidersResponse(_google.IsConfigured));
    }

    /// <summary>
    /// Sends a single-use password reset link to the account's email address. The response is
    /// intentionally generic so it cannot be used to discover registered addresses.
    /// </summary>
    [AllowAnonymous]
    [HttpPost("forgot-password")]
    public async Task<ActionResult<MessageResponse>> ForgotPassword([FromBody] ForgotPasswordRequest request)
    {
        if (request is null || string.IsNullOrWhiteSpace(request.Email))
            return BadRequest(new { message = "Email address is required." });

        await _authService.RequestPasswordResetAsync(request.Email);

        return Ok(new MessageResponse(
            "If that email belongs to an account, a password reset email is on its way."));
    }

    /// <summary>
    /// Consumes the single-use token from the reset email and replaces the account password.
    /// </summary>
    [AllowAnonymous]
    [HttpPost("reset-password")]
    public async Task<ActionResult<MessageResponse>> ResetPassword([FromBody] ResetPasswordRequest request)
    {
        if (request is null || string.IsNullOrWhiteSpace(request.Token))
            return BadRequest(new { message = "Password reset token is required." });

        var result = await _authService.ResetPasswordAsync(request.Token, request.NewPassword);
        if (result.Outcome != PasswordResetOutcome.Success)
        {
            return BadRequest(new
            {
                message = "This password reset link is invalid or has expired. Request a new reset email."
            });
        }

        return Ok(new MessageResponse("Your password has been reset. Sign in with your new password."));
    }

    /// <summary>
    /// Changes the signed-in user's password. Accounts created through Google have no password yet,
    /// so they can set one by leaving the current password empty.
    /// </summary>
    [Authorize]
    [HttpPost("change-password")]
    public async Task<ActionResult<PasswordChangeResponse>> ChangePassword([FromBody] ChangePasswordRequest request)
    {
        if (request is null)
            return BadRequest(new { message = "Current and new password are required." });

        var subject = User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? User.FindFirstValue(JwtRegisteredClaimNames.Sub);
        if (!Guid.TryParse(subject, out var userId))
            return Unauthorized();

        var result = await _authService.ChangePasswordAsync(userId, request.CurrentPassword, request.NewPassword);

        switch (result.Outcome)
        {
            case PasswordChangeOutcome.IncorrectPassword:
                return BadRequest(new { message = "Current password is incorrect." });
            case PasswordChangeOutcome.PasswordUnchanged:
                return BadRequest(new { message = "Choose a password different from your current one." });
            case PasswordChangeOutcome.UserNotFound:
                return NotFound();
        }

        return Ok(new PasswordChangeResponse(
            "Your password has been updated.",
            result.Email?.Sent ?? false,
            result.Email?.Message ?? string.Empty));
    }

    /// <summary>
    /// Starts the Google authorization-code flow. The browser is redirected to Google and back to
    /// <see cref="GoogleComplete"/>, which issues the application's own JWT.
    /// </summary>
    [AllowAnonymous]
    [HttpGet("google/login")]
    public IActionResult GoogleLogin([FromQuery] string? returnUrl = null)
    {
        if (!_google.IsConfigured)
            return Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: "Google sign-in is not configured.");

        var properties = new AuthenticationProperties
        {
            RedirectUri = GoogleAuthSettings.CompletePath
        };
        properties.Items["returnUrl"] = AuthRedirects.NormalizeReturnUrl(returnUrl);

        return Challenge(properties, GoogleDefaults.AuthenticationScheme);
    }

    [AllowAnonymous]
    [HttpGet("google/complete")]
    public async Task<IActionResult> GoogleComplete()
    {
        if (!_google.IsConfigured)
            return RedirectToFrontend("error=Google%20sign-in%20is%20not%20configured.");

        var external = await HttpContext.AuthenticateAsync(GoogleAuthSettings.ExternalCookieScheme);
        if (!external.Succeeded || external.Principal is null)
        {
            _logger.LogWarning("Google sign-in failed before an external identity was established.");
            return RedirectToFrontend("error=Google%20sign-in%20could%20not%20be%20completed.");
        }

        try
        {
            var email = external.Principal.FindFirstValue(ClaimTypes.Email);
            var emailVerified = external.Principal.FindFirstValue("email_verified");

            if (string.IsNullOrWhiteSpace(email) ||
                !string.Equals(emailVerified, "true", StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogWarning("Google sign-in was rejected because the email address was missing or unverified.");
                return RedirectToFrontend("error=Google%20did%20not%20provide%20a%20verified%20email%20address.");
            }

            var auth = await _authService.LoginWithGoogleAsync(
                email,
                external.Principal.FindFirstValue(ClaimTypes.Name));

            if (auth is null)
                return RedirectToFrontend("error=Google%20sign-in%20could%20not%20be%20completed.");

            var returnUrl = AuthRedirects.NormalizeReturnUrl(GetReturnUrl(external.Properties));
            var fragment = $"token={Uri.EscapeDataString(auth.Token)}&returnUrl={Uri.EscapeDataString(returnUrl)}";

            return RedirectToFrontend(fragment);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Google sign-in failed while creating the application session.");
            return RedirectToFrontend("error=Google%20sign-in%20could%20not%20be%20completed.");
        }
        finally
        {
            await HttpContext.SignOutAsync(GoogleAuthSettings.ExternalCookieScheme);
        }
    }

    [Authorize]
    [HttpGet("me")]
    public ActionResult<AuthUserResponse> Me()
    {
        var subject = User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? User.FindFirstValue(JwtRegisteredClaimNames.Sub);

        if (!Guid.TryParse(subject, out var userId))
            return Unauthorized();

        var email = User.FindFirstValue(ClaimTypes.Email)
            ?? User.FindFirstValue(JwtRegisteredClaimNames.Email)
            ?? string.Empty;
        var fullName = User.FindFirstValue("fullName") ?? email;
        var hasPassword = !bool.TryParse(User.FindFirstValue("hasPassword"), out var parsed) || parsed;

        return Ok(new AuthUserResponse(userId, email, fullName, hasPassword));
    }

    private RedirectResult RedirectToFrontend(string fragment)
    {
        return Redirect($"{_frontendBaseUrl}/auth/callback#{fragment}");
    }

    private static string? GetReturnUrl(AuthenticationProperties? properties)
    {
        return properties is not null && properties.Items.TryGetValue("returnUrl", out var returnUrl)
            ? returnUrl
            : null;
    }
}
