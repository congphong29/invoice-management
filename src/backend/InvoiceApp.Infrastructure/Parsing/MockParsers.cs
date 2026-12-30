using System.Text.Json;
using InvoiceApp.Application.Abstractions;
using InvoiceApp.Application.Common;

namespace InvoiceApp.Infrastructure.Parsing;

/// <summary>
/// Simulated invoice parser for demos without an API key. Returns sample
/// data; file names containing "error" or "loi" fail on purpose so the
/// error-reporting and retry flow can be demonstrated.
/// </summary>
public class MockInvoiceParser(TimeProvider clock) : IInvoiceParser
{
    public async Task<ParsedInvoice> ParseAsync(string imageFullPath, string originalFileName, CancellationToken ct = default)
    {
        await Task.Delay(300, ct); // simulate OCR latency

        var lower = originalFileName.ToLowerInvariant();
        if (lower.Contains("error") || lower.Contains("loi"))
        {
            throw new ParseException(
                ErrorCodes.ParseFailed,
                $"[Mock] Could not read an invoice from image '{originalFileName}': the image is blurry or is not an invoice. " +
                "Take a clearer photo and re-read the image.");
        }

        var raw = new
        {
            vendor = "Sample Company Ltd (Mock)",
            invoiceNumber = "HD-" + Random.Shared.Next(100000, 999999),
            invoiceDate = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime).ToString("yyyy-MM-dd"),
            subTotal = 1000000m,
            taxAmount = 100000m,
            totalAmount = 1100000m,
            currency = "VND",
            note = "Simulated data from MockInvoiceParser. Configure OpenAI or another provider for real parsing."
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

/// <summary>
/// Simulated expense receipt parser for demos without an API key.
/// File names containing "error" or "loi" fail on purpose.
/// </summary>
public class MockExpenseParser(TimeProvider clock) : IExpenseParser
{
    public async Task<ParsedExpense> ParseAsync(string imageFullPath, string originalFileName, CancellationToken ct = default)
    {
        await Task.Delay(300, ct);

        var lower = originalFileName.ToLowerInvariant();
        if (lower.Contains("error") || lower.Contains("loi"))
        {
            throw new ParseException(
                ErrorCodes.ParseFailed,
                $"[Mock] Could not read an expense receipt from image '{originalFileName}': the image is blurry or is not a supermarket/restaurant receipt. " +
                "Take a clearer photo and re-read the image.");
        }

        var raw = new
        {
            merchant = "Sample Supermarket (Mock)",
            date = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime).ToString("yyyy-MM-dd"),
            amount = 385000m,
            description = "Supermarket shopping (simulated data)",
            paymentMethod = "Card",
            currency = "VND",
            note = "Simulated data from MockExpenseParser. Configure OpenAI or another provider for real parsing."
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
