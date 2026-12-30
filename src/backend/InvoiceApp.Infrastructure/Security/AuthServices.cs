using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using InvoiceApp.Application.Abstractions;
using InvoiceApp.Domain.Identity;
using InvoiceApp.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;

namespace InvoiceApp.Infrastructure.Security;

/// <summary>
/// PBKDF2-HMAC-SHA256 password hashing (210,000 iterations, random 16-byte salt).
/// Stored format: pbkdf2-sha256$iterations$saltBase64$hashBase64
/// </summary>
public class PasswordHasher : IPasswordHasher
{
    private const int Iterations = 210_000;
    private const int SaltBytes = 16;
    private const int HashBytes = 32;

    public string Hash(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltBytes);
        var hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, HashBytes);
        return $"pbkdf2-sha256${Iterations}${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}";
    }

    public bool Verify(string password, string storedHash)
    {
        var parts = storedHash.Split('$');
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

/// <summary>
/// Issues short-lived JWT access tokens plus a per-device refresh token
/// (rotated on every refresh). Several devices of one account work in parallel.
/// </summary>
public class TokenService(
    IConfiguration config,
    AppDbContext db,
    IHostEnvironment env,
    ILogger<TokenService> logger) : ITokenService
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
                logger.LogWarning(
                    "Jwt:Key is not configured with a strong value; using the default DEV key. " +
                    "Set the Jwt__Key environment variable (at least 32 characters) before deploying.");
                key = "dev-only-invoice-app-jwt-key-change-me-please-0123456789";
            }
            else
            {
                throw new InvalidOperationException(
                    "Jwt:Key (environment variable Jwt__Key) of at least 32 characters is required. " +
                    "Refusing to start in production with a weak or default key.");
            }
        }
        return new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key));
    }

    public static string HashRefreshToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();

    private static string NewRefreshToken() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(48))
            .Replace('+', '-').Replace('/', '_').TrimEnd('=');

    /// <summary>Creates a new device session (register/login). Other devices are untouched.</summary>
    public async Task<AuthTokens> CreateSessionAsync(AppUser user, string? deviceName, CancellationToken ct)
    {
        var refresh = NewRefreshToken();
        var session = new RefreshToken
        {
            UserId = user.Id,
            TokenHash = HashRefreshToken(refresh),
            DeviceName = string.IsNullOrWhiteSpace(deviceName) ? "Unnamed device" : deviceName.Trim(),
            ExpiresAt = DateTime.UtcNow.AddDays(RefreshTokenDays)
        };
        db.RefreshTokens.Add(session);
        await db.SaveChangesAsync(ct);
        return Issue(user, session, refresh);
    }

    /// <summary>Exchanges a refresh token for new tokens; the old refresh token is rotated out.</summary>
    public async Task<(AppUser User, AuthTokens Tokens)?> RefreshAsync(string refreshToken, string? deviceName, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(refreshToken)) return null;
        var hash = HashRefreshToken(refreshToken.Trim());
        var session = await db.RefreshTokens.Include(r => r.User)
            .FirstOrDefaultAsync(r => r.TokenHash == hash, ct);
        if (session?.User is null || !session.IsActive)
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
            session.Revoke();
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
