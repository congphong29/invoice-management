using System.Text.Json;

namespace InvoiceApp.Api.Services;

/// <summary>
/// Parser chi tiêu giả lập cho demo khi chưa có API key.
/// Tên file chứa "error" hoặc "loi" sẽ throw lỗi để demo báo lỗi/retry/sửa tay.
/// </summary>
public class MockExpenseParser : IExpenseParser
{
    public async Task<ParsedExpense> ParseAsync(string imageFullPath, string originalFileName, CancellationToken ct = default)
    {
        await Task.Delay(300, ct);

        var lower = originalFileName.ToLowerInvariant();
        if (lower.Contains("error") || lower.Contains("loi"))
        {
            throw new InvoiceParseException(
                $"[Mock] Không đọc được hóa đơn chi tiêu từ ảnh '{originalFileName}': ảnh mờ hoặc không phải hóa đơn siêu thị/nhà hàng. " +
                "Hãy chụp lại rõ hơn rồi bấm Thử lại, hoặc sửa tay khoản chi này.");
        }

        var raw = new
        {
            merchant = "Siêu thị Mẫu (Mock)",
            date = DateOnly.FromDateTime(DateTime.UtcNow).ToString("yyyy-MM-dd"),
            amount = 385000m,
            description = "Mua sắm siêu thị (dữ liệu giả lập)",
            paymentMethod = "Thẻ",
            currency = "VND",
            note = "Dữ liệu giả lập từ MockExpenseParser — cắm OpenAI/provider thật để parse thật."
        };

        return new ParsedExpense(
            raw.merchant,
            DateOnly.Parse(raw.date),
            raw.amount,
            raw.description,
            raw.paymentMethod,
            raw.currency,
            JsonSerializer.Serialize(raw));
    }
}
