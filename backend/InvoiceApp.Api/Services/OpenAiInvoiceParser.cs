using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace InvoiceApp.Api.Services;

/// <summary>
/// Parse hóa đơn bằng OpenAI vision (chat completions + ảnh base64).
/// Cần config: InvoiceParser:OpenAiApiKey (hoặc env OPENAI_API_KEY),
/// tùy chọn InvoiceParser:OpenAiModel (mặc định gpt-4o-mini).
/// </summary>
public class OpenAiInvoiceParser(IHttpClientFactory httpFactory, IConfiguration config) : IInvoiceParser
{
    private const string Prompt =
        "Bạn là hệ thống trích xuất hóa đơn. Đọc ảnh hóa đơn và trả về DUY NHẤT một JSON object, " +
        "không markdown, với các trường: vendor (string|null), invoiceNumber (string|null), " +
        "invoiceDate (\"yyyy-MM-dd\"|null), subTotal (number|null), taxAmount (number|null), " +
        "totalAmount (number|null), currency (string|null). Số tiền là số thuần, không dấu phân cách. " +
        "Nếu ảnh không phải hóa đơn hoặc không đọc được, trả về {\"error\": \"lý do ngắn gọn bằng tiếng Việt\"}.";

    public async Task<ParsedInvoice> ParseAsync(string imageFullPath, string originalFileName, CancellationToken ct = default)
    {
        var apiKey = config["InvoiceParser:OpenAiApiKey"] ?? Environment.GetEnvironmentVariable("OPENAI_API_KEY");
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            throw new InvoiceParseException(
                "Chưa cấu hình API key cho OpenAI parser (InvoiceParser:OpenAiApiKey hoặc biến môi trường OPENAI_API_KEY). " +
                "Đặt key rồi bấm Thử lại, hoặc đổi InvoiceParser:Provider=Mock để demo.");
        }

        var model = config["InvoiceParser:OpenAiModel"] ?? "gpt-4o-mini";
        var bytes = await File.ReadAllBytesAsync(imageFullPath, ct);
        var mime = Path.GetExtension(imageFullPath).ToLowerInvariant() switch
        {
            ".png" => "image/png",
            ".webp" => "image/webp",
            ".gif" => "image/gif",
            _ => "image/jpeg"
        };
        var dataUrl = $"data:{mime};base64,{Convert.ToBase64String(bytes)}";

        var payload = new
        {
            model,
            temperature = 0,
            messages = new object[]
            {
                new
                {
                    role = "user",
                    content = new object[]
                    {
                        new { type = "text", text = Prompt },
                        new { type = "image_url", image_url = new { url = dataUrl } }
                    }
                }
            }
        };

        var http = httpFactory.CreateClient();
        http.Timeout = TimeSpan.FromSeconds(90);
        using var req = new HttpRequestMessage(HttpMethod.Post, "https://api.openai.com/v1/chat/completions");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        req.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

        HttpResponseMessage resp;
        try
        {
            resp = await http.SendAsync(req, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            throw new InvoiceParseException($"Không gọi được OpenAI API: {ex.Message}", ex);
        }

        var body = await resp.Content.ReadAsStringAsync(ct);
        if (!resp.IsSuccessStatusCode)
        {
            throw new InvoiceParseException(
                $"OpenAI API trả lỗi {(int)resp.StatusCode}: {Truncate(body, 300)}");
        }

        string content;
        try
        {
            using var doc = JsonDocument.Parse(body);
            content = doc.RootElement
                .GetProperty("choices")[0]
                .GetProperty("message")
                .GetProperty("content")
                .GetString() ?? string.Empty;
        }
        catch (Exception ex)
        {
            throw new InvoiceParseException($"Không đọc được phản hồi từ OpenAI: {Truncate(body, 300)}", ex);
        }

        var json = StripCodeFence(content);
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.TryGetProperty("error", out var err) && err.ValueKind == JsonValueKind.String)
            {
                throw new InvoiceParseException($"Không parse được hóa đơn: {err.GetString()}");
            }

            return new ParsedInvoice(
                GetString(root, "vendor"),
                GetString(root, "invoiceNumber"),
                GetDate(root, "invoiceDate"),
                GetDecimal(root, "subTotal"),
                GetDecimal(root, "taxAmount"),
                GetDecimal(root, "totalAmount"),
                GetString(root, "currency"),
                json);
        }
        catch (InvoiceParseException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new InvoiceParseException(
                $"Model trả về dữ liệu không đúng định dạng JSON: {Truncate(content, 300)}", ex);
        }
    }

    private static string? GetString(JsonElement root, string name) =>
        root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static decimal? GetDecimal(JsonElement root, string name) =>
        root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDecimal(out var d) ? d : null;

    private static DateOnly? GetDate(JsonElement root, string name)
    {
        var s = GetString(root, name);
        return DateOnly.TryParse(s, out var d) ? d : null;
    }

    private static string StripCodeFence(string s)
    {
        s = s.Trim();
        if (s.StartsWith("```"))
        {
            var firstNewline = s.IndexOf('\n');
            if (firstNewline >= 0) s = s[(firstNewline + 1)..];
            if (s.EndsWith("```")) s = s[..^3];
        }
        return s.Trim();
    }

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max] + "…";
}
