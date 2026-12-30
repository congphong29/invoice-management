namespace InvoiceApp.Api.Models;

public class InvoiceType
{
    public int Id { get; set; }
    /// <summary>Chủ sở hữu. Mọi truy vấn đều lọc theo user hiện tại.</summary>
    public int UserId { get; set; }
    public AppUser? User { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public List<Invoice> Invoices { get; set; } = new();
}
