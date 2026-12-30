using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using InvoiceApp.Application.Abstractions;
using InvoiceApp.Application.Common;
using Microsoft.Extensions.Configuration;

namespace InvoiceApp.Infrastructure.Parsing;

/// <summary>
/// Shared OpenAI vision client (chat completions with a base64 image).
/// Requires InvoiceParser:OpenAiApiKey (or the OPENAI_API_KEY environment
/// variable); InvoiceParser:OpenAiModel is optional (default gpt-4o-mini).
/// All error messages are English with stable codes.
/// </summary>
public class OpenAiVisionClient(IHttpClientFactory httpFactory, IConfiguration config)
{
    /// <summary>Sends the image with the prompt and returns the model's JSON text.</summary>
    public async Task<string> ExtractJsonAsync(string prompt, string imageFullPath, CancellationToken ct)
    {
        var apiKey = config["InvoiceParser:OpenAiApiKey"] ?? Environment.GetEnvironmentVariable("OPENAI_API_KEY");
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            throw new ParseException(
                ErrorCodes.ParserNotConfigured,
                "The OpenAI parser API key is not configured (InvoiceParser:OpenAiApiKey or the OPENAI_API_KEY environment variable). " +
                "Set the key and re-read the image, or switch InvoiceParser:Provider to Mock for a demo.");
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
                        new { type = "text", text = prompt },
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
            throw new ParseException(
                ErrorCodes.ParserProviderError,
                $"Could not call the OpenAI API: {ex.Message}", ex);
        }

        var body = await resp.Content.ReadAsStringAsync(ct);
        if (!resp.IsSuccessStatusCode)
        {
            throw new ParseException(
                ErrorCodes.ParserProviderError,
                $"The OpenAI API returned error {(int)resp.StatusCode}: {Truncate(body, 300)}");
        }

        try
        {
            using var doc = JsonDocument.Parse(body);
            var content = doc.RootElement
                .GetProperty("choices")[0]
                .GetProperty("message")
                .GetProperty("content")
                .GetString() ?? string.Empty;
            return StripCodeFence(content);
        }
        catch (Exception ex)
        {
            throw new ParseException(
                ErrorCodes.ParserProviderError,
                $"Could not read the OpenAI response: {Truncate(body, 300)}", ex);
        }
    }

    /// <summary>Parses the model JSON, converting an {"error": "..."} payload into a ParseException.</summary>
    public static JsonElement ParseModelJson(string json, string failurePrefix)
    {
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(json);
        }
        catch (Exception ex)
        {
            throw new ParseException(
                ErrorCodes.ParseFailed,
                $"The model returned data that is not valid JSON: {Truncate(json, 300)}", ex);
        }

        var root = doc.RootElement.Clone();
        doc.Dispose();
        if (root.TryGetProperty("error", out var err) && err.ValueKind == JsonValueKind.String)
            throw new ParseException(ErrorCodes.ParseFailed, $"{failurePrefix}: {err.GetString()}");
        return root;
    }

    public static string? GetString(JsonElement root, string name) =>
        root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    public static decimal? GetDecimal(JsonElement root, string name) =>
        root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDecimal(out var d) ? d : null;

    public static DateOnly? GetDate(JsonElement root, string name)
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

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max] + "...";
}

/// <summary>Parses invoices with OpenAI vision.</summary>
public class OpenAiInvoiceParser(OpenAiVisionClient client) : IInvoiceParser
{
    private const string Prompt =
        "You are an invoice extraction system. Read the invoice image and return exactly one JSON object, " +
        "no markdown, with fields: vendor (string|null), invoiceNumber (string|null), " +
        "invoiceDate (\"yyyy-MM-dd\"|null), subTotal (number|null), taxAmount (number|null), " +
        "totalAmount (number|null), currency (string|null). Amounts are plain numbers without thousand separators. " +
        "If the image is not an invoice or cannot be read, return {\"error\": \"short reason in English\"}.";

    public async Task<ParsedInvoice> ParseAsync(string imageFullPath, string originalFileName, CancellationToken ct = default)
    {
        var json = await client.ExtractJsonAsync(Prompt, imageFullPath, ct);
        var root = OpenAiVisionClient.ParseModelJson(json, "Could not parse the invoice");
        return new ParsedInvoice(
            OpenAiVisionClient.GetString(root, "vendor"),
            OpenAiVisionClient.GetString(root, "invoiceNumber"),
            OpenAiVisionClient.GetDate(root, "invoiceDate"),
            OpenAiVisionClient.GetDecimal(root, "subTotal"),
            OpenAiVisionClient.GetDecimal(root, "taxAmount"),
            OpenAiVisionClient.GetDecimal(root, "totalAmount"),
            OpenAiVisionClient.GetString(root, "currency"),
            json);
    }
}

/// <summary>Parses supermarket/restaurant receipt images into expenses with OpenAI vision.</summary>
public class OpenAiExpenseParser(OpenAiVisionClient client) : IExpenseParser
{
    private const string Prompt =
        "You are an expense extraction system for supermarket/restaurant/cafe receipt images. " +
        "Read the image and return exactly one JSON object, no markdown, with fields: " +
        "merchant (store/restaurant name, string|null), date (\"yyyy-MM-dd\"|null), " +
        "amount (total amount payable, number|null), " +
        "description (short summary of the main items, string|null), " +
        "paymentMethod (\"Cash\"|\"Card\"|\"Bank transfer\"|\"E-wallet\"|null when unclear), " +
        "currency (string|null, e.g. \"VND\"). Amounts are plain numbers without thousand separators. " +
        "If the image is not a receipt or cannot be read, return {\"error\": \"short reason in English\"}.";

    public async Task<ParsedExpense> ParseAsync(string imageFullPath, string originalFileName, CancellationToken ct = default)
    {
        var json = await client.ExtractJsonAsync(Prompt, imageFullPath, ct);
        var root = OpenAiVisionClient.ParseModelJson(json, "Could not parse the expense receipt");
        return new ParsedExpense(
            OpenAiVisionClient.GetString(root, "merchant"),
            OpenAiVisionClient.GetDate(root, "date"),
            OpenAiVisionClient.GetDecimal(root, "amount"),
            OpenAiVisionClient.GetString(root, "description"),
            OpenAiVisionClient.GetString(root, "paymentMethod"),
            OpenAiVisionClient.GetString(root, "currency"),
            json);
    }
}
