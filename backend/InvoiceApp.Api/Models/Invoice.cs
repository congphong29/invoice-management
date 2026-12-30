namespace InvoiceApp.Api.Models;

public enum InvoiceStatus
{
    /// <summary>Nhập tay, không qua parse. Sửa trực tiếp được.</summary>
    Manual,
    Pending,
    Parsed,
    Error
}

public enum InvoiceSource
{
    Manual,
    /// <summary>Parse từ hình ảnh: không sửa tay trực tiếp, phải đọc lại hình ảnh.</summary>
    Image
}

/// <summary>Mỗi hình hóa đơn = 1 dòng Invoice; cũng có thể nhập tay (Source = Manual, không có ảnh).</summary>
public class Invoice
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public int InvoiceTypeId { get; set; }
    public InvoiceType? InvoiceType { get; set; }

    public InvoiceSource Source { get; set; } = InvoiceSource.Image;
    public string? OriginalFileName { get; set; }
    /// <summary>Đường dẫn tương đối trong uploads, ví dụ: 1/invoices/3/20261230_abc.jpg (null nếu nhập tay)</summary>
    public string? ImagePath { get; set; }

    public InvoiceStatus Status { get; set; } = InvoiceStatus.Pending;
    public string? ErrorMessage { get; set; }

    // Dữ liệu parse được (null nếu chưa parse / parse lỗi)
    public string? Vendor { get; set; }
    public string? InvoiceNumber { get; set; }
    public DateOnly? InvoiceDate { get; set; }
    public decimal? SubTotal { get; set; }
    public decimal? TaxAmount { get; set; }
    public decimal? TotalAmount { get; set; }
    /// <summary>
    /// Chi phí thêm NHẬP TAY (áp dụng mọi loại hóa đơn, cả nhập tay lẫn parse từ ảnh).
    /// Đây là trường nhập tay nên sửa trực tiếp được ngay cả trên dòng parse từ hình;
    /// các trường parse còn lại vẫn phải đọc lại hình ảnh.
    /// </summary>
    public decimal? ExtraFee { get; set; }
    public string? ExtraFeeNote { get; set; }
    public string? Currency { get; set; }

    /// <summary>Tổng phải trả = tổng gốc + chi phí thêm (nếu có).</summary>
    public decimal? GrandTotal =>
        TotalAmount is null && ExtraFee is null ? null : (TotalAmount ?? 0m) + (ExtraFee ?? 0m);
    public string? RawJson { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ParsedAt { get; set; }
}
