using InvoiceApp.Application.Abstractions;
using InvoiceApp.Domain.Expenses;
using InvoiceApp.Domain.Identity;
using InvoiceApp.Domain.Invoices;
using Microsoft.EntityFrameworkCore;

namespace InvoiceApp.Infrastructure.Persistence;

/// <summary>EF Core implementation of the Application repository ports.</summary>
public class UnitOfWork(AppDbContext db) : IUnitOfWork
{
    public Task SaveChangesAsync(CancellationToken ct = default) => db.SaveChangesAsync(ct);
}

public class UserRepository(AppDbContext db) : IUserRepository
{
    public Task<AppUser?> GetByIdAsync(int id, CancellationToken ct) =>
        db.Users.FirstOrDefaultAsync(u => u.Id == id, ct);

    public Task<AppUser?> GetByNormalizedEmailAsync(string normalizedEmail, CancellationToken ct) =>
        db.Users.FirstOrDefaultAsync(u => u.NormalizedEmail == normalizedEmail, ct);

    public Task<bool> ExistsByNormalizedEmailAsync(string normalizedEmail, CancellationToken ct) =>
        db.Users.AnyAsync(u => u.NormalizedEmail == normalizedEmail, ct);

    public void Add(AppUser user) => db.Users.Add(user);
}

public class SessionRepository(AppDbContext db, TimeProvider clock) : ISessionRepository
{
    public Task<List<RefreshToken>> ListActiveAsync(int userId, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        return db.RefreshTokens
            .Where(r => r.UserId == userId && r.RevokedAt == null && r.ExpiresAt > now)
            .OrderByDescending(r => r.LastUsedAt)
            .ToListAsync(ct);
    }

    public Task<RefreshToken?> GetOwnedAsync(int id, int userId, CancellationToken ct) =>
        db.RefreshTokens.FirstOrDefaultAsync(r => r.Id == id && r.UserId == userId, ct);

    public Task<RefreshToken?> GetByTokenHashAsync(string tokenHash, bool includeUser, CancellationToken ct)
    {
        var query = db.RefreshTokens.Where(r => r.TokenHash == tokenHash);
        if (includeUser) query = query.Include(r => r.User);
        return query.FirstOrDefaultAsync(ct);
    }

    public void Add(RefreshToken session) => db.RefreshTokens.Add(session);
}

public class InvoiceTypeRepository(AppDbContext db) : IInvoiceTypeRepository
{
    public Task<List<InvoiceType>> ListOwnedAsync(int userId, CancellationToken ct) =>
        db.InvoiceTypes
            .Where(t => t.UserId == userId)
            .Include(t => t.Invoices)
            .OrderBy(t => t.Name)
            .ToListAsync(ct);

    public Task<InvoiceType?> GetOwnedAsync(int id, int userId, bool includeInvoices, CancellationToken ct)
    {
        var query = db.InvoiceTypes.Where(t => t.Id == id && t.UserId == userId);
        if (includeInvoices) query = query.Include(t => t.Invoices);
        return query.FirstOrDefaultAsync(ct);
    }

    public Task<bool> ExistsOwnedAsync(int id, int userId, CancellationToken ct) =>
        db.InvoiceTypes.AnyAsync(t => t.Id == id && t.UserId == userId, ct);

    public Task<bool> NameExistsAsync(int userId, string name, int? excludeId, CancellationToken ct) =>
        db.InvoiceTypes.AnyAsync(
            t => t.UserId == userId && t.Name == name && (excludeId == null || t.Id != excludeId), ct);

    public void Add(InvoiceType type) => db.InvoiceTypes.Add(type);
    public void Remove(InvoiceType type) => db.InvoiceTypes.Remove(type);
}

public class InvoiceRepository(AppDbContext db) : IInvoiceRepository
{
    public Task<List<Invoice>> ListByTypeAsync(int userId, int typeId, bool newestFirst, CancellationToken ct)
    {
        var query = db.Invoices.Where(i => i.InvoiceTypeId == typeId && i.UserId == userId);
        query = newestFirst
            ? query.OrderByDescending(i => i.CreatedAt)
            : query.OrderBy(i => i.CreatedAt);
        return query.ToListAsync(ct);
    }

    public Task<Invoice?> GetOwnedAsync(int id, int typeId, int userId, CancellationToken ct) =>
        db.Invoices.FirstOrDefaultAsync(
            i => i.Id == id && i.InvoiceTypeId == typeId && i.UserId == userId, ct);

    public Task<Invoice?> GetOwnedByIdAsync(int id, int userId, CancellationToken ct) =>
        db.Invoices.FirstOrDefaultAsync(i => i.Id == id && i.UserId == userId, ct);

    public void Add(Invoice invoice) => db.Invoices.Add(invoice);
    public void Remove(Invoice invoice) => db.Invoices.Remove(invoice);
}

public class ExpenseCategoryRepository(AppDbContext db) : IExpenseCategoryRepository
{
    public Task<List<ExpenseCategory>> ListOwnedWithExpensesAsync(int userId, CancellationToken ct) =>
        db.ExpenseCategories
            .Where(c => c.UserId == userId)
            .Include(c => c.Expenses)
            .OrderBy(c => c.Id)
            .ToListAsync(ct);

    public Task<ExpenseCategory?> GetOwnedAsync(int id, int userId, bool includeExpenses, CancellationToken ct)
    {
        var query = db.ExpenseCategories.Where(c => c.Id == id && c.UserId == userId);
        if (includeExpenses) query = query.Include(c => c.Expenses);
        return query.FirstOrDefaultAsync(ct);
    }

    public Task<bool> ExistsOwnedAsync(int id, int userId, CancellationToken ct) =>
        db.ExpenseCategories.AnyAsync(c => c.Id == id && c.UserId == userId, ct);

    public Task<bool> NameExistsAsync(int userId, string name, int? excludeId, CancellationToken ct) =>
        db.ExpenseCategories.AnyAsync(
            c => c.UserId == userId && c.Name == name && (excludeId == null || c.Id != excludeId), ct);

    public void Add(ExpenseCategory category) => db.ExpenseCategories.Add(category);
    public void AddRange(IEnumerable<ExpenseCategory> categories) => db.ExpenseCategories.AddRange(categories);
    public void Remove(ExpenseCategory category) => db.ExpenseCategories.Remove(category);
}

public class ExpenseRepository(AppDbContext db) : IExpenseRepository
{
    public Task<List<Expense>> ListOwnedAsync(
        int userId, DateOnly? from, DateOnly? to, int? categoryId, bool newestFirst, CancellationToken ct)
    {
        var query = db.Expenses.Include(e => e.Category).Where(e => e.UserId == userId);
        if (from is not null && to is not null)
            query = query.Where(e => e.Date >= from && e.Date < to);
        if (categoryId.HasValue)
            query = query.Where(e => e.CategoryId == categoryId.Value);

        query = newestFirst
            ? query.OrderByDescending(e => e.Date).ThenByDescending(e => e.CreatedAt)
            : query.OrderBy(e => e.Date).ThenBy(e => e.CreatedAt);
        return query.ToListAsync(ct);
    }

    public Task<Expense?> GetOwnedAsync(int id, int userId, bool includeCategory, CancellationToken ct)
    {
        var query = db.Expenses.Where(e => e.Id == id && e.UserId == userId);
        if (includeCategory) query = query.Include(e => e.Category);
        return query.FirstOrDefaultAsync(ct);
    }

    public Task LoadCategoryAsync(Expense expense, CancellationToken ct) =>
        db.Entry(expense).Reference(e => e.Category).LoadAsync(ct);

    public void Add(Expense expense) => db.Expenses.Add(expense);
    public void Remove(Expense expense) => db.Expenses.Remove(expense);
}
