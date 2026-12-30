using InvoiceApp.Api.Data;
using InvoiceApp.Api.Models;

namespace InvoiceApp.Api.Services;

/// <summary>Dữ liệu mặc định riêng cho từng user khi đăng ký.</summary>
public static class UserSeedService
{
    public static readonly (string Name, string Icon)[] DefaultExpenseCategories =
    [
        ("Ăn uống", "🍜"), ("Mua sắm", "🛍️"), ("Đồ gia dụng", "🏠"),
        ("Đi lại", "🚗"), ("Hóa đơn dịch vụ", "💡"), ("Khác", "🧾")
    ];

    public static void SeedForUser(AppDbContext db, int userId)
    {
        db.ExpenseCategories.AddRange(DefaultExpenseCategories.Select(s => new ExpenseCategory
        {
            UserId = userId,
            Name = s.Name,
            Icon = s.Icon,
            IsSeeded = true
        }));
    }
}
