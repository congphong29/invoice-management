using InvoiceApp.Application.Abstractions;
using InvoiceApp.Application.Common;
using InvoiceApp.Domain.Expenses;
using InvoiceApp.Domain.Invoices;
using Microsoft.Extensions.Logging;

namespace InvoiceApp.Application.Services;

/// <summary>Runs parsing for one invoice and persists its status / error.</summary>
public class InvoiceProcessingService(
    IInvoiceParser parser,
    IImageStorage storage,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    ILogger<InvoiceProcessingService> logger) : IInvoiceProcessingService
{
    public async Task<Invoice> ParseAndSaveAsync(Invoice invoice, CancellationToken ct = default)
    {
        invoice.MarkPending();
        await unitOfWork.SaveChangesAsync(ct);

        try
        {
            if (string.IsNullOrEmpty(invoice.ImagePath))
                throw new ParseException(ErrorCodes.RowHasNoValidImage, "This invoice has no valid image to read.");
            var fullPath = storage.ResolveFullPath(invoice.ImagePath);
            if (fullPath is null || !storage.Exists(invoice.ImagePath))
                throw new ParseException(ErrorCodes.StoredImageMissing, $"The stored image file was not found: {invoice.ImagePath}");

            var parsed = await parser.ParseAsync(fullPath, invoice.OriginalFileName ?? string.Empty, ct);
            invoice.ApplyParsedData(
                parsed.Vendor, parsed.InvoiceNumber, parsed.InvoiceDate,
                parsed.SubTotal, parsed.TaxAmount, parsed.TotalAmount,
                parsed.Currency, parsed.RawJson, clock.GetUtcNow().UtcDateTime);
        }
        catch (ParseException ex)
        {
            invoice.MarkParseError(ex.Code, ex.Message);
            logger.LogWarning(ex, "Failed to parse invoice {InvoiceId} ({File})", invoice.Id, invoice.OriginalFileName);
        }
        catch (Exception ex)
        {
            invoice.MarkParseError(ErrorCodes.Unexpected, $"Unexpected error while parsing: {ex.Message}");
            logger.LogError(ex, "Unexpected parse failure for invoice {InvoiceId}", invoice.Id);
        }

        await unitOfWork.SaveChangesAsync(ct);
        return invoice;
    }
}

/// <summary>Runs parsing for one expense receipt image and persists its status / error.</summary>
public class ExpenseProcessingService(
    IExpenseParser parser,
    IImageStorage storage,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    ILogger<ExpenseProcessingService> logger) : IExpenseProcessingService
{
    public async Task<Expense> ParseAndSaveAsync(Expense expense, CancellationToken ct = default)
    {
        expense.MarkPending();
        await unitOfWork.SaveChangesAsync(ct);

        try
        {
            if (string.IsNullOrEmpty(expense.ImagePath))
                throw new ParseException(ErrorCodes.RowHasNoValidImage, "This expense has no valid image to parse.");
            var fullPath = storage.ResolveFullPath(expense.ImagePath);
            if (fullPath is null || !storage.Exists(expense.ImagePath))
                throw new ParseException(ErrorCodes.StoredImageMissing, $"The stored image file was not found: {expense.ImagePath}");

            var parsed = await parser.ParseAsync(fullPath, expense.OriginalFileName ?? string.Empty, ct);
            if (parsed.Amount is null)
                throw new ParseException(
                    ErrorCodes.ParseAmountNotFound,
                    "The image was read but no total amount was found. Re-read the image, or delete this row and upload a clearer image.");

            expense.Merchant = parsed.Merchant ?? expense.Merchant;
            if (parsed.Date.HasValue) expense.Date = parsed.Date.Value;
            expense.Amount = parsed.Amount.Value;
            if (!string.IsNullOrWhiteSpace(parsed.Description)) expense.Description = parsed.Description;
            expense.PaymentMethod = parsed.PaymentMethod ?? expense.PaymentMethod;
            if (!string.IsNullOrWhiteSpace(parsed.Currency)) expense.Currency = parsed.Currency;
            expense.RawJson = parsed.RawJson;
            expense.Status = ExpenseStatus.Parsed;
            expense.ErrorCode = null;
            expense.ErrorMessage = null;
            expense.ParsedAt = clock.GetUtcNow().UtcDateTime;
        }
        catch (ParseException ex)
        {
            expense.MarkParseError(ex.Code, ex.Message);
            logger.LogWarning(ex, "Failed to parse expense {ExpenseId} ({File})", expense.Id, expense.OriginalFileName);
        }
        catch (Exception ex)
        {
            expense.MarkParseError(ErrorCodes.Unexpected, $"Unexpected error while parsing: {ex.Message}");
            logger.LogError(ex, "Unexpected parse failure for expense {ExpenseId}", expense.Id);
        }

        await unitOfWork.SaveChangesAsync(ct);
        return expense;
    }
}
