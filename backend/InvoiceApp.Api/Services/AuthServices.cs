using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using InvoiceApp.Api.Data;
using InvoiceApp.Api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;

namespace InvoiceApp.Api.Services;

/// <summary>
/// Hash mật khẩu bằng PBKDF2-HMAC-SHA256 (210.000 vòng, salt ngẫu nhiên 16 byte).
/// Định dạng lưu: pbkdf2-sha256$iterations$saltBase64$hashBase64
/// </summary>
public static class PasswordHasherService
{
    private const int Iterations = 210_000;
    private const int SaltBytes = 16;
    private const int HashBytes = 32;

    public static string Hash(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltBytes);
        var hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, HashBytes);
        return $"pbkdf2-sha256${Iterations}${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}";
    }

    public static bool Verify(string password, string stored)
    {
        var parts = stored.Split('$');
        if (parts.Length != 4 || parts[0] != "pbkdf2-sha256") return false;
        if (!int.TryParse(parts[1], out var iterations) || iterations <= 0) return false;
        byte[] salt, expected;
        try
        {
            salt = Convert.FromBase64String(parts[2]);
            expected = Convert.FromBase64String(parts[3]);
        }
        catch (FormatException) { return false; }
        var actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, expected.Length);
        return CryptographicOperations.FixedTimeEquals(actual, expected);
    }
}

public record AuthTokens(string AccessToken, string RefreshToken, DateTime AccessTokenExpiresAt, int SessionId);

/// <summary>
/// Cấp JWT access token (ngắn hạn) + refresh token riêng cho từng thiết bị (dài hạn,
/// xoay vòng mỗi lần refresh). Nhiều thiết bị cùng tài khoản hoạt động song song.
/// </summary>
public class TokenService(IConfiguration config, AppDbContext db, IHostEnvironment env, ILogger<TokenService> logger)
{
    public int AccessTokenMinutes => config.GetValue("Jwt:AccessTokenMinutes", 30);
    public int RefreshTokenDays => config.GetValue("Jwt:RefreshTokenDays", 30);

    private string Issuer => config["Jwt:Issuer"] ?? "InvoiceApp.Api";
    private string Audience => config["Jwt:Audience"] ?? "InvoiceApp.Web";

    public SymmetricSecurityKey SigningKey() => ResolveSigningKey(config, env, logger);

    public static SymmetricSecurityKey ResolveSigningKey(
        IConfiguration config, IHostEnvironment env, ILogger logger)
    {
        var key = config["Jwt:Key"] ?? Environment.GetEnvironmentVariable("JWT_KEY");
        if (string.IsNullOrWhiteSpace(key) || Encoding.UTF8.GetByteCount(key) < 32)
        {
            if (env.IsDevelopment())
            {
                logger.LogWarning("Jwt:Key chưa cấu hình đủ mạnh — đang dùng key DEV mặc định. " +
                    "Đặt biến môi trường Jwt__Key (tối thiểu 32 ký tự) trước khi deploy.");
                key = "dev-only-invoice-app-jwt-key-change-me-please-0123456789";
            }
            else
            {
                throw new InvalidOperationException(
                    "Thiếu Jwt:Key (biến môi trường Jwt__Key) tối thiểu 32 ký tự. Không khởi động ở production với key yếu/mặc định.");
            }
        }
        return new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key));
    }

    public static string HashRefreshToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();

    private static string NewRefreshToken() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(48))
            .Replace('+', '-').Replace('/', '_').TrimEnd('=');

    /// <summary>Tạo phiên mới cho một thiết bị (đăng ký/đăng nhập). Không thu hồi phiên của thiết bị khác.</summary>
    public async Task<AuthTokens> CreateSessionAsync(AppUser user, string? deviceName, CancellationToken ct)
    {
        var refresh = NewRefreshToken();
        var session = new RefreshToken
        {
            UserId = user.Id,
            TokenHash = HashRefreshToken(refresh),
            DeviceName = string.IsNullOrWhiteSpace(deviceName) ? "Thiết bị không tên" : deviceName.Trim(),
            ExpiresAt = DateTime.UtcNow.AddDays(RefreshTokenDays)
        };
        db.RefreshTokens.Add(session);
        await db.SaveChangesAsync(ct);
        return Issue(user, session, refresh);
    }

    /// <summary>Đổi refresh token lấy access token mới; refresh token cũ bị xoay (thu hồi) ngay.</summary>
    public async Task<(AppUser User, AuthTokens Tokens)?> RefreshAsync(string refreshToken, string? deviceName, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(refreshToken)) return null;
        var hash = HashRefreshToken(refreshToken.Trim());
        var session = await db.RefreshTokens.Include(r => r.User)
            .FirstOrDefaultAsync(r => r.TokenHash == hash, ct);
        if (session?.User is null || session.RevokedAt is not null || session.ExpiresAt <= DateTime.UtcNow)
            return null;

        var next = NewRefreshToken();
        session.TokenHash = HashRefreshToken(next);
        session.LastUsedAt = DateTime.UtcNow;
        session.ExpiresAt = DateTime.UtcNow.AddDays(RefreshTokenDays);
        if (!string.IsNullOrWhiteSpace(deviceName)) session.DeviceName = deviceName.Trim();
        await db.SaveChangesAsync(ct);
        return (session.User, Issue(session.User, session, next));
    }

    public async Task RevokeByTokenAsync(string refreshToken, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(refreshToken)) return;
        var hash = HashRefreshToken(refreshToken.Trim());
        var session = await db.RefreshTokens.FirstOrDefaultAsync(r => r.TokenHash == hash, ct);
        if (session is not null && session.RevokedAt is null)
        {
            session.RevokedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
        }
    }

    private AuthTokens Issue(AppUser user, RefreshToken session, string refreshToken)
    {
        var expires = DateTime.UtcNow.AddMinutes(AccessTokenMinutes);
        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new Claim(ClaimTypes.Email, user.Email),
            new Claim("sid", session.Id.ToString()),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N"))
        };
        var jwt = new JwtSecurityToken(
            issuer: Issuer,
            audience: Audience,
            claims: claims,
            notBefore: DateTime.UtcNow,
            expires: expires,
            signingCredentials: new SigningCredentials(SigningKey(), SecurityAlgorithms.HmacSha256));
        return new AuthTokens(new JwtSecurityTokenHandler().WriteToken(jwt), refreshToken, expires, session.Id);
    }
}

public static class CurrentUserExtensions
{
    /// <summary>Id user hiện tại từ JWT. Chỉ gọi trong endpoint [Authorize].</summary>
    public static int GetUserId(this ClaimsPrincipal user)
    {
        var value = user.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? user.FindFirstValue(JwtRegisteredClaimNames.Sub);
        return int.TryParse(value, out var id)
            ? id
            : throw new InvalidOperationException("JWT không chứa user id hợp lệ.");
    }

    public static int? GetSessionId(this ClaimsPrincipal user) =>
        int.TryParse(user.FindFirstValue("sid"), out var id) ? id : null;
}
