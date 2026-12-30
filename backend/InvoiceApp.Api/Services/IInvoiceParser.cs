namespace InvoiceApp.Api.Services;

public record ParsedInvoice(
    string? Vendor,
    string? InvoiceNumber,
    DateOnly? InvoiceDate,
    decimal? SubTotal,
    decimal? TaxAmount,
    decimal? TotalAmount,
    string? Currency,
    string RawJson);

public class InvoiceParseException(string message, Exception? inner = null)
    : Exception(message, inner);

/// <summary>
/// Cắm provider OCR/AI vision tại đây. Chọn provider bằng config
/// "InvoiceParser:Provider" = "Mock" | "OpenAI".
/// Parse lỗi phải throw InvoiceParseException với thông báo rõ ràng —
/// caller sẽ lưu vào Invoice.ErrorMessage và báo lại cho user.
/// </summary>
public interface IInvoiceParser
{
    Task<ParsedInvoice> ParseAsync(string imageFullPath, string originalFileName, CancellationToken ct = default);
}
