using InvoiceApp.Api.Data;
using InvoiceApp.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace InvoiceApp.Api.Services;

/// <summary>Chạy parse ảnh cho 1 khoản chi và cập nhật trạng thái/lỗi vào DB.</summary>
public class ExpenseProcessingService(AppDbContext db, IExpenseParser parser, IWebHostEnvironment env, ILogger<ExpenseProcessingService> logger)
{
    public string UploadsRoot => Path.Combine(env.ContentRootPath, "uploads");

    public async Task<Expense> ParseAndSaveAsync(Expense expense, CancellationToken ct = default)
    {
        expense.Status = ExpenseStatus.Pending;
        expense.ErrorMessage = null;
        await db.SaveChangesAsync(ct);

        try
        {
            if (string.IsNullOrEmpty(expense.ImagePath))
                throw new InvoiceParseException("Khoản chi này không có ảnh hợp lệ để parse.");

            var fullPath = Path.Combine(UploadsRoot, expense.ImagePath);
            if (!File.Exists(fullPath))
                throw new InvoiceParseException($"Không tìm thấy file ảnh đã lưu: {expense.ImagePath}");

            var parsed = await parser.ParseAsync(fullPath, expense.OriginalFileName ?? string.Empty, ct);
            if (parsed.Amount is null)
                throw new InvoiceParseException("Đọc được ảnh nhưng không tìm thấy tổng tiền. Hãy đọc lại hình ảnh hoặc xóa dòng này và upload lại ảnh rõ hơn.");

            expense.Merchant = parsed.Merchant ?? expense.Merchant;
            if (parsed.Date.HasValue) expense.Date = parsed.Date.Value;
            expense.Amount = parsed.Amount.Value;
            if (!string.IsNullOrWhiteSpace(parsed.Description)) expense.Description = parsed.Description;
            expense.PaymentMethod = parsed.PaymentMethod ?? expense.PaymentMethod;
            if (!string.IsNullOrWhiteSpace(parsed.Currency)) expense.Currency = parsed.Currency;
            expense.RawJson = parsed.RawJson;
            expense.Status = ExpenseStatus.Parsed;
            expense.ErrorMessage = null;
            expense.ParsedAt = DateTime.UtcNow;
        }
        catch (InvoiceParseException ex)
        {
            expense.Status = ExpenseStatus.Error;
            expense.ErrorMessage = ex.Message;
            logger.LogWarning(ex, "Parse lỗi expense {ExpenseId} ({File})", expense.Id, expense.OriginalFileName);
        }
        catch (Exception ex)
        {
            expense.Status = ExpenseStatus.Error;
            expense.ErrorMessage = $"Lỗi không mong muốn khi parse: {ex.Message}";
            logger.LogError(ex, "Parse lỗi bất ngờ expense {ExpenseId}", expense.Id);
        }

        await db.SaveChangesAsync(ct);
        return expense;
    }

    public async Task<Expense?> RetryAsync(int expenseId, CancellationToken ct = default)
    {
        var expense = await db.Expenses.FirstOrDefaultAsync(e => e.Id == expenseId, ct);
        if (expense is null) return null;
        return await ParseAndSaveAsync(expense, ct);
    }
}
