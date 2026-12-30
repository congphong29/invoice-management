using InvoiceApp.Api.Data;
using InvoiceApp.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace InvoiceApp.Api.Services;

/// <summary>Chạy parse cho 1 Invoice và cập nhật trạng thái/lỗi vào DB.</summary>
public class InvoiceProcessingService(AppDbContext db, IInvoiceParser parser, IWebHostEnvironment env, ILogger<InvoiceProcessingService> logger)
{
    public string UploadsRoot => Path.Combine(env.ContentRootPath, "uploads");

    public async Task<Invoice> ParseAndSaveAsync(Invoice invoice, CancellationToken ct = default)
    {
        invoice.Status = InvoiceStatus.Pending;
        invoice.ErrorMessage = null;
        await db.SaveChangesAsync(ct);

        try
        {
            if (string.IsNullOrEmpty(invoice.ImagePath))
                throw new InvoiceParseException("Hóa đơn này không có ảnh hợp lệ để đọc.");
            var fullPath = Path.Combine(UploadsRoot, invoice.ImagePath);
            if (!File.Exists(fullPath))
            {
                throw new InvoiceParseException($"Không tìm thấy file ảnh đã lưu: {invoice.ImagePath}");
            }

            var parsed = await parser.ParseAsync(fullPath, invoice.OriginalFileName ?? string.Empty, ct);
            invoice.Vendor = parsed.Vendor;
            invoice.InvoiceNumber = parsed.InvoiceNumber;
            invoice.InvoiceDate = parsed.InvoiceDate;
            invoice.SubTotal = parsed.SubTotal;
            invoice.TaxAmount = parsed.TaxAmount;
            invoice.TotalAmount = parsed.TotalAmount;
            invoice.Currency = parsed.Currency;
            invoice.RawJson = parsed.RawJson;
            invoice.Status = InvoiceStatus.Parsed;
            invoice.ErrorMessage = null;
            invoice.ParsedAt = DateTime.UtcNow;
        }
        catch (InvoiceParseException ex)
        {
            invoice.Status = InvoiceStatus.Error;
            invoice.ErrorMessage = ex.Message;
            logger.LogWarning(ex, "Parse lỗi invoice {InvoiceId} ({File})", invoice.Id, invoice.OriginalFileName);
        }
        catch (Exception ex)
        {
            invoice.Status = InvoiceStatus.Error;
            invoice.ErrorMessage = $"Lỗi không mong muốn khi parse: {ex.Message}";
            logger.LogError(ex, "Parse lỗi bất ngờ invoice {InvoiceId}", invoice.Id);
        }

        await db.SaveChangesAsync(ct);
        return invoice;
    }

    public async Task<Invoice?> RetryAsync(int invoiceId, CancellationToken ct = default)
    {
        var invoice = await db.Invoices.FirstOrDefaultAsync(i => i.Id == invoiceId, ct);
        if (invoice is null) return null;
        return await ParseAndSaveAsync(invoice, ct);
    }
}
