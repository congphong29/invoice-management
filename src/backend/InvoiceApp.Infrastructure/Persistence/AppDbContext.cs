using InvoiceApp.Domain.Expenses;
using InvoiceApp.Domain.Identity;
using InvoiceApp.Domain.Invoices;
using Microsoft.EntityFrameworkCore;

namespace InvoiceApp.Infrastructure.Persistence;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<InvoiceType> InvoiceTypes => Set<InvoiceType>();
    public DbSet<Invoice> Invoices => Set<Invoice>();
    public DbSet<ExpenseCategory> ExpenseCategories => Set<ExpenseCategory>();
    public DbSet<Expense> Expenses => Set<Expense>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<AppUser>()
            .HasIndex(u => u.NormalizedEmail).IsUnique();

        modelBuilder.Entity<RefreshToken>()
            .HasOne(r => r.User)
            .WithMany(u => u.RefreshTokens)
            .HasForeignKey(r => r.UserId)
            .OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<RefreshToken>()
            .HasIndex(r => r.TokenHash).IsUnique();

        // Type/category names only need to be unique within one user.
        modelBuilder.Entity<InvoiceType>()
            .HasIndex(t => new { t.UserId, t.Name }).IsUnique();
        modelBuilder.Entity<InvoiceType>()
            .HasOne(t => t.User).WithMany()
            .HasForeignKey(t => t.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<Invoice>()
            .HasOne(i => i.InvoiceType)
            .WithMany(t => t.Invoices)
            .HasForeignKey(i => i.InvoiceTypeId)
            .OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<Invoice>().HasIndex(i => i.UserId);
        modelBuilder.Entity<Invoice>().Property(i => i.Status).HasConversion<string>();
        modelBuilder.Entity<Invoice>().Property(i => i.Source).HasConversion<string>();
        foreach (var prop in new[] { nameof(Invoice.SubTotal), nameof(Invoice.TaxAmount), nameof(Invoice.TotalAmount), nameof(Invoice.ExtraFee) })
        {
            modelBuilder.Entity<Invoice>().Property<decimal?>(prop).HasColumnType("TEXT");
        }

        modelBuilder.Entity<ExpenseCategory>()
            .HasIndex(c => new { c.UserId, c.Name }).IsUnique();
        modelBuilder.Entity<ExpenseCategory>()
            .HasOne(c => c.User).WithMany()
            .HasForeignKey(c => c.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<Expense>()
            .HasOne(e => e.Category)
            .WithMany(c => c.Expenses)
            .HasForeignKey(e => e.CategoryId)
            .OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<Expense>().HasIndex(e => e.UserId);
        modelBuilder.Entity<Expense>().Property(e => e.Status).HasConversion<string>();
        modelBuilder.Entity<Expense>().Property(e => e.Source).HasConversion<string>();
        modelBuilder.Entity<Expense>().Property(e => e.Amount).HasColumnType("TEXT");
        modelBuilder.Entity<Expense>().HasIndex(e => e.Date);
    }
}
