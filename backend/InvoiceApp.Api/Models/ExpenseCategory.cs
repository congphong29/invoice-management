namespace InvoiceApp.Api.Models;

/// <summary>Danh mục chi tiêu, ví dụ: Ăn uống, Mua sắm, Đồ gia dụng…</summary>
public class ExpenseCategory
{
    public int Id { get; set; }
    /// <summary>Chủ sở hữu. Danh mục seed riêng cho từng user khi đăng ký.</summary>
    public int UserId { get; set; }
    public AppUser? User { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Icon { get; set; }
    public string? Description { get; set; }
    public bool IsSeeded { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public List<Expense> Expenses { get; set; } = new();
}
