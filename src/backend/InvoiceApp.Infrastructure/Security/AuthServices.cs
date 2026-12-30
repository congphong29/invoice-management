using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using InvoiceApp.Application.Abstractions;
using InvoiceApp.Domain.Identity;
using InvoiceApp.Infrastructure.Options;
using Microsoft.Extensions.Options;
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
/// (rotated on every refresh). Several devices of one account work in
/// parallel. All dependencies (options, repositories, unit of work, clock,
/// id generator, signing key) are constructor-injected abstractions; this
/// service never touches DbContext or IConfiguration directly.
/// </summary>
public class TokenService(
    IOptions<JwtOptions> options,
    ISessionRepository sessions,
    IUnitOfWork unitOfWork,
    IJwtSigningKeyProvider signingKeys,
    TimeProvider clock,
    IIdGenerator idGenerator) : ITokenService
{
    private JwtOptions Jwt => options.Value;

    // Pure crypto helpers (no dependencies, no state): static by design.
    private static string HashRefreshToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();

    private static string NewRefreshToken() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(48))
            .Replace('+', '-').Replace('/', '_').TrimEnd('=');

    /// <summary>Creates a new device session (register/login). Other devices are untouched.</summary>
    public async Task<AuthTokens> CreateSessionAsync(AppUser user, string? deviceName, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var refresh = NewRefreshToken();
        var session = new RefreshToken
        {
            UserId = user.Id,
            TokenHash = HashRefreshToken(refresh),
            DeviceName = string.IsNullOrWhiteSpace(deviceName) ? "Unnamed device" : deviceName.Trim(),
            CreatedAt = now,
            LastUsedAt = now,
            ExpiresAt = now.AddDays(Jwt.RefreshTokenDays)
        };
        sessions.Add(session);
        await unitOfWork.SaveChangesAsync(ct);
        return Issue(user, session, refresh, now);
    }

    /// <summary>Exchanges a refresh token for new tokens; the old refresh token is rotated out.</summary>
    public async Task<(AppUser User, AuthTokens Tokens)?> RefreshAsync(string refreshToken, string? deviceName, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(refreshToken)) return null;
        var now = clock.GetUtcNow().UtcDateTime;
        var session = await sessions.GetByTokenHashAsync(
            HashRefreshToken(refreshToken.Trim()), includeUser: true, ct);
        if (session?.User is null || !session.IsActiveAt(now))
            return null;

        var next = NewRefreshToken();
        session.TokenHash = HashRefreshToken(next);
        session.LastUsedAt = now;
        session.ExpiresAt = now.AddDays(Jwt.RefreshTokenDays);
        if (!string.IsNullOrWhiteSpace(deviceName)) session.DeviceName = deviceName.Trim();
        await unitOfWork.SaveChangesAsync(ct);
        return (session.User, Issue(session.User, session, next, now));
    }

    public async Task RevokeByTokenAsync(string refreshToken, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(refreshToken)) return;
        var session = await sessions.GetByTokenHashAsync(
            HashRefreshToken(refreshToken.Trim()), includeUser: false, ct);
        if (session is not null && session.RevokedAt is null)
        {
            session.Revoke(clock.GetUtcNow().UtcDateTime);
            await unitOfWork.SaveChangesAsync(ct);
        }
    }

    private AuthTokens Issue(AppUser user, RefreshToken session, string refreshToken, DateTime nowUtc)
    {
        var expires = nowUtc.AddMinutes(Jwt.AccessTokenMinutes);
        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new Claim(ClaimTypes.Email, user.Email),
            new Claim("sid", session.Id.ToString()),
            new Claim(JwtRegisteredClaimNames.Jti, idGenerator.NewGuid().ToString("N"))
        };
        var jwt = new JwtSecurityToken(
            issuer: Jwt.Issuer,
            audience: Jwt.Audience,
            claims: claims,
            notBefore: nowUtc,
            expires: expires,
            signingCredentials: new SigningCredentials(signingKeys.GetSigningKey(), SecurityAlgorithms.HmacSha256));
        return new AuthTokens(new JwtSecurityTokenHandler().WriteToken(jwt), refreshToken, expires, session.Id);
    }
}
