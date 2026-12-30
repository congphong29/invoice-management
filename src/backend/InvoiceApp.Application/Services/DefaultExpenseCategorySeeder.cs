using InvoiceApp.Application.Abstractions;
using InvoiceApp.Domain.Expenses;

namespace InvoiceApp.Application.Services;

/// <summary>
/// Seeds the default expense categories for a new user (single
/// responsibility, split out of AuthService). Names are user-facing data,
/// so they stay Vietnamese.
/// </summary>
public class DefaultExpenseCategorySeeder(
    IExpenseCategoryRepository categories,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : IDefaultExpenseCategorySeeder
{
    private static readonly (string Name, string Icon)[] Defaults =
    [
        ("Ăn uống", "🍜"), ("Mua sắm", "🛍️"), ("Đồ gia dụng", "🏠"),
        ("Đi lại", "🚗"), ("Hóa đơn dịch vụ", "💡"), ("Khác", "🧾")
    ];

    public async Task SeedAsync(int userId, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        categories.AddRange(Defaults.Select(s => new ExpenseCategory
        {
            UserId = userId,
            Name = s.Name,
            Icon = s.Icon,
            IsSeeded = true,
            CreatedAt = now
        }));
        await unitOfWork.SaveChangesAsync(ct);
    }
}
