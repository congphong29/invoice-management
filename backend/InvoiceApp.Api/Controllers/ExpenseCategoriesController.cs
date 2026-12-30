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
[Route("api/expense-categories")]
public class ExpenseCategoriesController(AppDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<List<ExpenseCategoryDto>>> GetAll(CancellationToken ct)
    {
        // Cộng tiền trong bộ nhớ: SQLite lưu decimal dạng TEXT nên Sum phía
        // server không đáng tin cậy với EF Core.
        var userId = User.GetUserId();
        var categories = await db.ExpenseCategories
            .Where(c => c.UserId == userId)
            .Include(c => c.Expenses)
            .OrderBy(c => c.Id)
            .ToListAsync(ct);
        return Ok(categories.Select(ToDto).ToList());
    }

    private static ExpenseCategoryDto ToDto(ExpenseCategory c) => new(
        c.Id, c.Name, c.Icon, c.Description, c.IsSeeded,
        c.Expenses.Count,
        c.Expenses.Where(e => e.Status != ExpenseStatus.Error).Sum(e => e.Amount),
        c.CreatedAt);

    [HttpGet("{id:int}")]
    public async Task<ActionResult<ExpenseCategoryDto>> GetById(int id, CancellationToken ct)
    {
        var userId = User.GetUserId();
        var entity = await db.ExpenseCategories
            .Include(c => c.Expenses)
            .FirstOrDefaultAsync(c => c.Id == id && c.UserId == userId, ct);
        var category = entity is null ? null : ToDto(entity);
        return category is null
            ? NotFound(new { message = $"Không tìm thấy danh mục chi tiêu #{id}." })
            : Ok(category);
    }

    [HttpPost]
    public async Task<ActionResult<ExpenseCategoryDto>> Create(CreateExpenseCategoryRequest req, CancellationToken ct)
    {
        var name = req.Name?.Trim();
        if (string.IsNullOrWhiteSpace(name))
            return BadRequest(new { message = "Tên danh mục chi tiêu không được để trống." });
        var userId = User.GetUserId();
        if (await db.ExpenseCategories.AnyAsync(c => c.UserId == userId && c.Name == name, ct))
            return Conflict(new { message = $"Danh mục chi tiêu '{name}' đã tồn tại." });

        var category = new ExpenseCategory
        {
            UserId = userId,
            Name = name,
            Icon = string.IsNullOrWhiteSpace(req.Icon) ? "🧾" : req.Icon.Trim(),
            Description = req.Description?.Trim(),
            IsSeeded = false
        };
        db.ExpenseCategories.Add(category);
        await db.SaveChangesAsync(ct);
        return CreatedAtAction(nameof(GetById), new { id = category.Id },
            new ExpenseCategoryDto(category.Id, category.Name, category.Icon, category.Description,
                category.IsSeeded, 0, 0m, category.CreatedAt));
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<ExpenseCategoryDto>> Update(int id, UpdateExpenseCategoryRequest req, CancellationToken ct)
    {
        var userId = User.GetUserId();
        var category = await db.ExpenseCategories.Include(c => c.Expenses)
            .FirstOrDefaultAsync(c => c.Id == id && c.UserId == userId, ct);
        if (category is null) return NotFound(new { message = $"Không tìm thấy danh mục chi tiêu #{id}." });

        var name = req.Name?.Trim();
        if (string.IsNullOrWhiteSpace(name))
            return BadRequest(new { message = "Tên danh mục chi tiêu không được để trống." });
        if (await db.ExpenseCategories.AnyAsync(c => c.UserId == userId && c.Name == name && c.Id != id, ct))
            return Conflict(new { message = $"Danh mục chi tiêu '{name}' đã tồn tại." });

        category.Name = name;
        if (!string.IsNullOrWhiteSpace(req.Icon)) category.Icon = req.Icon.Trim();
        category.Description = req.Description?.Trim();
        await db.SaveChangesAsync(ct);
        return Ok(new ExpenseCategoryDto(category.Id, category.Name, category.Icon, category.Description,
            category.IsSeeded, category.Expenses.Count,
            category.Expenses.Where(e => e.Status != ExpenseStatus.Error).Sum(e => e.Amount),
            category.CreatedAt));
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, [FromServices] IWebHostEnvironment env, CancellationToken ct)
    {
        var userId = User.GetUserId();
        var category = await db.ExpenseCategories.Include(c => c.Expenses)
            .FirstOrDefaultAsync(c => c.Id == id && c.UserId == userId, ct);
        if (category is null) return NotFound(new { message = $"Không tìm thấy danh mục chi tiêu #{id}." });

        foreach (var expense in category.Expenses)
        {
            if (string.IsNullOrEmpty(expense.ImagePath)) continue;
            var path = Path.Combine(env.ContentRootPath, "uploads", expense.ImagePath);
            if (System.IO.File.Exists(path)) System.IO.File.Delete(path);
        }

        db.ExpenseCategories.Remove(category); // cascade xóa Expense
        await db.SaveChangesAsync(ct);
        return NoContent();
    }
}
