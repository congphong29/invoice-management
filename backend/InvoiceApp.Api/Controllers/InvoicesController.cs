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
[Route("api/invoice-types/{typeId:int}/invoices")]
public class InvoicesController(AppDbContext db, InvoiceProcessingService processing) : ControllerBase
{
    private static readonly HashSet<string> AllowedExtensions =
        new(StringComparer.OrdinalIgnoreCase) { ".jpg", ".jpeg", ".png", ".webp", ".gif", ".bmp" };

    [HttpGet]
    public async Task<ActionResult<List<InvoiceDto>>> GetByType(int typeId, CancellationToken ct)
    {
        var userId = User.GetUserId();
        if (!await db.InvoiceTypes.AnyAsync(t => t.Id == typeId && t.UserId == userId, ct))
            return NotFound(new { message = $"Không tìm thấy loại hóa đơn #{typeId}." });

        var invoices = await db.Invoices
            .Where(i => i.InvoiceTypeId == typeId && i.UserId == userId)
            .OrderByDescending(i => i.CreatedAt)
            .ToListAsync(ct);
        return Ok(invoices.Select(InvoiceDto.From).ToList());
    }

    /// <summary>Upload nhiều ảnh cùng lúc; mỗi ảnh = 1 dòng, parse ngay, lỗi báo theo từng ảnh.</summary>
    [HttpPost]
    [RequestSizeLimit(50 * 1024 * 1024)]
    public async Task<ActionResult<UploadResultDto>> Upload(int typeId, List<IFormFile> files, CancellationToken ct)
    {
        var userId = User.GetUserId();
        if (!await db.InvoiceTypes.AnyAsync(t => t.Id == typeId && t.UserId == userId, ct))
            return NotFound(new { message = $"Không tìm thấy loại hóa đơn #{typeId}." });
        if (files is null || files.Count == 0)
            return BadRequest(new { message = "Chưa chọn ảnh hóa đơn nào." });

        var typeDir = Path.Combine(processing.UploadsRoot, userId.ToString(), "invoices", typeId.ToString());
        Directory.CreateDirectory(typeDir);

        var created = new List<Invoice>();
        foreach (var file in files)
        {
            var ext = Path.GetExtension(file.FileName);
            var invoice = new Invoice
            {
                UserId = userId,
                InvoiceTypeId = typeId,
                Source = InvoiceSource.Image,
                OriginalFileName = file.FileName,
                Status = InvoiceStatus.Pending
            };

            if (!AllowedExtensions.Contains(ext))
            {
                invoice.ImagePath = null;
                invoice.Status = InvoiceStatus.Error;
                invoice.ErrorMessage = $"File '{file.FileName}' không phải ảnh hỗ trợ ({string.Join(", ", AllowedExtensions)}).";
                db.Invoices.Add(invoice);
                await db.SaveChangesAsync(ct);
                created.Add(invoice);
                continue;
            }

            var storedName = $"{DateTime.UtcNow:yyyyMMddHHmmss}_{Guid.NewGuid():N}{ext.ToLowerInvariant()}";
            var fullPath = Path.Combine(typeDir, storedName);
            await using (var stream = System.IO.File.Create(fullPath))
            {
                await file.CopyToAsync(stream, ct);
            }

            invoice.ImagePath = $"{userId}/invoices/{typeId}/{storedName}";
            db.Invoices.Add(invoice);
            await db.SaveChangesAsync(ct);

            await processing.ParseAndSaveAsync(invoice, ct);
            created.Add(invoice);
        }

        var dtos = created.Select(InvoiceDto.From).ToList();
        return Ok(new UploadResultDto(
            dtos,
            dtos.Count(d => d.Status == "parsed"),
            dtos.Count(d => d.Status == "error")));
    }

    /// <summary>Nhập tay một hóa đơn (không có ảnh). Dòng nhập tay sửa trực tiếp được.</summary>
    [HttpPost("manual")]
    public async Task<ActionResult<InvoiceDto>> CreateManual(int typeId, UpsertManualInvoiceRequest req, CancellationToken ct)
    {
        var userId = User.GetUserId();
        if (!await db.InvoiceTypes.AnyAsync(t => t.Id == typeId && t.UserId == userId, ct))
            return NotFound(new { message = $"Không tìm thấy loại hóa đơn #{typeId}." });
        var error = ValidateManual(req);
        if (error is not null) return error;

        var invoice = new Invoice
        {
            UserId = userId,
            InvoiceTypeId = typeId,
            Source = InvoiceSource.Manual,
            Status = InvoiceStatus.Manual
        };
        ApplyManual(invoice, req);
        db.Invoices.Add(invoice);
        await db.SaveChangesAsync(ct);
        return CreatedAtAction(nameof(GetByType), new { typeId }, InvoiceDto.From(invoice));
    }

    /// <summary>
    /// Sửa trực tiếp hóa đơn NHẬP TAY. Dòng parse từ hình ảnh bị từ chối:
    /// muốn cập nhật phải đọc lại hình ảnh (POST .../reparse).
    /// </summary>
    [HttpPut("{invoiceId:int}")]
    public async Task<ActionResult<InvoiceDto>> UpdateManual(int typeId, int invoiceId, UpsertManualInvoiceRequest req, CancellationToken ct)
    {
        var userId = User.GetUserId();
        var invoice = await db.Invoices
            .FirstOrDefaultAsync(i => i.Id == invoiceId && i.InvoiceTypeId == typeId && i.UserId == userId, ct);
        if (invoice is null)
            return NotFound(new { message = $"Không tìm thấy hóa đơn #{invoiceId} trong loại #{typeId}." });
        if (invoice.Source == InvoiceSource.Image)
            return Conflict(new
            {
                code = "IMAGE_PARSED_READ_ONLY",
                message = "Hóa đơn này được parse từ hình ảnh nên không sửa tay trực tiếp được. " +
                          "Hãy bấm 'Đọc lại hình ảnh' để cập nhật dữ liệu từ ảnh gốc."
            });
        var error = ValidateManual(req);
        if (error is not null) return error;

        ApplyManual(invoice, req);
        await db.SaveChangesAsync(ct);
        return Ok(InvoiceDto.From(invoice));
    }

    private ActionResult? ValidateManual(UpsertManualInvoiceRequest req)
    {
        if (req.SubTotal < 0 || req.TaxAmount < 0 || req.TotalAmount < 0 || req.ExtraFee < 0)
            return BadRequest(new { message = "Số tiền không được âm." });
        return null;
    }

    private static void ApplyManual(Invoice invoice, UpsertManualInvoiceRequest req)
    {
        invoice.Vendor = req.Vendor?.Trim();
        invoice.InvoiceNumber = req.InvoiceNumber?.Trim();
        invoice.InvoiceDate = req.InvoiceDate;
        invoice.SubTotal = req.SubTotal;
        invoice.TaxAmount = req.TaxAmount;
        invoice.TotalAmount = req.TotalAmount;
        invoice.ExtraFee = req.ExtraFee;
        invoice.ExtraFeeNote = req.ExtraFeeNote?.Trim();
        invoice.Currency = string.IsNullOrWhiteSpace(req.Currency) ? "VND" : req.Currency.Trim();
    }

    /// <summary>
    /// Cập nhật "Chi phí thêm" nhập tay. Áp dụng cho MỌI hóa đơn (mọi loại,
    /// nhập tay hay parse từ ảnh) và sửa trực tiếp được — đây là trường nhập
    /// tay, không phải dữ liệu parse. Tổng = tổng gốc + chi phí thêm.
    /// </summary>
    [HttpPatch("{invoiceId:int}/extra-fee")]
    public async Task<ActionResult<InvoiceDto>> UpdateExtraFee(
        int typeId, int invoiceId, UpdateExtraFeeRequest req, CancellationToken ct)
    {
        var userId = User.GetUserId();
        var invoice = await db.Invoices
            .FirstOrDefaultAsync(i => i.Id == invoiceId && i.InvoiceTypeId == typeId && i.UserId == userId, ct);
        if (invoice is null)
            return NotFound(new { message = $"Không tìm thấy hóa đơn #{invoiceId} trong loại #{typeId}." });
        if (req.ExtraFee < 0)
            return BadRequest(new { message = "Chi phí thêm không được âm." });

        invoice.ExtraFee = req.ExtraFee;
        invoice.ExtraFeeNote = req.ExtraFeeNote?.Trim();
        await db.SaveChangesAsync(ct);
        return Ok(InvoiceDto.From(invoice));
    }

    /// <summary>Đọc lại hình ảnh gốc để cập nhật dữ liệu (cách duy nhất sửa dòng parse từ ảnh).</summary>
    [HttpPost("{invoiceId:int}/reparse")]
    [HttpPost("{invoiceId:int}/retry")]
    public async Task<ActionResult<InvoiceDto>> Retry(int typeId, int invoiceId, CancellationToken ct)
    {
        var userId = User.GetUserId();
        var invoice = await db.Invoices
            .FirstOrDefaultAsync(i => i.Id == invoiceId && i.InvoiceTypeId == typeId && i.UserId == userId, ct);
        if (invoice is null)
            return NotFound(new { message = $"Không tìm thấy hóa đơn #{invoiceId} trong loại #{typeId}." });
        if (invoice.Source == InvoiceSource.Manual)
            return BadRequest(new { message = "Hóa đơn nhập tay không có hình ảnh để đọc lại. Hãy sửa trực tiếp." });
        if (string.IsNullOrEmpty(invoice.ImagePath))
            return BadRequest(new { message = "Hóa đơn này không có ảnh hợp lệ để đọc lại. Hãy xóa và upload lại ảnh đúng định dạng." });

        await processing.ParseAndSaveAsync(invoice, ct);
        return Ok(InvoiceDto.From(invoice));
    }

    [HttpDelete("{invoiceId:int}")]
    public async Task<IActionResult> Delete(int typeId, int invoiceId, CancellationToken ct)
    {
        var userId = User.GetUserId();
        var invoice = await db.Invoices
            .FirstOrDefaultAsync(i => i.Id == invoiceId && i.InvoiceTypeId == typeId && i.UserId == userId, ct);
        if (invoice is null)
            return NotFound(new { message = $"Không tìm thấy hóa đơn #{invoiceId} trong loại #{typeId}." });

        if (!string.IsNullOrEmpty(invoice.ImagePath))
        {
            var path = Path.Combine(processing.UploadsRoot, invoice.ImagePath);
            if (System.IO.File.Exists(path)) System.IO.File.Delete(path);
        }

        db.Invoices.Remove(invoice);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    /// <summary>Xuất Excel (.xlsx) cho 1 loại hóa đơn: mỗi hình = 1 dòng.</summary>
    [HttpGet("export-excel")]
    public async Task<IActionResult> ExportExcel(int typeId, CancellationToken ct)
    {
        var userId = User.GetUserId();
        var type = await db.InvoiceTypes.FirstOrDefaultAsync(t => t.Id == typeId && t.UserId == userId, ct);
        if (type is null)
            return NotFound(new { message = $"Không tìm thấy loại hóa đơn #{typeId}." });

        var invoices = await db.Invoices
            .Where(i => i.InvoiceTypeId == typeId && i.UserId == userId)
            .OrderBy(i => i.CreatedAt)
            .ToListAsync(ct);

        using var workbook = new XLWorkbook();
        var sheetName = SanitizeSheetName(type.Name);
        var ws = workbook.Worksheets.Add(sheetName);

        var headers = new[]
        {
            "STT", "File ảnh", "Trạng thái", "Nhà cung cấp", "Số hóa đơn", "Ngày hóa đơn",
            "Tiền trước thuế", "Tiền thuế", "Tổng tiền", "Chi phí thêm", "Ghi chú chi phí thêm",
            "Tổng gồm chi phí thêm", "Tiền tệ", "Lỗi parse", "Ngày upload"
        };
        for (var c = 0; c < headers.Length; c++)
        {
            var cell = ws.Cell(1, c + 1);
            cell.Value = headers[c];
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.LightGray;
        }

        for (var r = 0; r < invoices.Count; r++)
        {
            var inv = invoices[r];
            var row = r + 2;
            ws.Cell(row, 1).Value = r + 1;
            ws.Cell(row, 2).Value = inv.Source == InvoiceSource.Manual ? "(nhập tay)" : inv.OriginalFileName;
            ws.Cell(row, 3).Value = inv.Status.ToString();
            ws.Cell(row, 4).Value = inv.Vendor;
            ws.Cell(row, 5).Value = inv.InvoiceNumber;
            if (inv.InvoiceDate.HasValue)
            {
                ws.Cell(row, 6).Value = inv.InvoiceDate.Value.ToDateTime(TimeOnly.MinValue);
                ws.Cell(row, 6).Style.DateFormat.Format = "yyyy-MM-dd";
            }
            if (inv.SubTotal.HasValue) ws.Cell(row, 7).Value = inv.SubTotal.Value;
            if (inv.TaxAmount.HasValue) ws.Cell(row, 8).Value = inv.TaxAmount.Value;
            if (inv.TotalAmount.HasValue) ws.Cell(row, 9).Value = inv.TotalAmount.Value;
            if (inv.ExtraFee.HasValue) ws.Cell(row, 10).Value = inv.ExtraFee.Value;
            ws.Cell(row, 11).Value = inv.ExtraFeeNote;
            if (inv.GrandTotal.HasValue) ws.Cell(row, 12).Value = inv.GrandTotal.Value;
            foreach (var col in new[] { 7, 8, 9, 10, 12 })
                ws.Cell(row, col).Style.NumberFormat.Format = "#,##0";
            ws.Cell(row, 13).Value = inv.Currency;
            ws.Cell(row, 14).Value = inv.ErrorMessage;
            ws.Cell(row, 15).Value = inv.CreatedAt;
            ws.Cell(row, 15).Style.DateFormat.Format = "yyyy-MM-dd HH:mm";
        }

        ws.Columns().AdjustToContents();
        ws.SheetView.FreezeRows(1);

        using var ms = new MemoryStream();
        workbook.SaveAs(ms);
        var fileName = $"hoa-don-{SanitizeFileName(type.Name)}-{DateTime.UtcNow:yyyyMMdd}.xlsx";
        return File(ms.ToArray(),
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            fileName);
    }

    private static string SanitizeSheetName(string name)
    {
        foreach (var ch in new[] { '\\', '/', '?', '*', '[', ']', ':' })
            name = name.Replace(ch, '-');
        return name.Length > 31 ? name[..31] : name;
    }

    private static string SanitizeFileName(string name)
    {
        foreach (var ch in Path.GetInvalidFileNameChars())
            name = name.Replace(ch, '-');
        return name.Replace(' ', '-').ToLowerInvariant();
    }
}
