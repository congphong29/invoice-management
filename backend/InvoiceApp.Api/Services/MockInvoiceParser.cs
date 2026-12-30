using System.Text.Json;

namespace InvoiceApp.Api.Services;

/// <summary>
/// Parser giả lập cho demo khi chưa có API key.
/// Trả dữ liệu mẫu; nếu tên file chứa "error" hoặc "loi" sẽ throw lỗi
/// để demo luồng báo lỗi + retry.
/// </summary>
public class MockInvoiceParser : IInvoiceParser
{
    public async Task<ParsedInvoice> ParseAsync(string imageFullPath, string originalFileName, CancellationToken ct = default)
    {
        await Task.Delay(300, ct); // giả lập thời gian OCR

        var lower = originalFileName.ToLowerInvariant();
        if (lower.Contains("error") || lower.Contains("loi"))
        {
            throw new InvoiceParseException(
                $"[Mock] Không đọc được hóa đơn từ ảnh '{originalFileName}': ảnh mờ hoặc không phải hóa đơn. " +
                "Hãy chụp lại rõ hơn rồi bấm Thử lại.");
        }

        var raw = new
        {
            vendor = "Công ty TNHH Mẫu (Mock)",
            invoiceNumber = "HD-" + Random.Shared.Next(100000, 999999),
            invoiceDate = DateOnly.FromDateTime(DateTime.UtcNow).ToString("yyyy-MM-dd"),
            subTotal = 1000000m,
            taxAmount = 100000m,
            totalAmount = 1100000m,
            currency = "VND",
            note = "Dữ liệu giả lập từ MockInvoiceParser — cắm OpenAI/provider thật để parse thật."
        };

        return new ParsedInvoice(
            raw.vendor,
            raw.invoiceNumber,
            DateOnly.Parse(raw.invoiceDate),
            raw.subTotal,
            raw.taxAmount,
            raw.totalAmount,
            raw.currency,
            JsonSerializer.Serialize(raw));
    }
}
