namespace InvoiceApp.Application.Common;

/// <summary>
/// Pure helper: parses a "yyyy-MM" month filter into a [from, to) date range.
/// Stateless and dependency-free, so it stays static by design.
/// </summary>
public static class MonthParser
{
    public static bool TryParse(string? month, out DateOnly? from, out DateOnly? to)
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
