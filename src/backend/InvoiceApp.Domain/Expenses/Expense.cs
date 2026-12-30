using InvoiceApp.Domain.Common;
using InvoiceApp.Domain.Identity;

namespace InvoiceApp.Domain.Expenses;

public enum ExpenseStatus
{
    /// <summary>Entered manually, never parsed. Directly editable.</summary>
    Manual,
    Pending,
    Parsed,
    Error
}

public enum ExpenseSource
{
    Manual,

    /// <summary>Parsed from an image: not directly editable, the image must be re-read.</summary>
    Image
}

/// <summary>An expense category owned by one user (seeded per user at registration).</summary>
public class ExpenseCategory
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public AppUser? User { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Icon { get; set; }
    public string? Description { get; set; }
    public bool IsSeeded { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public List<Expense> Expenses { get; set; } = new();
}

/// <summary>
/// One expense row, entered manually or parsed from one supermarket /
/// restaurant receipt image (one image = one row, like invoices).
/// </summary>
public class Expense
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public int CategoryId { get; set; }
    public ExpenseCategory? Category { get; set; }

    public DateOnly Date { get; set; } = DateOnly.FromDateTime(DateTime.UtcNow);
    public string Description { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public string? Merchant { get; set; }
    public string? PaymentMethod { get; set; }
    public string? Note { get; set; }
    public string Currency { get; set; } = "VND";

    public ExpenseSource Source { get; set; } = ExpenseSource.Manual;
    public ExpenseStatus Status { get; set; } = ExpenseStatus.Manual;

    /// <summary>Stable parse error code (English message in <see cref="ErrorMessage"/>).</summary>
    public string? ErrorCode { get; set; }
    public string? ErrorMessage { get; set; }

    // Only set when Source = Image.
    public string? OriginalFileName { get; set; }

    /// <summary>Relative path under the uploads root, e.g. 1/expenses/2/20261230_abc.jpg.</summary>
    public string? ImagePath { get; set; }
    public string? RawJson { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ParsedAt { get; set; }

    public bool CanEditDirectly => Source == ExpenseSource.Manual;

    /// <summary>Domain rule: image-parsed rows are read-only; re-read the image instead.</summary>
    public void EnsureDirectlyEditable()
    {
        if (!CanEditDirectly)
            throw new DomainException(
                "IMAGE_PARSED_READ_ONLY",
                "This expense was parsed from an image and cannot be edited directly. Re-read the original image to update its data.");
    }

    public void MarkPending()
    {
        Status = ExpenseStatus.Pending;
        ErrorCode = null;
        ErrorMessage = null;
    }

    public void MarkParseError(string code, string message)
    {
        Status = ExpenseStatus.Error;
        ErrorCode = code;
        ErrorMessage = message;
    }
}
