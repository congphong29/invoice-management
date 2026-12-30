using ClosedXML.Excel;
using InvoiceApp.Api.Data;
using InvoiceApp.Api.Dtos;
using InvoiceApp.Api.Models;
using InvoiceApp.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace InvoiceApp.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/expenses")]
public class ExpensesController(AppDbContext db, ExpenseProcessingService processing) : ControllerBase
{
    private static readonly HashSet<string> AllowedExtensions =
        new(StringComparer.OrdinalIgnoreCase) { ".jpg", ".jpeg", ".png", ".webp", ".gif", ".bmp" };

    /// <summary>Danh sách khoản chi, lọc theo tháng (yyyy-MM) và/hoặc danh mục.</summary>
    [HttpGet]
    public async Task<ActionResult<List<ExpenseDto>>> GetAll(
        [FromQuery] string? month, [FromQuery] int? categoryId, CancellationToken ct)
    {
        var userId = User.GetUserId();
        var query = db.Expenses.Include(e => e.Category).Where(e => e.UserId == userId);
        if (TryParseMonth(month, out var from, out var to))
            query = query.Where(e => e.Date >= from && e.Date < to);
        if (categoryId.HasValue)
            query = query.Where(e => e.CategoryId == categoryId.Value);

        var expenses = await query
            .OrderByDescending(e => e.Date)
            .ThenByDescending(e => e.CreatedAt)
            .ToListAsync(ct);
        return Ok(expenses.Select(ExpenseDto.From).ToList());
    }

    /// <summary>Nhập tay nhanh một khoản chi.</summary>
    [HttpPost]
    public async Task<ActionResult<ExpenseDto>> CreateManual(UpsertExpenseRequest req, CancellationToken ct)
    {
        var userId = User.GetUserId();
        var error = await ValidateAsync(req, userId, ct);
        if (error is not null) return error;

        var expense = new Expense
        {
            UserId = userId,
            CategoryId = req.CategoryId,
            Date = req.Date,
            Description = req.Description.Trim(),
            Amount = req.Amount,
            Merchant = req.Merchant?.Trim(),
            PaymentMethod = req.PaymentMethod?.Trim(),
            Note = req.Note?.Trim(),
            Currency = string.IsNullOrWhiteSpace(req.Currency) ? "VND" : req.Currency.Trim(),
            Source = ExpenseSource.Manual,
            Status = ExpenseStatus.Manual
        };
        db.Expenses.Add(expense);
        await db.SaveChangesAsync(ct);
        await db.Entry(expense).Reference(e => e.Category).LoadAsync(ct);
        return CreatedAtAction(nameof(GetAll), new { }, ExpenseDto.From(expense));
    }

    /// <summary>
    /// Sửa trực tiếp khoản chi NHẬP TAY. Khoản parse từ hình ảnh bị từ chối:
    /// muốn cập nhật phải đọc lại hình ảnh (POST /api/expenses/{id}/reparse).
    /// </summary>
    [HttpPut("{id:int}")]
    public async Task<ActionResult<ExpenseDto>> Update(int id, UpsertExpenseRequest req, CancellationToken ct)
    {
        var userId = User.GetUserId();
        var expense = await db.Expenses.Include(e => e.Category)
            .FirstOrDefaultAsync(e => e.Id == id && e.UserId == userId, ct);
        if (expense is null) return NotFound(new { message = $"Không tìm thấy khoản chi #{id}." });
        if (expense.Source == ExpenseSource.Image)
            return Conflict(new
            {
                code = "IMAGE_PARSED_READ_ONLY",
                message = "Khoản chi này được parse từ hình ảnh nên không sửa tay trực tiếp được. " +
                          "Hãy bấm 'Đọc lại hình ảnh' để cập nhật dữ liệu từ ảnh gốc."
            });

        var error = await ValidateAsync(req, userId, ct);
        if (error is not null) return error;

        expense.CategoryId = req.CategoryId;
        expense.Date = req.Date;
        expense.Description = req.Description.Trim();
        expense.Amount = req.Amount;
        expense.Merchant = req.Merchant?.Trim();
        expense.PaymentMethod = req.PaymentMethod?.Trim();
        expense.Note = req.Note?.Trim();
        if (!string.IsNullOrWhiteSpace(req.Currency)) expense.Currency = req.Currency.Trim();

        expense.Status = ExpenseStatus.Manual;
        expense.ErrorMessage = null;

        await db.SaveChangesAsync(ct);
        await db.Entry(expense).Reference(e => e.Category).LoadAsync(ct);
        return Ok(ExpenseDto.From(expense));
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        var userId = User.GetUserId();
        var expense = await db.Expenses.FirstOrDefaultAsync(e => e.Id == id && e.UserId == userId, ct);
        if (expense is null) return NotFound(new { message = $"Không tìm thấy khoản chi #{id}." });

        if (!string.IsNullOrEmpty(expense.ImagePath))
        {
            var path = Path.Combine(processing.UploadsRoot, expense.ImagePath);
            if (System.IO.File.Exists(path)) System.IO.File.Delete(path);
        }

        db.Expenses.Remove(expense);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    /// <summary>
    /// Upload nhiều ảnh hóa đơn siêu thị/nhà hàng vào 1 danh mục;
    /// mỗi ảnh = 1 dòng chi, parse ngay, lỗi báo theo từng ảnh.
    /// </summary>
    [HttpPost("upload")]
    [RequestSizeLimit(50 * 1024 * 1024)]
    public async Task<ActionResult<ExpenseUploadResultDto>> Upload(
        [FromForm] int categoryId, List<IFormFile> files, CancellationToken ct)
    {
        var userId = User.GetUserId();
        var category = await db.ExpenseCategories
            .FirstOrDefaultAsync(c => c.Id == categoryId && c.UserId == userId, ct);
        if (category is null)
            return NotFound(new { message = $"Không tìm thấy danh mục chi tiêu #{categoryId}. Hãy tạo/chọn danh mục trước." });
        if (files is null || files.Count == 0)
            return BadRequest(new { message = "Chưa chọn ảnh hóa đơn nào." });

        var dir = Path.Combine(processing.UploadsRoot, userId.ToString(), "expenses", categoryId.ToString());
        Directory.CreateDirectory(dir);

        var created = new List<Expense>();
        foreach (var file in files)
        {
            var ext = Path.GetExtension(file.FileName);
            var expense = new Expense
            {
                UserId = userId,
                CategoryId = categoryId,
                Category = category,
                Date = DateOnly.FromDateTime(DateTime.UtcNow),
                Description = $"Chi tiêu từ ảnh {file.FileName}",
                Amount = 0m,
                Source = ExpenseSource.Image,
                Status = ExpenseStatus.Pending,
                OriginalFileName = file.FileName
            };

            if (!AllowedExtensions.Contains(ext))
            {
                expense.Status = ExpenseStatus.Error;
                expense.ErrorMessage =
                    $"File '{file.FileName}' không phải ảnh hỗ trợ ({string.Join(", ", AllowedExtensions)}). " +
                    "Hãy xóa dòng này và upload lại ảnh đúng định dạng.";
                db.Expenses.Add(expense);
                await db.SaveChangesAsync(ct);
                created.Add(expense);
                continue;
            }

            var storedName = $"{DateTime.UtcNow:yyyyMMddHHmmss}_{Guid.NewGuid():N}{ext.ToLowerInvariant()}";
            var fullPath = Path.Combine(dir, storedName);
            await using (var stream = System.IO.File.Create(fullPath))
            {
                await file.CopyToAsync(stream, ct);
            }

            expense.ImagePath = $"{userId}/expenses/{categoryId}/{storedName}";
            db.Expenses.Add(expense);
            await db.SaveChangesAsync(ct);

            await processing.ParseAndSaveAsync(expense, ct);
            created.Add(expense);
        }

        var dtos = created.Select(ExpenseDto.From).ToList();
        return Ok(new ExpenseUploadResultDto(
            dtos,
            dtos.Count(d => d.Status == "parsed"),
            dtos.Count(d => d.Status == "error")));
    }

    /// <summary>Đọc lại hình ảnh gốc để cập nhật dữ liệu (cách duy nhất sửa khoản parse từ ảnh).</summary>
    [HttpPost("{id:int}/reparse")]
    [HttpPost("{id:int}/retry")]
    public async Task<ActionResult<ExpenseDto>> Retry(int id, CancellationToken ct)
    {
        var userId = User.GetUserId();
        var expense = await db.Expenses.Include(e => e.Category)
            .FirstOrDefaultAsync(e => e.Id == id && e.UserId == userId, ct);
        if (expense is null) return NotFound(new { message = $"Không tìm thấy khoản chi #{id}." });
        if (expense.Source == ExpenseSource.Manual)
            return BadRequest(new { message = "Khoản chi nhập tay không có hình ảnh để đọc lại. Hãy sửa trực tiếp." });
        if (string.IsNullOrEmpty(expense.ImagePath))
            return BadRequest(new { message = "Khoản chi này không có ảnh hợp lệ để đọc lại. Hãy xóa và upload lại ảnh đúng định dạng." });

        await processing.ParseAndSaveAsync(expense, ct);
        return Ok(ExpenseDto.From(expense));
    }

    /// <summary>Tổng chi theo danh mục (trong tháng nếu có) + theo tháng.</summary>
    [HttpGet("summary")]
    public async Task<ActionResult<ExpenseSummaryDto>> Summary([FromQuery] string? month, CancellationToken ct)
    {
        // Chỉ tính khoản chi đã xử lý xong (manual/parsed), bỏ qua pending/error
        var userId = User.GetUserId();
        var valid = db.Expenses
            .Where(e => e.UserId == userId &&
                        (e.Status == ExpenseStatus.Manual || e.Status == ExpenseStatus.Parsed));

        var inMonth = valid;
        string? monthLabel = null;
        if (TryParseMonth(month, out var from, out var to))
        {
            inMonth = valid.Where(e => e.Date >= from && e.Date < to);
            monthLabel = month;
        }

        // Cộng tiền trong bộ nhớ (SQLite lưu decimal dạng TEXT).
        var inMonthRows = await inMonth
            .Select(e => new { e.CategoryId, CategoryName = e.Category!.Name, e.Category.Icon, e.Amount })
            .ToListAsync(ct);
        var byCategory = inMonthRows
            .GroupBy(e => new { e.CategoryId, e.CategoryName, e.Icon })
            .Select(g => new ExpenseCategorySummaryDto(
                g.Key.CategoryId, g.Key.CategoryName, g.Key.Icon, g.Count(), g.Sum(e => e.Amount)))
            .OrderByDescending(x => x.TotalAmount)
            .ToList();

        var allValid = await valid.Select(e => new { e.Date, e.Amount }).ToListAsync(ct);
        var byMonth = allValid
            .GroupBy(e => e.Date.ToString("yyyy-MM"))
            .OrderByDescending(g => g.Key)
            .Select(g => new ExpenseMonthSummaryDto(g.Key, g.Count(), g.Sum(e => e.Amount)))
            .ToList();

        return Ok(new ExpenseSummaryDto(
            monthLabel,
            byCategory.Sum(x => x.Count),
            byCategory.Sum(x => x.TotalAmount),
            byCategory,
            byMonth));
    }

    /// <summary>Xuất Excel chi tiêu, lọc theo tháng/danh mục nếu có.</summary>
    [HttpGet("export-excel")]
    public async Task<IActionResult> ExportExcel(
        [FromQuery] string? month, [FromQuery] int? categoryId, CancellationToken ct)
    {
        var userId = User.GetUserId();
        var query = db.Expenses.Include(e => e.Category).Where(e => e.UserId == userId);
        if (TryParseMonth(month, out var from, out var to))
            query = query.Where(e => e.Date >= from && e.Date < to);
        if (categoryId.HasValue)
            query = query.Where(e => e.CategoryId == categoryId.Value);

        var expenses = await query
            .OrderBy(e => e.Date).ThenBy(e => e.CreatedAt)
            .ToListAsync(ct);

        using var workbook = new XLWorkbook();
        var ws = workbook.Worksheets.Add("Chi tiêu");

        var headers = new[]
        {
            "STT", "Ngày", "Danh mục", "Mô tả", "Số tiền", "Tiền tệ", "Nơi chi",
            "Phương thức thanh toán", "Ghi chú", "Nguồn", "Trạng thái", "File ảnh", "Lỗi parse"
        };
        for (var c = 0; c < headers.Length; c++)
        {
            var cell = ws.Cell(1, c + 1);
            cell.Value = headers[c];
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.LightGray;
        }

        for (var r = 0; r < expenses.Count; r++)
        {
            var e = expenses[r];
            var row = r + 2;
            ws.Cell(row, 1).Value = r + 1;
            ws.Cell(row, 2).Value = e.Date.ToDateTime(TimeOnly.MinValue);
            ws.Cell(row, 2).Style.DateFormat.Format = "yyyy-MM-dd";
            ws.Cell(row, 3).Value = e.Category?.Name;
            ws.Cell(row, 4).Value = e.Description;
            ws.Cell(row, 5).Value = e.Amount;
            ws.Cell(row, 5).Style.NumberFormat.Format = "#,##0";
            ws.Cell(row, 6).Value = e.Currency;
            ws.Cell(row, 7).Value = e.Merchant;
            ws.Cell(row, 8).Value = e.PaymentMethod;
            ws.Cell(row, 9).Value = e.Note;
            ws.Cell(row, 10).Value = e.Source == ExpenseSource.Image ? "Hình ảnh" : "Nhập tay";
            ws.Cell(row, 11).Value = e.Status.ToString();
            ws.Cell(row, 12).Value = e.OriginalFileName;
            ws.Cell(row, 13).Value = e.ErrorMessage;
        }

        var totalRow = expenses.Count + 2;
        ws.Cell(totalRow, 4).Value = "Tổng cộng (không tính dòng lỗi)";
        ws.Cell(totalRow, 4).Style.Font.Bold = true;
        ws.Cell(totalRow, 5).Value = expenses
            .Where(e => e.Status != ExpenseStatus.Error)
            .Sum(e => e.Amount);
        ws.Cell(totalRow, 5).Style.Font.Bold = true;
        ws.Cell(totalRow, 5).Style.NumberFormat.Format = "#,##0";

        ws.Columns().AdjustToContents();
        ws.SheetView.FreezeRows(1);

        using var ms = new MemoryStream();
        workbook.SaveAs(ms);
        var suffix = string.IsNullOrWhiteSpace(month) ? DateTime.UtcNow.ToString("yyyyMMdd") : month;
        return File(ms.ToArray(),
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            $"chi-tieu-{suffix}.xlsx");
    }

    private async Task<ActionResult?> ValidateAsync(UpsertExpenseRequest req, int userId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.Description))
            return BadRequest(new { message = "Mô tả khoản chi không được để trống." });
        if (req.Amount < 0)
            return BadRequest(new { message = "Số tiền không được âm." });
        if (!await db.ExpenseCategories.AnyAsync(c => c.Id == req.CategoryId && c.UserId == userId, ct))
            return BadRequest(new { message = $"Không tìm thấy danh mục chi tiêu #{req.CategoryId}. Hãy tạo/chọn danh mục trước." });
        return null;
    }

    private static bool TryParseMonth(string? month, out DateOnly from, out DateOnly to)
    {
        from = default;
        to = default;
        if (string.IsNullOrWhiteSpace(month)) return false;
        if (!DateOnly.TryParseExact(month.Trim() + "-01", "yyyy-MM-dd", out from)) return false;
        to = from.AddMonths(1);
        return true;
    }
}
