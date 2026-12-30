using ClosedXML.Excel;
using InvoiceApp.Application.Abstractions;
using InvoiceApp.Domain.Expenses;
using InvoiceApp.Domain.Invoices;

namespace InvoiceApp.Infrastructure.Excel;

/// <summary>
/// Excel (.xlsx) export with ClosedXML. Headers and labels are English,
/// like every other backend message.
/// </summary>
public class ClosedXmlExcelExporter(TimeProvider clock) : IExcelExporter
{
    public ExcelFile ExportInvoices(InvoiceType type, IReadOnlyList<Invoice> invoices)
    {
        using var workbook = new XLWorkbook();
        var ws = workbook.Worksheets.Add(SanitizeSheetName(type.Name));

        WriteHeaders(ws,
        [
            "No.", "Image file", "Status", "Vendor", "Invoice number", "Invoice date",
            "Subtotal", "Tax amount", "Total amount", "Extra fee", "Extra fee note",
            "Grand total (incl. extra fee)", "Currency", "Parse error", "Uploaded at"
        ]);

        for (var r = 0; r < invoices.Count; r++)
        {
            var inv = invoices[r];
            var row = r + 2;
            ws.Cell(row, 1).Value = r + 1;
            ws.Cell(row, 2).Value = inv.Source == InvoiceSource.Manual ? "(manual entry)" : inv.OriginalFileName;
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

        var fileName = $"invoices-{SanitizeFileName(type.Name)}-{clock.GetUtcNow():yyyyMMdd}.xlsx";
        return new ExcelFile(Save(workbook), fileName);
    }

    public ExcelFile ExportExpenses(IReadOnlyList<Expense> expenses, string? month)
    {
        using var workbook = new XLWorkbook();
        var ws = workbook.Worksheets.Add("Expenses");

        WriteHeaders(ws,
        [
            "No.", "Date", "Category", "Description", "Amount", "Currency", "Merchant",
            "Payment method", "Note", "Source", "Status", "Image file", "Parse error"
        ]);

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
            ws.Cell(row, 10).Value = e.Source == ExpenseSource.Image ? "Image" : "Manual entry";
            ws.Cell(row, 11).Value = e.Status.ToString();
            ws.Cell(row, 12).Value = e.OriginalFileName;
            ws.Cell(row, 13).Value = e.ErrorMessage;
        }

        var totalRow = expenses.Count + 2;
        ws.Cell(totalRow, 4).Value = "Total (excluding error rows)";
        ws.Cell(totalRow, 4).Style.Font.Bold = true;
        ws.Cell(totalRow, 5).Value = expenses
            .Where(e => e.Status != ExpenseStatus.Error)
            .Sum(e => e.Amount);
        ws.Cell(totalRow, 5).Style.Font.Bold = true;
        ws.Cell(totalRow, 5).Style.NumberFormat.Format = "#,##0";

        ws.Columns().AdjustToContents();
        ws.SheetView.FreezeRows(1);

        var suffix = string.IsNullOrWhiteSpace(month) ? clock.GetUtcNow().ToString("yyyyMMdd") : month;
        return new ExcelFile(Save(workbook), $"expenses-{suffix}.xlsx");
    }

    private static void WriteHeaders(IXLWorksheet ws, string[] headers)
    {
        for (var c = 0; c < headers.Length; c++)
        {
            var cell = ws.Cell(1, c + 1);
            cell.Value = headers[c];
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.LightGray;
        }
    }

    private static byte[] Save(XLWorkbook workbook)
    {
        using var ms = new MemoryStream();
        workbook.SaveAs(ms);
        return ms.ToArray();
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
