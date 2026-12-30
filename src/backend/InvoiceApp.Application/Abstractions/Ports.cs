using InvoiceApp.Application.Common;
using InvoiceApp.Domain.Expenses;
using InvoiceApp.Domain.Identity;
using InvoiceApp.Domain.Invoices;

namespace InvoiceApp.Application.Abstractions;

// ---------- Parsing ports (OCR / AI vision providers plug in here) ----------

public record ParsedInvoice(
    string? Vendor,
    string? InvoiceNumber,
    DateOnly? InvoiceDate,
    decimal? SubTotal,
    decimal? TaxAmount,
    decimal? TotalAmount,
    string? Currency,
    string RawJson);

public record ParsedExpense(
    string? Merchant,
    DateOnly? Date,
    decimal? Amount,
    string? Description,
    string? PaymentMethod,
    string? Currency,
    string RawJson);

/// <summary>
/// A parse failure with a stable error code and an English message.
/// Callers persist both on the row so the failure is reported per image.
/// </summary>
public class ParseException(string code, string message, Exception? inner = null)
    : Exception(message, inner)
{
    public string Code { get; } = code;

    public ParseException(string message, Exception? inner = null)
        : this(ErrorCodes.ParseFailed, message, inner)
    {
    }
}

/// <summary>Parses one invoice image. Provider chosen by config "InvoiceParser:Provider" = "Mock" | "OpenAI".</summary>
public interface IInvoiceParser
{
    Task<ParsedInvoice> ParseAsync(string imageFullPath, string originalFileName, CancellationToken ct = default);
}

/// <summary>Parses one supermarket/restaurant receipt image into an expense. Shares the invoice parser config.</summary>
public interface IExpenseParser
{
    Task<ParsedExpense> ParseAsync(string imageFullPath, string originalFileName, CancellationToken ct = default);
}

// ---------- Cross-cutting ports ----------

/// <summary>Generates unique ids (file names, token ids). Injected so logic stays testable.</summary>
public interface IIdGenerator
{
    Guid NewGuid();
}

// ---------- Security ports ----------

public interface IPasswordHasher
{
    string Hash(string password);
    bool Verify(string password, string storedHash);
}

public record AuthTokens(string AccessToken, string RefreshToken, DateTime AccessTokenExpiresAt, int SessionId);

/// <summary>
/// Issues short-lived JWT access tokens plus a per-device refresh token
/// (rotated on every refresh). Many devices can stay signed in at once.
/// </summary>
public interface ITokenService
{
    /// <summary>Creates a new device session (register/login). Other devices are untouched.</summary>
    Task<AuthTokens> CreateSessionAsync(AppUser user, string? deviceName, CancellationToken ct);

    /// <summary>Exchanges a refresh token for new tokens; the old refresh token is rotated out.</summary>
    Task<(AppUser User, AuthTokens Tokens)?> RefreshAsync(string refreshToken, string? deviceName, CancellationToken ct);

    Task RevokeByTokenAsync(string refreshToken, CancellationToken ct);
}

// ---------- Storage / export ports ----------

/// <summary>One uploaded file, framework-agnostic (the API layer adapts IFormFile to this).</summary>
public record UploadedFile(string FileName, Stream Content);

public interface IImageStorage
{
    /// <summary>Saves an image under uploads/{userId}/{kind}/{ownerId}/ and returns the relative path.</summary>
    Task<string> SaveAsync(int userId, string kind, int ownerId, string originalFileName, Stream content, CancellationToken ct);

    /// <summary>Resolves a stored relative path to a full path, or null when it escapes the uploads root.</summary>
    string? ResolveFullPath(string relativePath);

    bool Exists(string relativePath);
    void Delete(string? relativePath);
}

public record ExcelFile(byte[] Content, string FileName);

public interface IExcelExporter
{
    ExcelFile ExportInvoices(InvoiceType type, IReadOnlyList<Invoice> invoices);
    ExcelFile ExportExpenses(IReadOnlyList<Expense> expenses, string? month);
}

// ---------- Repository ports ----------

public interface IUnitOfWork
{
    Task SaveChangesAsync(CancellationToken ct = default);
}

public interface IUserRepository
{
    Task<AppUser?> GetByIdAsync(int id, CancellationToken ct);
    Task<AppUser?> GetByNormalizedEmailAsync(string normalizedEmail, CancellationToken ct);
    Task<bool> ExistsByNormalizedEmailAsync(string normalizedEmail, CancellationToken ct);
    void Add(AppUser user);
}

public interface ISessionRepository
{
    Task<List<RefreshToken>> ListActiveAsync(int userId, CancellationToken ct);
    Task<RefreshToken?> GetOwnedAsync(int id, int userId, CancellationToken ct);
    Task<RefreshToken?> GetByTokenHashAsync(string tokenHash, bool includeUser, CancellationToken ct);
    void Add(RefreshToken session);
}

public interface IInvoiceTypeRepository
{
    Task<List<InvoiceType>> ListOwnedAsync(int userId, CancellationToken ct);
    Task<InvoiceType?> GetOwnedAsync(int id, int userId, bool includeInvoices, CancellationToken ct);
    Task<bool> ExistsOwnedAsync(int id, int userId, CancellationToken ct);
    Task<bool> NameExistsAsync(int userId, string name, int? excludeId, CancellationToken ct);
    void Add(InvoiceType type);
    void Remove(InvoiceType type);
}

public interface IInvoiceRepository
{
    Task<List<Invoice>> ListByTypeAsync(int userId, int typeId, bool newestFirst, CancellationToken ct);
    Task<Invoice?> GetOwnedAsync(int id, int typeId, int userId, CancellationToken ct);
    Task<Invoice?> GetOwnedByIdAsync(int id, int userId, CancellationToken ct);
    void Add(Invoice invoice);
    void Remove(Invoice invoice);
}

public interface IExpenseCategoryRepository
{
    Task<List<ExpenseCategory>> ListOwnedWithExpensesAsync(int userId, CancellationToken ct);
    Task<ExpenseCategory?> GetOwnedAsync(int id, int userId, bool includeExpenses, CancellationToken ct);
    Task<bool> ExistsOwnedAsync(int id, int userId, CancellationToken ct);
    Task<bool> NameExistsAsync(int userId, string name, int? excludeId, CancellationToken ct);
    void Add(ExpenseCategory category);
    void AddRange(IEnumerable<ExpenseCategory> categories);
    void Remove(ExpenseCategory category);
}

public interface IExpenseRepository
{
    Task<List<Expense>> ListOwnedAsync(int userId, DateOnly? from, DateOnly? to, int? categoryId, bool newestFirst, CancellationToken ct);
    Task<Expense?> GetOwnedAsync(int id, int userId, bool includeCategory, CancellationToken ct);
    Task LoadCategoryAsync(Expense expense, CancellationToken ct);
    void Add(Expense expense);
    void Remove(Expense expense);
}
