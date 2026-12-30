namespace InvoiceApp.Domain.Identity;

/// <summary>
/// A registered account. Only a PBKDF2 password hash is stored
/// (see the password hasher in the Infrastructure layer).
/// </summary>
public class AppUser
{
    public int Id { get; set; }
    public string Email { get; set; } = string.Empty;

    /// <summary>Trimmed, lower-cased email used for case-insensitive login and uniqueness checks.</summary>
    public string NormalizedEmail { get; set; } = string.Empty;

    public string? DisplayName { get; set; }
    public string PasswordHash { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public List<RefreshToken> RefreshTokens { get; set; } = new();

    public static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();
}

/// <summary>
/// One signed-in device session. Several devices signed in to the same
/// account are several rows with the same <see cref="UserId"/>; they never
/// kick each other out. Only the SHA-256 hash of the refresh token is stored.
/// </summary>
public class RefreshToken
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public AppUser? User { get; set; }
    public string TokenHash { get; set; } = string.Empty;
    public string? DeviceName { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime LastUsedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime? RevokedAt { get; set; }

    /// <summary>Time is passed in by the caller (injected clock), never read from the ambient system clock.</summary>
    public bool IsActiveAt(DateTime utcNow) => RevokedAt is null && ExpiresAt > utcNow;

    public void Revoke(DateTime utcNow) => RevokedAt ??= utcNow;
}
