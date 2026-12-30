using InvoiceApp.Domain.Expenses;
using InvoiceApp.Domain.Identity;
using InvoiceApp.Domain.Invoices;

namespace InvoiceApp.Application.Dtos;

// ---------- Auth ----------

public record RegisterRequest(string Email, string Password, string? DisplayName, string? DeviceName);
public record LoginRequest(string Email, string Password, string? DeviceName);
public record RefreshRequest(string RefreshToken, string? DeviceName);
public record LogoutRequest(string RefreshToken);

public record UserDto(int Id, string Email, string? DisplayName, DateTime CreatedAt)
{
    public static UserDto From(AppUser u) => new(u.Id, u.Email, u.DisplayName, u.CreatedAt);
}

public record AuthResponse(string AccessToken, string RefreshToken, DateTime AccessTokenExpiresAt, UserDto User);
public record SessionDto(int Id, string? DeviceName, DateTime CreatedAt, DateTime LastUsedAt, DateTime ExpiresAt, bool IsCurrent);

// ---------- Invoices ----------

public record InvoiceTypeDto(int Id, string Name, string? Description, int InvoiceCount, DateTime CreatedAt);
public record CreateInvoiceTypeRequest(string Name, string? Description);
public record UpdateInvoiceTypeRequest(string Name, string? Description);

public record InvoiceDto(
    int Id,
    int InvoiceTypeId,
    string? OriginalFileName,
    string? ImageUrl,
    string Source,
    bool CanEdit,
    string Status,
    string? ErrorCode,
    string? ErrorMessage,
    string? Vendor,
    string? InvoiceNumber,
    DateOnly? InvoiceDate,
    decimal? SubTotal,
    decimal? TaxAmount,
    decimal? TotalAmount,
    decimal? ExtraFee,
    string? ExtraFeeNote,
    decimal? GrandTotal,
    string? Currency,
    DateTime CreatedAt,
    DateTime? ParsedAt)
{
    public static InvoiceDto From(Invoice i) => new(
        i.Id,
        i.InvoiceTypeId,
        i.OriginalFileName,
        // Images are only served through the authenticated, owner-checked endpoint.
        string.IsNullOrEmpty(i.ImagePath) ? null : $"/api/invoices/{i.Id}/image",
        i.Source.ToString().ToLowerInvariant(),
        i.CanEditDirectly,
        i.Status.ToString().ToLowerInvariant(),
        i.ErrorCode,
        i.ErrorMessage,
        i.Vendor,
        i.InvoiceNumber,
        i.InvoiceDate,
        i.SubTotal,
        i.TaxAmount,
        i.TotalAmount,
        i.ExtraFee,
        i.ExtraFeeNote,
        i.GrandTotal,
        i.Currency,
        i.CreatedAt,
        i.ParsedAt);
}

public record UploadResultDto(List<InvoiceDto> Invoices, int ParsedCount, int ErrorCount);

/// <summary>Manual invoice input / direct edit. Image-parsed rows are rejected by the API.</summary>
public record UpsertManualInvoiceRequest(
    string? Vendor,
    string? InvoiceNumber,
    DateOnly? InvoiceDate,
    decimal? SubTotal,
    decimal? TaxAmount,
    decimal? TotalAmount,
    decimal? ExtraFee,
    string? ExtraFeeNote,
    string? Currency);

/// <summary>Updates only the manually entered extra fee; allowed on every invoice.</summary>
public record UpdateExtraFeeRequest(decimal? ExtraFee, string? ExtraFeeNote);

// ---------- Expenses ----------

public record ExpenseCategoryDto(int Id, string Name, string? Icon, string? Description, bool IsSeeded, int ExpenseCount, decimal TotalAmount, DateTime CreatedAt);
public record CreateExpenseCategoryRequest(string Name, string? Icon, string? Description);
public record UpdateExpenseCategoryRequest(string Name, string? Icon, string? Description);

public record ExpenseDto(
    int Id,
    int CategoryId,
    string? CategoryName,
    DateOnly Date,
    string Description,
    decimal Amount,
    string? Merchant,
    string? PaymentMethod,
    string? Note,
    string Currency,
    string Source,
    string Status,
    string? ErrorCode,
    string? ErrorMessage,
    string? OriginalFileName,
    string? ImageUrl,
    bool CanEdit,
    DateTime CreatedAt,
    DateTime? ParsedAt)
{
    public static ExpenseDto From(Expense e) => new(
        e.Id,
        e.CategoryId,
        e.Category?.Name,
        e.Date,
        e.Description,
        e.Amount,
        e.Merchant,
        e.PaymentMethod,
        e.Note,
        e.Currency,
        e.Source.ToString().ToLowerInvariant(),
        e.Status.ToString().ToLowerInvariant(),
        e.ErrorCode,
        e.ErrorMessage,
        e.OriginalFileName,
        string.IsNullOrEmpty(e.ImagePath) ? null : $"/api/expenses/{e.Id}/image",
        e.CanEditDirectly,
        e.CreatedAt,
        e.ParsedAt);
}

/// <summary>Manual expense input / direct edit. Image-parsed rows are rejected by the API.</summary>
public record UpsertExpenseRequest(
    int CategoryId,
    DateOnly Date,
    string Description,
    decimal Amount,
    string? Merchant,
    string? PaymentMethod,
    string? Note,
    string? Currency);

public record ExpenseUploadResultDto(List<ExpenseDto> Expenses, int ParsedCount, int ErrorCount);

public record ExpenseCategorySummaryDto(int CategoryId, string CategoryName, string? Icon, int Count, decimal TotalAmount);
public record ExpenseMonthSummaryDto(string Month, int Count, decimal TotalAmount);
public record ExpenseSummaryDto(
    string? Month,
    int TotalCount,
    decimal TotalAmount,
    List<ExpenseCategorySummaryDto> ByCategory,
    List<ExpenseMonthSummaryDto> ByMonth);
