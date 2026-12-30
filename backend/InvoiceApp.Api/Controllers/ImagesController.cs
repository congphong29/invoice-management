using InvoiceApp.Api.Data;
using InvoiceApp.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace InvoiceApp.Api.Controllers;

/// <summary>
/// Tải ảnh hóa đơn/chi tiêu: bắt buộc đăng nhập và chỉ chủ sở hữu mới xem được.
/// (Trước đây ảnh nằm ở static /uploads công khai — đã bỏ.)
/// </summary>
[ApiController]
[Authorize]
public class ImagesController(AppDbContext db, IWebHostEnvironment env) : ControllerBase
{
    [HttpGet("api/invoices/{id:int}/image")]
    public async Task<IActionResult> InvoiceImage(int id, CancellationToken ct)
    {
        var userId = User.GetUserId();
        var invoice = await db.Invoices
            .FirstOrDefaultAsync(i => i.Id == id && i.UserId == userId, ct);
        if (invoice is null || string.IsNullOrEmpty(invoice.ImagePath))
            return NotFound(new { message = "Không tìm thấy ảnh hóa đơn." });
        return Serve(invoice.ImagePath);
    }

    [HttpGet("api/expenses/{id:int}/image")]
    public async Task<IActionResult> ExpenseImage(int id, CancellationToken ct)
    {
        var userId = User.GetUserId();
        var expense = await db.Expenses
            .FirstOrDefaultAsync(e => e.Id == id && e.UserId == userId, ct);
        if (expense is null || string.IsNullOrEmpty(expense.ImagePath))
            return NotFound(new { message = "Không tìm thấy ảnh khoản chi." });
        return Serve(expense.ImagePath);
    }

    private IActionResult Serve(string relativePath)
    {
        var uploadsRoot = Path.GetFullPath(Path.Combine(env.ContentRootPath, "uploads"));
        var fullPath = Path.GetFullPath(Path.Combine(uploadsRoot, relativePath));
        // Chặn path traversal ra ngoài thư mục uploads
        if (!fullPath.StartsWith(uploadsRoot + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            return NotFound(new { message = "Không tìm thấy ảnh." });
        if (!System.IO.File.Exists(fullPath))
            return NotFound(new { message = "File ảnh không còn trên server." });

        var contentType = Path.GetExtension(fullPath).ToLowerInvariant() switch
        {
            ".jpg" or ".jpeg" => "image/jpeg",
            ".png" => "image/png",
            ".webp" => "image/webp",
            ".gif" => "image/gif",
            ".bmp" => "image/bmp",
            _ => "application/octet-stream"
        };
        return PhysicalFile(fullPath, contentType);
    }
}
