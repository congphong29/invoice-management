using InvoiceApp.Application.Dtos;
using InvoiceApp.Domain.Expenses;
using InvoiceApp.Domain.Invoices;
using InvoiceApp.Application.Abstractions;

namespace InvoiceApp.Application.Services;

// Use-case abstractions. Controllers and other services depend on these
// interfaces only; concrete implementations are registered in
// AddApplication() (composition root) and injected via constructors.

public interface IAuthService
{
    Task<AuthResponse> RegisterAsync(RegisterRequest req, CancellationToken ct);
    Task<AuthResponse> LoginAsync(LoginRequest req, CancellationToken ct);
    Task<AuthResponse> RefreshAsync(RefreshRequest req, CancellationToken ct);
    Task LogoutAsync(LogoutRequest req, CancellationToken ct);
    Task<UserDto> MeAsync(int userId, CancellationToken ct);
    Task<List<SessionDto>> ListSessionsAsync(int userId, int? currentSessionId, CancellationToken ct);
    Task RevokeSessionAsync(int userId, int sessionId, CancellationToken ct);
}

/// <summary>Seeds the default expense categories for a newly registered user.</summary>
public interface IDefaultExpenseCategorySeeder
{
    Task SeedAsync(int userId, CancellationToken ct);
}

public interface IInvoiceTypeService
{
    Task<List<InvoiceTypeDto>> ListAsync(int userId, CancellationToken ct);
    Task<InvoiceTypeDto> GetAsync(int userId, int id, CancellationToken ct);
    Task<InvoiceTypeDto> CreateAsync(int userId, CreateInvoiceTypeRequest req, CancellationToken ct);
    Task<InvoiceTypeDto> UpdateAsync(int userId, int id, UpdateInvoiceTypeRequest req, CancellationToken ct);
    Task DeleteAsync(int userId, int id, CancellationToken ct);
}

public interface IInvoiceService
{
    Task<List<InvoiceDto>> ListByTypeAsync(int userId, int typeId, CancellationToken ct);
    Task<UploadResultDto> UploadAsync(int userId, int typeId, IReadOnlyList<UploadedFile> files, CancellationToken ct);
    Task<InvoiceDto> CreateManualAsync(int userId, int typeId, UpsertManualInvoiceRequest req, CancellationToken ct);
    Task<InvoiceDto> UpdateManualAsync(int userId, int typeId, int invoiceId, UpsertManualInvoiceRequest req, CancellationToken ct);
    Task<InvoiceDto> UpdateExtraFeeAsync(int userId, int typeId, int invoiceId, UpdateExtraFeeRequest req, CancellationToken ct);
    Task<InvoiceDto> ReparseAsync(int userId, int typeId, int invoiceId, CancellationToken ct);
    Task DeleteAsync(int userId, int typeId, int invoiceId, CancellationToken ct);
    Task<ExcelFile> ExportExcelAsync(int userId, int typeId, CancellationToken ct);
    Task<string> GetImageFullPathAsync(int userId, int invoiceId, CancellationToken ct);
}

public interface IExpenseCategoryService
{
    Task<List<ExpenseCategoryDto>> ListAsync(int userId, CancellationToken ct);
    Task<ExpenseCategoryDto> GetAsync(int userId, int id, CancellationToken ct);
    Task<ExpenseCategoryDto> CreateAsync(int userId, CreateExpenseCategoryRequest req, CancellationToken ct);
    Task<ExpenseCategoryDto> UpdateAsync(int userId, int id, UpdateExpenseCategoryRequest req, CancellationToken ct);
    Task DeleteAsync(int userId, int id, CancellationToken ct);
}

public interface IExpenseService
{
    Task<List<ExpenseDto>> ListAsync(int userId, string? month, int? categoryId, CancellationToken ct);
    Task<ExpenseDto> CreateManualAsync(int userId, UpsertExpenseRequest req, CancellationToken ct);
    Task<ExpenseDto> UpdateManualAsync(int userId, int id, UpsertExpenseRequest req, CancellationToken ct);
    Task DeleteAsync(int userId, int id, CancellationToken ct);
    Task<ExpenseUploadResultDto> UploadAsync(int userId, int categoryId, IReadOnlyList<UploadedFile> files, CancellationToken ct);
    Task<ExpenseDto> ReparseAsync(int userId, int id, CancellationToken ct);
    Task<ExcelFile> ExportExcelAsync(int userId, string? month, int? categoryId, CancellationToken ct);
    Task<string> GetImageFullPathAsync(int userId, int expenseId, CancellationToken ct);
}

/// <summary>Expense totals/reporting, split from IExpenseService (single responsibility).</summary>
public interface IExpenseSummaryService
{
    Task<ExpenseSummaryDto> SummaryAsync(int userId, string? month, CancellationToken ct);
}

public interface IInvoiceProcessingService
{
    Task<Invoice> ParseAndSaveAsync(Invoice invoice, CancellationToken ct = default);
}

public interface IExpenseProcessingService
{
    Task<Expense> ParseAndSaveAsync(Expense expense, CancellationToken ct = default);
}

/// <summary>Validates uploaded image file names (shared by invoice and expense uploads).</summary>
public interface IImageFileValidator
{
    bool IsSupported(string fileName);
    string SupportedExtensionsText { get; }
}
