using InvoiceApp.Application.Dtos;
using InvoiceApp.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace InvoiceApp.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/expenses")]
public class ExpensesController(IExpenseService expenses, IExpenseSummaryService summary) : ControllerBase
{
    private const string XlsxContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    /// <summary>Lists expenses, optionally filtered by month (yyyy-MM) and/or category.</summary>
    [HttpGet]
    public async Task<ActionResult<List<ExpenseDto>>> GetAll(
        [FromQuery] string? month, [FromQuery] int? categoryId, CancellationToken ct) =>
        Ok(await expenses.ListAsync(User.GetUserId(), month, categoryId, ct));

    /// <summary>Quick manual expense entry.</summary>
    [HttpPost]
    public async Task<ActionResult<ExpenseDto>> CreateManual(UpsertExpenseRequest req, CancellationToken ct)
    {
        var created = await expenses.CreateManualAsync(User.GetUserId(), req, ct);
        return CreatedAtAction(nameof(GetAll), new { }, created);
    }

    /// <summary>
    /// Directly edits a MANUAL expense. Image-parsed rows are rejected with
    /// 409 IMAGE_PARSED_READ_ONLY: re-read the original image instead.
    /// </summary>
    [HttpPut("{id:int}")]
    public async Task<ActionResult<ExpenseDto>> Update(int id, UpsertExpenseRequest req, CancellationToken ct) =>
        Ok(await expenses.UpdateManualAsync(User.GetUserId(), id, req, ct));

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        await expenses.DeleteAsync(User.GetUserId(), id, ct);
        return NoContent();
    }

    /// <summary>
    /// Uploads several supermarket/restaurant receipt images into one
    /// category; one image = one expense row, errors reported per image.
    /// </summary>
    [HttpPost("upload")]
    [RequestSizeLimit(50 * 1024 * 1024)]
    public async Task<ActionResult<ExpenseUploadResultDto>> Upload(
        [FromForm] int categoryId, List<IFormFile> files, CancellationToken ct)
    {
        var uploads = UploadedFileAdapter.FromFormFiles(files);
        try
        {
            return Ok(await expenses.UploadAsync(User.GetUserId(), categoryId, uploads, ct));
        }
        finally
        {
            UploadedFileAdapter.DisposeAll(uploads);
        }
    }

    /// <summary>Re-reads the original image (the only way to update an image-parsed row).</summary>
    [HttpPost("{id:int}/reparse")]
    [HttpPost("{id:int}/retry")]
    public async Task<ActionResult<ExpenseDto>> Reparse(int id, CancellationToken ct) =>
        Ok(await expenses.ReparseAsync(User.GetUserId(), id, ct));

    /// <summary>Totals by category (within the month when given) and by month.</summary>
    [HttpGet("summary")]
    public async Task<ActionResult<ExpenseSummaryDto>> Summary([FromQuery] string? month, CancellationToken ct) =>
        Ok(await summary.SummaryAsync(User.GetUserId(), month, ct));

    /// <summary>Exports expenses to Excel, optionally filtered by month/category.</summary>
    [HttpGet("export-excel")]
    public async Task<IActionResult> ExportExcel(
        [FromQuery] string? month, [FromQuery] int? categoryId, CancellationToken ct)
    {
        var file = await expenses.ExportExcelAsync(User.GetUserId(), month, categoryId, ct);
        return File(file.Content, XlsxContentType, file.FileName);
    }
}
