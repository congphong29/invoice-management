namespace InvoiceApp.Api.Services;

public record ParsedExpense(
    string? Merchant,
    DateOnly? Date,
    decimal? Amount,
    string? Description,
    string? PaymentMethod,
    string? Currency,
    string RawJson);

/// <summary>
/// Parse ảnh hóa đơn siêu thị/nhà hàng thành 1 khoản chi.
/// Chọn provider bằng config "InvoiceParser:Provider" = "Mock" | "OpenAI"
/// (dùng chung cấu hình với parser hóa đơn).
/// Parse lỗi phải throw InvoiceParseException với thông báo rõ ràng —
/// caller lưu vào Expense.ErrorMessage và báo lại cho user.
/// </summary>
public interface IExpenseParser
{
    Task<ParsedExpense> ParseAsync(string imageFullPath, string originalFileName, CancellationToken ct = default);
}
