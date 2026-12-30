using System.Net.Mail;
using InvoiceApp.Api.Data;
using InvoiceApp.Api.Dtos;
using InvoiceApp.Api.Models;
using InvoiceApp.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace InvoiceApp.Api.Controllers;

/// <summary>
/// Đăng ký / đăng nhập bằng email + mật khẩu. JWT access token ngắn hạn +
/// refresh token riêng từng thiết bị: nhiều thiết bị đăng nhập cùng 1 tài
/// khoản đồng thời, không đá session của nhau.
/// </summary>
[ApiController]
[Route("api/auth")]
public class AuthController(AppDbContext db, TokenService tokens) : ControllerBase
{
    private static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();

    private static bool IsValidEmail(string email)
    {
        try { return new MailAddress(email).Address == email; }
        catch { return false; }
    }

    [HttpPost("register")]
    [AllowAnonymous]
    public async Task<ActionResult<AuthResponse>> Register(RegisterRequest req, CancellationToken ct)
    {
        var email = req.Email?.Trim() ?? string.Empty;
        if (!IsValidEmail(email))
            return BadRequest(new { message = "Email không hợp lệ." });
        if (string.IsNullOrEmpty(req.Password) || req.Password.Length < 8)
            return BadRequest(new { message = "Mật khẩu phải có ít nhất 8 ký tự." });

        var normalized = NormalizeEmail(email);
        if (await db.Users.AnyAsync(u => u.NormalizedEmail == normalized, ct))
            return Conflict(new { message = "Email này đã có tài khoản. Hãy đăng nhập." });

        var user = new AppUser
        {
            Email = email,
            NormalizedEmail = normalized,
            DisplayName = string.IsNullOrWhiteSpace(req.DisplayName) ? null : req.DisplayName.Trim(),
            PasswordHash = PasswordHasherService.Hash(req.Password)
        };
        db.Users.Add(user);
        await db.SaveChangesAsync(ct);

        // Danh mục chi tiêu mặc định riêng cho user này
        UserSeedService.SeedForUser(db, user.Id);
        await db.SaveChangesAsync(ct);

        var issued = await tokens.CreateSessionAsync(user, req.DeviceName, ct);
        return Ok(new AuthResponse(issued.AccessToken, issued.RefreshToken, issued.AccessTokenExpiresAt, UserDto.From(user)));
    }

    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<ActionResult<AuthResponse>> Login(LoginRequest req, CancellationToken ct)
    {
        var normalized = NormalizeEmail(req.Email ?? string.Empty);
        var user = await db.Users.FirstOrDefaultAsync(u => u.NormalizedEmail == normalized, ct);
        // Thông báo chung chung, không tiết lộ email có tồn tại hay không
        if (user is null || !PasswordHasherService.Verify(req.Password ?? string.Empty, user.PasswordHash))
            return Unauthorized(new { message = "Email hoặc mật khẩu không đúng." });

        var issued = await tokens.CreateSessionAsync(user, req.DeviceName, ct);
        return Ok(new AuthResponse(issued.AccessToken, issued.RefreshToken, issued.AccessTokenExpiresAt, UserDto.From(user)));
    }

    [HttpPost("refresh")]
    [AllowAnonymous]
    public async Task<ActionResult<AuthResponse>> Refresh(RefreshRequest req, CancellationToken ct)
    {
        var result = await tokens.RefreshAsync(req.RefreshToken ?? string.Empty, req.DeviceName, ct);
        if (result is null)
            return Unauthorized(new { message = "Phiên đăng nhập đã hết hạn hoặc đã bị thu hồi. Hãy đăng nhập lại." });
        var (user, issued) = result.Value;
        return Ok(new AuthResponse(issued.AccessToken, issued.RefreshToken, issued.AccessTokenExpiresAt, UserDto.From(user)));
    }

    [HttpPost("logout")]
    [Authorize]
    public async Task<IActionResult> Logout(LogoutRequest req, CancellationToken ct)
    {
        await tokens.RevokeByTokenAsync(req.RefreshToken ?? string.Empty, ct);
        return NoContent();
    }

    [HttpGet("me")]
    [Authorize]
    public async Task<ActionResult<UserDto>> Me(CancellationToken ct)
    {
        var userId = User.GetUserId();
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct);
        return user is null
            ? Unauthorized(new { message = "Tài khoản không còn tồn tại." })
            : Ok(UserDto.From(user));
    }

    /// <summary>Các thiết bị/phiên đang đăng nhập của tài khoản hiện tại.</summary>
    [HttpGet("sessions")]
    [Authorize]
    public async Task<ActionResult<List<SessionDto>>> Sessions(CancellationToken ct)
    {
        var userId = User.GetUserId();
        var currentId = User.GetSessionId();
        var sessions = await db.RefreshTokens
            .Where(r => r.UserId == userId && r.RevokedAt == null && r.ExpiresAt > DateTime.UtcNow)
            .OrderByDescending(r => r.LastUsedAt)
            .Select(r => new SessionDto(r.Id, r.DeviceName, r.CreatedAt, r.LastUsedAt, r.ExpiresAt, r.Id == currentId))
            .ToListAsync(ct);
        return Ok(sessions);
    }

    /// <summary>Thu hồi 1 phiên/thiết bị (thiết bị đó phải đăng nhập lại).</summary>
    [HttpDelete("sessions/{id:int}")]
    [Authorize]
    public async Task<IActionResult> RevokeSession(int id, CancellationToken ct)
    {
        var userId = User.GetUserId();
        var session = await db.RefreshTokens
            .FirstOrDefaultAsync(r => r.Id == id && r.UserId == userId, ct);
        if (session is null)
            return NotFound(new { message = "Không tìm thấy phiên đăng nhập này." });
        session.RevokedAt ??= DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return NoContent();
    }
}
