using System.Net.Mail;
using InvoiceApp.Application.Abstractions;
using InvoiceApp.Application.Common;
using InvoiceApp.Application.Dtos;
using InvoiceApp.Domain.Expenses;
using InvoiceApp.Domain.Identity;

namespace InvoiceApp.Application.Services;

/// <summary>
/// Registration / login with email + password. Each device gets its own
/// session, so several devices can stay signed in to one account at once.
/// </summary>
public class AuthService(
    IUserRepository users,
    ISessionRepository sessions,
    IExpenseCategoryRepository categories,
    ITokenService tokens,
    IPasswordHasher passwordHasher,
    IUnitOfWork unitOfWork)
{
    // Default expense categories seeded per user at registration.
    // These are user-facing data, so the names stay Vietnamese.
    private static readonly (string Name, string Icon)[] DefaultExpenseCategories =
    [
        ("Ăn uống", "🍜"), ("Mua sắm", "🛍️"), ("Đồ gia dụng", "🏠"),
        ("Đi lại", "🚗"), ("Hóa đơn dịch vụ", "💡"), ("Khác", "🧾")
    ];

    public async Task<AuthResponse> RegisterAsync(RegisterRequest req, CancellationToken ct)
    {
        var email = req.Email?.Trim() ?? string.Empty;
        if (!IsValidEmail(email))
            throw AppException.BadRequest(ErrorCodes.InvalidEmail, "The email address is not valid.");
        if (string.IsNullOrEmpty(req.Password) || req.Password.Length < 8)
            throw AppException.BadRequest(ErrorCodes.PasswordTooShort, "The password must be at least 8 characters long.");

        var normalized = AppUser.NormalizeEmail(email);
        if (await users.ExistsByNormalizedEmailAsync(normalized, ct))
            throw AppException.Conflict(ErrorCodes.EmailAlreadyRegistered, "An account with this email already exists. Please sign in.");

        var user = new AppUser
        {
            Email = email,
            NormalizedEmail = normalized,
            DisplayName = string.IsNullOrWhiteSpace(req.DisplayName) ? null : req.DisplayName.Trim(),
            PasswordHash = passwordHasher.Hash(req.Password)
        };
        users.Add(user);
        await unitOfWork.SaveChangesAsync(ct);

        categories.AddRange(DefaultExpenseCategories.Select(s => new ExpenseCategory
        {
            UserId = user.Id,
            Name = s.Name,
            Icon = s.Icon,
            IsSeeded = true
        }));
        await unitOfWork.SaveChangesAsync(ct);

        var issued = await tokens.CreateSessionAsync(user, req.DeviceName, ct);
        return ToResponse(issued, user);
    }

    public async Task<AuthResponse> LoginAsync(LoginRequest req, CancellationToken ct)
    {
        var normalized = AppUser.NormalizeEmail(req.Email ?? string.Empty);
        var user = await users.GetByNormalizedEmailAsync(normalized, ct);
        // Generic message: never reveal whether the email exists.
        if (user is null || !passwordHasher.Verify(req.Password ?? string.Empty, user.PasswordHash))
            throw AppException.Unauthorized(ErrorCodes.InvalidCredentials, "The email or password is incorrect.");

        var issued = await tokens.CreateSessionAsync(user, req.DeviceName, ct);
        return ToResponse(issued, user);
    }

    public async Task<AuthResponse> RefreshAsync(RefreshRequest req, CancellationToken ct)
    {
        var result = await tokens.RefreshAsync(req.RefreshToken ?? string.Empty, req.DeviceName, ct)
            ?? throw AppException.Unauthorized(ErrorCodes.SessionExpired, "The session has expired or was revoked. Please sign in again.");
        return ToResponse(result.Tokens, result.User);
    }

    public Task LogoutAsync(LogoutRequest req, CancellationToken ct) =>
        tokens.RevokeByTokenAsync(req.RefreshToken ?? string.Empty, ct);

    public async Task<UserDto> MeAsync(int userId, CancellationToken ct)
    {
        var user = await users.GetByIdAsync(userId, ct)
            ?? throw AppException.Unauthorized(ErrorCodes.AccountNotFound, "The account no longer exists.");
        return UserDto.From(user);
    }

    /// <summary>Devices/sessions currently signed in to the account.</summary>
    public async Task<List<SessionDto>> ListSessionsAsync(int userId, int? currentSessionId, CancellationToken ct)
    {
        var active = await sessions.ListActiveAsync(userId, ct);
        return active
            .Select(r => new SessionDto(r.Id, r.DeviceName, r.CreatedAt, r.LastUsedAt, r.ExpiresAt, r.Id == currentSessionId))
            .ToList();
    }

    /// <summary>Revokes one device session (that device must sign in again).</summary>
    public async Task RevokeSessionAsync(int userId, int sessionId, CancellationToken ct)
    {
        var session = await sessions.GetOwnedAsync(sessionId, userId, ct)
            ?? throw AppException.NotFound(ErrorCodes.SessionNotFound, "The session was not found.");
        session.Revoke();
        await unitOfWork.SaveChangesAsync(ct);
    }

    private static AuthResponse ToResponse(AuthTokens issued, AppUser user) =>
        new(issued.AccessToken, issued.RefreshToken, issued.AccessTokenExpiresAt, UserDto.From(user));

    private static bool IsValidEmail(string email)
    {
        try { return new MailAddress(email).Address == email; }
        catch { return false; }
    }
}
