using InvoiceApp.Application.Dtos;
using InvoiceApp.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace InvoiceApp.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/invoice-types/{typeId:int}/invoices")]
public class InvoicesController(IInvoiceService invoices) : ControllerBase
{
    private const string XlsxContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    [HttpGet]
    public async Task<ActionResult<List<InvoiceDto>>> GetByType(int typeId, CancellationToken ct) =>
        Ok(await invoices.ListByTypeAsync(User.GetUserId(), typeId, ct));

    /// <summary>Uploads several images at once; one image = one row, parsed immediately, errors reported per image.</summary>
    [HttpPost]
    [RequestSizeLimit(50 * 1024 * 1024)]
    public async Task<ActionResult<UploadResultDto>> Upload(int typeId, List<IFormFile> files, CancellationToken ct)
    {
        var uploads = UploadedFileAdapter.FromFormFiles(files);
        try
        {
            return Ok(await invoices.UploadAsync(User.GetUserId(), typeId, uploads, ct));
        }
        finally
        {
            UploadedFileAdapter.DisposeAll(uploads);
        }
    }

    /// <summary>Creates a manually entered invoice (no image). Manual rows are directly editable.</summary>
    [HttpPost("manual")]
    public async Task<ActionResult<InvoiceDto>> CreateManual(int typeId, UpsertManualInvoiceRequest req, CancellationToken ct)
    {
        var created = await invoices.CreateManualAsync(User.GetUserId(), typeId, req, ct);
        return CreatedAtAction(nameof(GetByType), new { typeId }, created);
    }

    /// <summary>
    /// Directly edits a MANUAL invoice. Image-parsed rows are rejected with
    /// 409 IMAGE_PARSED_READ_ONLY: re-read the original image instead.
    /// </summary>
    [HttpPut("{invoiceId:int}")]
    public async Task<ActionResult<InvoiceDto>> UpdateManual(
        int typeId, int invoiceId, UpsertManualInvoiceRequest req, CancellationToken ct) =>
        Ok(await invoices.UpdateManualAsync(User.GetUserId(), typeId, invoiceId, req, ct));

    /// <summary>
    /// Updates the manually entered extra fee. Applies to every invoice
    /// (any type, manual or image-parsed) and is directly editable.
    /// Grand total = total + extra fee.
    /// </summary>
    [HttpPatch("{invoiceId:int}/extra-fee")]
    public async Task<ActionResult<InvoiceDto>> UpdateExtraFee(
        int typeId, int invoiceId, UpdateExtraFeeRequest req, CancellationToken ct) =>
        Ok(await invoices.UpdateExtraFeeAsync(User.GetUserId(), typeId, invoiceId, req, ct));

    /// <summary>Re-reads the original image (the only way to update an image-parsed row).</summary>
    [HttpPost("{invoiceId:int}/reparse")]
    [HttpPost("{invoiceId:int}/retry")]
    public async Task<ActionResult<InvoiceDto>> Reparse(int typeId, int invoiceId, CancellationToken ct) =>
        Ok(await invoices.ReparseAsync(User.GetUserId(), typeId, invoiceId, ct));

    [HttpDelete("{invoiceId:int}")]
    public async Task<IActionResult> Delete(int typeId, int invoiceId, CancellationToken ct)
    {
        await invoices.DeleteAsync(User.GetUserId(), typeId, invoiceId, ct);
        return NoContent();
    }

    /// <summary>Exports one invoice type to Excel (.xlsx): one image = one row.</summary>
    [HttpGet("export-excel")]
    public async Task<IActionResult> ExportExcel(int typeId, CancellationToken ct)
    {
        var file = await invoices.ExportExcelAsync(User.GetUserId(), typeId, ct);
        return File(file.Content, XlsxContentType, file.FileName);
    }
}
