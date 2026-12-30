using InvoiceApp.Application.Abstractions;
using InvoiceApp.Application.Common;
using InvoiceApp.Application.Dtos;
using InvoiceApp.Domain.Expenses;

namespace InvoiceApp.Application.Services;

/// <summary>Use cases for expense categories.</summary>
public class ExpenseCategoryService(
    IExpenseCategoryRepository categories,
    IImageStorage storage,
    IUnitOfWork unitOfWork)
{
    public async Task<List<ExpenseCategoryDto>> ListAsync(int userId, CancellationToken ct)
    {
        // Totals are summed in memory: SQLite stores decimals as TEXT, so
        // server-side SUM through EF Core is not reliable.
        var owned = await categories.ListOwnedWithExpensesAsync(userId, ct);
        return owned.Select(ToDto).ToList();
    }

    public async Task<ExpenseCategoryDto> GetAsync(int userId, int id, CancellationToken ct)
    {
        var category = await GetOwnedOrThrowAsync(userId, id, includeExpenses: true, ct);
        return ToDto(category);
    }

    public async Task<ExpenseCategoryDto> CreateAsync(int userId, CreateExpenseCategoryRequest req, CancellationToken ct)
    {
        var name = RequireName(req.Name);
        if (await categories.NameExistsAsync(userId, name, excludeId: null, ct))
            throw AlreadyExists(name);

        var category = new ExpenseCategory
        {
            UserId = userId,
            Name = name,
            Icon = string.IsNullOrWhiteSpace(req.Icon) ? "🧾" : req.Icon.Trim(),
            Description = req.Description?.Trim(),
            IsSeeded = false
        };
        categories.Add(category);
        await unitOfWork.SaveChangesAsync(ct);
        return ToDto(category);
    }

    public async Task<ExpenseCategoryDto> UpdateAsync(int userId, int id, UpdateExpenseCategoryRequest req, CancellationToken ct)
    {
        var category = await GetOwnedOrThrowAsync(userId, id, includeExpenses: true, ct);
        var name = RequireName(req.Name);
        if (await categories.NameExistsAsync(userId, name, excludeId: id, ct))
            throw AlreadyExists(name);

        category.Name = name;
        if (!string.IsNullOrWhiteSpace(req.Icon)) category.Icon = req.Icon.Trim();
        category.Description = req.Description?.Trim();
        await unitOfWork.SaveChangesAsync(ct);
        return ToDto(category);
    }

    public async Task DeleteAsync(int userId, int id, CancellationToken ct)
    {
        var category = await GetOwnedOrThrowAsync(userId, id, includeExpenses: true, ct);
        foreach (var expense in category.Expenses)
            storage.Delete(expense.ImagePath);
        categories.Remove(category); // cascades to expenses
        await unitOfWork.SaveChangesAsync(ct);
    }

    private async Task<ExpenseCategory> GetOwnedOrThrowAsync(int userId, int id, bool includeExpenses, CancellationToken ct) =>
        await categories.GetOwnedAsync(id, userId, includeExpenses, ct)
        ?? throw AppException.NotFound(ErrorCodes.ExpenseCategoryNotFound, $"Expense category #{id} was not found.");

    private static string RequireName(string? name)
    {
        var trimmed = name?.Trim();
        if (string.IsNullOrWhiteSpace(trimmed))
            throw AppException.BadRequest(ErrorCodes.ExpenseCategoryNameRequired, "The expense category name must not be empty.");
        return trimmed;
    }

    private static AppException AlreadyExists(string name) =>
        AppException.Conflict(ErrorCodes.ExpenseCategoryAlreadyExists, $"Expense category '{name}' already exists.");

    private static ExpenseCategoryDto ToDto(ExpenseCategory c) => new(
        c.Id, c.Name, c.Icon, c.Description, c.IsSeeded,
        c.Expenses.Count,
        c.Expenses.Where(e => e.Status != ExpenseStatus.Error).Sum(e => e.Amount),
        c.CreatedAt);
}

/// <summary>Use cases for expenses (manual entry, receipt images, summary, export).</summary>
public class ExpenseService(
    IExpenseCategoryRepository categories,
    IExpenseRepository expenses,
    ExpenseProcessingService processing,
    IImageStorage storage,
    IExcelExporter excel,
    IUnitOfWork unitOfWork)
{
    private static readonly HashSet<string> AllowedExtensions =
        new(StringComparer.OrdinalIgnoreCase) { ".jpg", ".jpeg", ".png", ".webp", ".gif", ".bmp" };

    /// <summary>Lists expenses, optionally filtered by month (yyyy-MM) and/or category.</summary>
    public async Task<List<ExpenseDto>> ListAsync(int userId, string? month, int? categoryId, CancellationToken ct)
    {
        TryParseMonth(month, out var from, out var to);
        var rows = await expenses.ListOwnedAsync(userId, from, to, categoryId, newestFirst: true, ct);
        return rows.Select(ExpenseDto.From).ToList();
    }

    /// <summary>Quick manual expense entry.</summary>
    public async Task<ExpenseDto> CreateManualAsync(int userId, UpsertExpenseRequest req, CancellationToken ct)
    {
        await ValidateAsync(req, userId, ct);
        var expense = new Expense
        {
            UserId = userId,
            CategoryId = req.CategoryId,
            Source = ExpenseSource.Manual,
            Status = ExpenseStatus.Manual
        };
        ApplyManual(expense, req);
        expenses.Add(expense);
        await unitOfWork.SaveChangesAsync(ct);
        await expenses.LoadCategoryAsync(expense, ct);
        return ExpenseDto.From(expense);
    }

    /// <summary>
    /// Directly edits a MANUAL expense. Image-parsed rows are rejected by the
    /// domain rule: re-read the original image to update them.
    /// </summary>
    public async Task<ExpenseDto> UpdateManualAsync(int userId, int id, UpsertExpenseRequest req, CancellationToken ct)
    {
        var expense = await GetOwnedOrThrowAsync(userId, id, includeCategory: true, ct);
        expense.EnsureDirectlyEditable();
        await ValidateAsync(req, userId, ct);

        ApplyManual(expense, req);
        expense.Status = ExpenseStatus.Manual;
        expense.ErrorCode = null;
        expense.ErrorMessage = null;
        await unitOfWork.SaveChangesAsync(ct);
        await expenses.LoadCategoryAsync(expense, ct);
        return ExpenseDto.From(expense);
    }

    public async Task DeleteAsync(int userId, int id, CancellationToken ct)
    {
        var expense = await GetOwnedOrThrowAsync(userId, id, includeCategory: false, ct);
        storage.Delete(expense.ImagePath);
        expenses.Remove(expense);
        await unitOfWork.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Uploads several supermarket/restaurant receipt images into one
    /// category; one image = one expense row, errors reported per image.
    /// </summary>
    public async Task<ExpenseUploadResultDto> UploadAsync(int userId, int categoryId, IReadOnlyList<UploadedFile> files, CancellationToken ct)
    {
        var category = await categories.GetOwnedAsync(categoryId, userId, includeExpenses: false, ct)
            ?? throw AppException.NotFound(
                ErrorCodes.ExpenseCategoryNotFound,
                $"Expense category #{categoryId} was not found. Create or select a category first.");
        if (files.Count == 0)
            throw AppException.BadRequest(ErrorCodes.NoFilesUploaded, "No receipt image was selected.");

        var created = new List<Expense>();
        foreach (var file in files)
        {
            var expense = new Expense
            {
                UserId = userId,
                CategoryId = categoryId,
                Category = category,
                Date = DateOnly.FromDateTime(DateTime.UtcNow),
                Description = $"Expense from image {file.FileName}",
                Amount = 0m,
                Source = ExpenseSource.Image,
                Status = ExpenseStatus.Pending,
                OriginalFileName = file.FileName
            };

            if (!AllowedExtensions.Contains(Path.GetExtension(file.FileName)))
            {
                expense.MarkParseError(
                    ErrorCodes.UnsupportedImageFile,
                    $"File '{file.FileName}' is not a supported image ({string.Join(", ", AllowedExtensions)}). " +
                    "Delete this row and upload a supported image.");
                expenses.Add(expense);
                await unitOfWork.SaveChangesAsync(ct);
                created.Add(expense);
                continue;
            }

            expense.ImagePath = await storage.SaveAsync(userId, "expenses", categoryId, file.FileName, file.Content, ct);
            expenses.Add(expense);
            await unitOfWork.SaveChangesAsync(ct);

            await processing.ParseAndSaveAsync(expense, ct);
            created.Add(expense);
        }

        var dtos = created.Select(ExpenseDto.From).ToList();
        return new ExpenseUploadResultDto(
            dtos,
            dtos.Count(d => d.Status == "parsed"),
            dtos.Count(d => d.Status == "error"));
    }

    /// <summary>Re-reads the original image (the only way to update an image-parsed row).</summary>
    public async Task<ExpenseDto> ReparseAsync(int userId, int id, CancellationToken ct)
    {
        var expense = await GetOwnedOrThrowAsync(userId, id, includeCategory: true, ct);
        if (expense.Source == ExpenseSource.Manual)
            throw AppException.BadRequest(ErrorCodes.ManualRowHasNoImage, "A manually entered expense has no image to re-read. Edit it directly.");
        if (string.IsNullOrEmpty(expense.ImagePath))
            throw AppException.BadRequest(ErrorCodes.RowHasNoValidImage, "This expense has no valid image to re-read. Delete it and upload a supported image.");

        await processing.ParseAndSaveAsync(expense, ct);
        return ExpenseDto.From(expense);
    }

    /// <summary>Totals by category (within the month when given) and by month.</summary>
    public async Task<ExpenseSummaryDto> SummaryAsync(int userId, string? month, CancellationToken ct)
    {
        // Only settled rows count (manual/parsed); pending/error are excluded.
        var all = await expenses.ListOwnedAsync(userId, null, null, null, newestFirst: false, ct);
        var valid = all.Where(e => e.Status is ExpenseStatus.Manual or ExpenseStatus.Parsed).ToList();

        string? monthLabel = null;
        var inMonth = valid;
        if (TryParseMonth(month, out var from, out var to) && from is not null && to is not null)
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

    /// <summary>Exports expenses to Excel, optionally filtered by month/category.</summary>
    public async Task<ExcelFile> ExportExcelAsync(int userId, string? month, int? categoryId, CancellationToken ct)
    {
        TryParseMonth(month, out var from, out var to);
        var rows = await expenses.ListOwnedAsync(userId, from, to, categoryId, newestFirst: false, ct);
        return excel.ExportExpenses(rows, month);
    }

    /// <summary>Resolves the stored image of an owned expense for download.</summary>
    public async Task<string> GetImageFullPathAsync(int userId, int expenseId, CancellationToken ct)
    {
        var expense = await expenses.GetOwnedAsync(expenseId, userId, includeCategory: false, ct);
        if (expense is null || string.IsNullOrEmpty(expense.ImagePath))
            throw AppException.NotFound(ErrorCodes.ImageNotFound, "The expense image was not found.");

        var fullPath = storage.ResolveFullPath(expense.ImagePath);
        if (fullPath is null)
            throw AppException.NotFound(ErrorCodes.ImageNotFound, "The image was not found.");
        if (!File.Exists(fullPath))
            throw AppException.NotFound(ErrorCodes.StoredImageMissing, "The image file no longer exists on the server.");
        return fullPath;
    }

    private async Task<Expense> GetOwnedOrThrowAsync(int userId, int id, bool includeCategory, CancellationToken ct) =>
        await expenses.GetOwnedAsync(id, userId, includeCategory, ct)
        ?? throw AppException.NotFound(ErrorCodes.ExpenseNotFound, $"Expense #{id} was not found.");

    private async Task ValidateAsync(UpsertExpenseRequest req, int userId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.Description))
            throw AppException.BadRequest(ErrorCodes.ExpenseDescriptionRequired, "The expense description must not be empty.");
        if (req.Amount < 0)
            throw AppException.BadRequest(ErrorCodes.AmountNegative, "The amount must not be negative.");
        if (!await categories.ExistsOwnedAsync(req.CategoryId, userId, ct))
            throw AppException.BadRequest(
                ErrorCodes.ExpenseCategoryNotFound,
                $"Expense category #{req.CategoryId} was not found. Create or select a category first.");
    }

    private static void ApplyManual(Expense expense, UpsertExpenseRequest req)
    {
        expense.CategoryId = req.CategoryId;
        expense.Date = req.Date;
        expense.Description = req.Description.Trim();
        expense.Amount = req.Amount;
        expense.Merchant = req.Merchant?.Trim();
        expense.PaymentMethod = req.PaymentMethod?.Trim();
        expense.Note = req.Note?.Trim();
        expense.Currency = string.IsNullOrWhiteSpace(req.Currency) ? expense.Currency : req.Currency.Trim();
    }

    private static bool TryParseMonth(string? month, out DateOnly? from, out DateOnly? to)
    {
        from = null;
        to = null;
        if (string.IsNullOrWhiteSpace(month)) return false;
        if (!DateOnly.TryParseExact(month.Trim() + "-01", "yyyy-MM-dd", out var start)) return false;
        from = start;
        to = start.AddMonths(1);
        return true;
    }
}
