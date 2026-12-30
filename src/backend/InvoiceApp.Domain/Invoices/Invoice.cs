using InvoiceApp.Domain.Common;
using InvoiceApp.Domain.Identity;

namespace InvoiceApp.Domain.Invoices;

public enum InvoiceStatus
{
    /// <summary>Entered manually, never parsed. Directly editable.</summary>
    Manual,
    Pending,
    Parsed,
    Error
}

public enum InvoiceSource
{
    Manual,

    /// <summary>Parsed from an image: not directly editable, the image must be re-read.</summary>
    Image
}

/// <summary>An invoice category owned by one user (names are unique per user).</summary>
public class InvoiceType
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public AppUser? User { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public List<Invoice> Invoices { get; set; } = new();
}

/// <summary>
/// One invoice row. Each uploaded image becomes exactly one invoice;
/// invoices can also be entered manually (Source = Manual, no image).
/// </summary>
public class Invoice
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public int InvoiceTypeId { get; set; }
    public InvoiceType? InvoiceType { get; set; }

    public InvoiceSource Source { get; set; } = InvoiceSource.Image;
    public string? OriginalFileName { get; set; }

    /// <summary>Relative path under the uploads root, e.g. 1/invoices/3/20261230_abc.jpg (null when manual).</summary>
    public string? ImagePath { get; set; }

    public InvoiceStatus Status { get; set; } = InvoiceStatus.Pending;

    /// <summary>Stable parse error code (English message in <see cref="ErrorMessage"/>).</summary>
    public string? ErrorCode { get; set; }
    public string? ErrorMessage { get; set; }

    // Parsed / manually entered data (null until parsed or entered).
    public string? Vendor { get; set; }
    public string? InvoiceNumber { get; set; }
    public DateOnly? InvoiceDate { get; set; }
    public decimal? SubTotal { get; set; }
    public decimal? TaxAmount { get; set; }
    public decimal? TotalAmount { get; set; }

    /// <summary>
    /// Manually entered extra fee. Applies to every invoice type, manual or
    /// image-parsed. Because it is manual input it stays directly editable
    /// even on image-parsed rows; parsed fields still require re-reading
    /// the image.
    /// </summary>
    public decimal? ExtraFee { get; set; }
    public string? ExtraFeeNote { get; set; }
    public string? Currency { get; set; }

    /// <summary>Amount payable = invoice total + extra fee (when present).</summary>
    public decimal? GrandTotal =>
        TotalAmount is null && ExtraFee is null ? null : (TotalAmount ?? 0m) + (ExtraFee ?? 0m);

    public string? RawJson { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ParsedAt { get; set; }

    public bool CanEditDirectly => Source == InvoiceSource.Manual;

    /// <summary>Domain rule: image-parsed rows are read-only; re-read the image instead.</summary>
    public void EnsureDirectlyEditable()
    {
        if (!CanEditDirectly)
            throw new DomainException(
                "IMAGE_PARSED_READ_ONLY",
                "This invoice was parsed from an image and cannot be edited directly. Re-read the original image to update its data.");
    }

    public void MarkPending()
    {
        Status = InvoiceStatus.Pending;
        ErrorCode = null;
        ErrorMessage = null;
    }

    public void MarkParseError(string code, string message)
    {
        Status = InvoiceStatus.Error;
        ErrorCode = code;
        ErrorMessage = message;
    }

    public void ApplyParsedData(
        string? vendor, string? invoiceNumber, DateOnly? invoiceDate,
        decimal? subTotal, decimal? taxAmount, decimal? totalAmount,
        string? currency, string rawJson)
    {
        Vendor = vendor;
        InvoiceNumber = invoiceNumber;
        InvoiceDate = invoiceDate;
        SubTotal = subTotal;
        TaxAmount = taxAmount;
        TotalAmount = totalAmount;
        Currency = currency;
        RawJson = rawJson;
        Status = InvoiceStatus.Parsed;
        ErrorCode = null;
        ErrorMessage = null;
        ParsedAt = DateTime.UtcNow;
    }

    public void UpdateExtraFee(decimal? extraFee, string? note)
    {
        if (extraFee < 0)
            throw new DomainException("AMOUNT_NEGATIVE", "The extra fee must not be negative.");
        ExtraFee = extraFee;
        ExtraFeeNote = note?.Trim();
    }
}
