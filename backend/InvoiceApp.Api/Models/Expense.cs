namespace InvoiceApp.Api.Models;

public enum ExpenseStatus
{
    /// <summary>Nhập tay, không qua parse.</summary>
    Manual,
    Pending,
    Parsed,
    Error
}

public enum ExpenseSource
{
    Manual,
    Image
}

/// <summary>
/// Một khoản chi. Nhập tay hoặc từ 1 hình hóa đơn siêu thị/nhà hàng
/// (mỗi hình = 1 dòng chi, giống hóa đơn).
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
    public string? Merchant { get; set; }          // nơi chi: siêu thị, nhà hàng…
    public string? PaymentMethod { get; set; }     // Tiền mặt / Thẻ / Chuyển khoản / Ví điện tử…
    public string? Note { get; set; }
    public string Currency { get; set; } = "VND";

    public ExpenseSource Source { get; set; } = ExpenseSource.Manual;
    public ExpenseStatus Status { get; set; } = ExpenseStatus.Manual;
    public string? ErrorMessage { get; set; }

    // Chỉ có khi Source = Image
    public string? OriginalFileName { get; set; }
    /// <summary>Đường dẫn tương đối trong uploads, ví dụ: 1/expenses/2/20261230_abc.jpg</summary>
    public string? ImagePath { get; set; }
    public string? RawJson { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ParsedAt { get; set; }
}
