namespace InvoiceApp.Api.Models;

/// <summary>Tài khoản người dùng. Mật khẩu chỉ lưu dạng hash PBKDF2 (xem PasswordHasherService).</summary>
public class AppUser
{
    public int Id { get; set; }
    public string Email { get; set; } = string.Empty;
    /// <summary>Email đã chuẩn hóa (trim + lower-case) để đăng nhập/kiểm tra trùng không phân biệt hoa thường.</summary>
    public string NormalizedEmail { get; set; } = string.Empty;
    public string? DisplayName { get; set; }
    public string PasswordHash { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public List<RefreshToken> RefreshTokens { get; set; } = new();
}

/// <summary>
/// Một phiên đăng nhập của một thiết bị. Nhiều thiết bị đăng nhập cùng tài khoản
/// = nhiều dòng RefreshToken cùng UserId, không đá nhau. Chỉ lưu SHA-256 hash
/// của refresh token, không lưu token gốc.
/// </summary>
public class RefreshToken
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public AppUser? User { get; set; }
    public string TokenHash { get; set; } = string.Empty;
    public string? DeviceName { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime LastUsedAt { get; set; } = DateTime.UtcNow;
    public DateTime ExpiresAt { get; set; }
    public DateTime? RevokedAt { get; set; }
}
