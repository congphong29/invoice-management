using InvoiceApp.Application.Dtos;
using InvoiceApp.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace InvoiceApp.Api.Controllers;

/// <summary>
/// Registration / login with email + password. Short-lived JWT access token
/// plus a per-device refresh token: several devices can stay signed in to
/// one account at the same time without kicking each other out.
/// </summary>
[ApiController]
[Route("api/auth")]
public class AuthController(IAuthService auth) : ControllerBase
{
    [HttpPost("register")]
    [AllowAnonymous]
    public async Task<ActionResult<AuthResponse>> Register(RegisterRequest req, CancellationToken ct) =>
        Ok(await auth.RegisterAsync(req, ct));

    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<ActionResult<AuthResponse>> Login(LoginRequest req, CancellationToken ct) =>
        Ok(await auth.LoginAsync(req, ct));

    [HttpPost("refresh")]
    [AllowAnonymous]
    public async Task<ActionResult<AuthResponse>> Refresh(RefreshRequest req, CancellationToken ct) =>
        Ok(await auth.RefreshAsync(req, ct));

    [HttpPost("logout")]
    [Authorize]
    public async Task<IActionResult> Logout(LogoutRequest req, CancellationToken ct)
    {
        await auth.LogoutAsync(req, ct);
        return NoContent();
    }

    [HttpGet("me")]
    [Authorize]
    public async Task<ActionResult<UserDto>> Me(CancellationToken ct) =>
        Ok(await auth.MeAsync(User.GetUserId(), ct));

    /// <summary>Devices/sessions currently signed in to the account.</summary>
    [HttpGet("sessions")]
    [Authorize]
    public async Task<ActionResult<List<SessionDto>>> Sessions(CancellationToken ct) =>
        Ok(await auth.ListSessionsAsync(User.GetUserId(), User.GetSessionId(), ct));

    /// <summary>Revokes one device session (that device must sign in again).</summary>
    [HttpDelete("sessions/{id:int}")]
    [Authorize]
    public async Task<IActionResult> RevokeSession(int id, CancellationToken ct)
    {
        await auth.RevokeSessionAsync(User.GetUserId(), id, ct);
        return NoContent();
    }
}
