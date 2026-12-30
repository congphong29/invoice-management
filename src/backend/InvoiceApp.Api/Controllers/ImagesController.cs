using InvoiceApp.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace InvoiceApp.Api.Controllers;

/// <summary>
/// Serves invoice/expense images: authentication required, owner only.
/// (Images used to live under a public static /uploads route; that is gone.)
/// </summary>
[ApiController]
[Authorize]
public class ImagesController(IInvoiceService invoices, IExpenseService expenses) : ControllerBase
{
    [HttpGet("api/invoices/{id:int}/image")]
    public async Task<IActionResult> InvoiceImage(int id, CancellationToken ct)
    {
        var fullPath = await invoices.GetImageFullPathAsync(User.GetUserId(), id, ct);
        return PhysicalFile(fullPath, ContentTypeFor(fullPath));
    }

    [HttpGet("api/expenses/{id:int}/image")]
    public async Task<IActionResult> ExpenseImage(int id, CancellationToken ct)
    {
        var fullPath = await expenses.GetImageFullPathAsync(User.GetUserId(), id, ct);
        return PhysicalFile(fullPath, ContentTypeFor(fullPath));
    }

    private static string ContentTypeFor(string path) =>
        Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".jpg" or ".jpeg" => "image/jpeg",
            ".png" => "image/png",
            ".webp" => "image/webp",
            ".gif" => "image/gif",
            ".bmp" => "image/bmp",
            _ => "application/octet-stream"
        };
}
