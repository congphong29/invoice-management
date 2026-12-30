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
[Route("api/invoice-types")]
public class InvoiceTypesController(AppDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<List<InvoiceTypeDto>>> GetAll(CancellationToken ct)
    {
        var userId = User.GetUserId();
        var types = await db.InvoiceTypes
            .Where(t => t.UserId == userId)
            .OrderBy(t => t.Name)
            .Select(t => new InvoiceTypeDto(t.Id, t.Name, t.Description, t.Invoices.Count, t.CreatedAt))
            .ToListAsync(ct);
        return Ok(types);
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<InvoiceTypeDto>> GetById(int id, CancellationToken ct)
    {
        var userId = User.GetUserId();
        var type = await db.InvoiceTypes
            .Where(t => t.Id == id && t.UserId == userId)
            .Select(t => new InvoiceTypeDto(t.Id, t.Name, t.Description, t.Invoices.Count, t.CreatedAt))
            .FirstOrDefaultAsync(ct);
        return type is null ? NotFound(new { message = $"Không tìm thấy loại hóa đơn #{id}." }) : Ok(type);
    }

    [HttpPost]
    public async Task<ActionResult<InvoiceTypeDto>> Create(CreateInvoiceTypeRequest req, CancellationToken ct)
    {
        var name = req.Name?.Trim();
        if (string.IsNullOrWhiteSpace(name))
            return BadRequest(new { message = "Tên loại hóa đơn không được để trống." });
        var userId = User.GetUserId();
        if (await db.InvoiceTypes.AnyAsync(t => t.UserId == userId && t.Name == name, ct))
            return Conflict(new { message = $"Loại hóa đơn '{name}' đã tồn tại." });

        var type = new InvoiceType { UserId = userId, Name = name, Description = req.Description?.Trim() };
        db.InvoiceTypes.Add(type);
        await db.SaveChangesAsync(ct);
        return CreatedAtAction(nameof(GetById), new { id = type.Id },
            new InvoiceTypeDto(type.Id, type.Name, type.Description, 0, type.CreatedAt));
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<InvoiceTypeDto>> Update(int id, UpdateInvoiceTypeRequest req, CancellationToken ct)
    {
        var userId = User.GetUserId();
        var type = await db.InvoiceTypes.Include(t => t.Invoices).FirstOrDefaultAsync(t => t.Id == id && t.UserId == userId, ct);
        if (type is null) return NotFound(new { message = $"Không tìm thấy loại hóa đơn #{id}." });

        var name = req.Name?.Trim();
        if (string.IsNullOrWhiteSpace(name))
            return BadRequest(new { message = "Tên loại hóa đơn không được để trống." });
        if (await db.InvoiceTypes.AnyAsync(t => t.UserId == userId && t.Name == name && t.Id != id, ct))
            return Conflict(new { message = $"Loại hóa đơn '{name}' đã tồn tại." });

        type.Name = name;
        type.Description = req.Description?.Trim();
        await db.SaveChangesAsync(ct);
        return Ok(new InvoiceTypeDto(type.Id, type.Name, type.Description, type.Invoices.Count, type.CreatedAt));
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, [FromServices] IWebHostEnvironment env, CancellationToken ct)
    {
        var userId = User.GetUserId();
        var type = await db.InvoiceTypes.Include(t => t.Invoices).FirstOrDefaultAsync(t => t.Id == id && t.UserId == userId, ct);
        if (type is null) return NotFound(new { message = $"Không tìm thấy loại hóa đơn #{id}." });

        // Xóa file ảnh của các hóa đơn thuộc loại này
        foreach (var invoice in type.Invoices)
        {
            if (string.IsNullOrEmpty(invoice.ImagePath)) continue;
            var path = Path.Combine(env.ContentRootPath, "uploads", invoice.ImagePath);
            if (System.IO.File.Exists(path)) System.IO.File.Delete(path);
        }

        db.InvoiceTypes.Remove(type); // cascade xóa Invoice
        await db.SaveChangesAsync(ct);
        return NoContent();
    }
}
