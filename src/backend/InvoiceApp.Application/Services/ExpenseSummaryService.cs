using InvoiceApp.Application.Abstractions;
using InvoiceApp.Application.Common;
using InvoiceApp.Application.Dtos;
using InvoiceApp.Domain.Expenses;

namespace InvoiceApp.Application.Services;

/// <summary>
/// Expense totals/reporting (single responsibility, split out of
/// ExpenseService which handles entry/upload/export).
/// </summary>
public class ExpenseSummaryService(IExpenseRepository expenses) : IExpenseSummaryService
{
    /// <summary>Totals by category (within the month when given) and by month.</summary>
    public async Task<ExpenseSummaryDto> SummaryAsync(int userId, string? month, CancellationToken ct)
    {
        // Only settled rows count (manual/parsed); pending/error are excluded.
        var all = await expenses.ListOwnedAsync(userId, null, null, null, newestFirst: false, ct);
        var valid = all.Where(e => e.Status is ExpenseStatus.Manual or ExpenseStatus.Parsed).ToList();

        string? monthLabel = null;
        var inMonth = valid;
        if (MonthParser.TryParse(month, out var from, out var to) && from is not null && to is not null)
        {
            inMonth = valid.Where(e => e.Date >= from && e.Date < to).ToList();
            monthLabel = month;
        }

        // Summed in memory (SQLite stores decimals as TEXT).
        var byCategory = inMonth
            .GroupBy(e => new { e.CategoryId, CategoryName = e.Category?.Name ?? string.Empty, e.Category?.Icon })
            .Select(g => new ExpenseCategorySummaryDto(
                g.Key.CategoryId, g.Key.CategoryName, g.Key.Icon, g.Count(), g.Sum(e => e.Amount)))
            .OrderByDescending(x => x.TotalAmount)
            .ToList();

        var byMonth = valid
            .GroupBy(e => e.Date.ToString("yyyy-MM"))
            .OrderByDescending(g => g.Key)
            .Select(g => new ExpenseMonthSummaryDto(g.Key, g.Count(), g.Sum(e => e.Amount)))
            .ToList();

        return new ExpenseSummaryDto(
            monthLabel,
            byCategory.Sum(x => x.Count),
            byCategory.Sum(x => x.TotalAmount),
            byCategory,
            byMonth);
    }
}
