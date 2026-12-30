using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace InvoiceApp.Infrastructure.Persistence;

/// <summary>
/// Creates the database when missing (demo: EnsureCreated, no migrations yet)
/// and upgrades legacy databases from before auth / expenses / extra fee.
/// </summary>
public static class DatabaseInitializer
{
    public static void Initialize(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Database.EnsureCreated();
        UpgradeLegacyDatabase(db);
    }

    private static void UpgradeLegacyDatabase(AppDbContext db)
    {
        // Auth tables (missing in legacy databases).
        db.Database.ExecuteSqlRaw("""
            CREATE TABLE IF NOT EXISTS "Users" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_Users" PRIMARY KEY AUTOINCREMENT,
                "Email" TEXT NOT NULL,
                "NormalizedEmail" TEXT NOT NULL,
                "DisplayName" TEXT NULL,
                "PasswordHash" TEXT NOT NULL,
                "CreatedAt" TEXT NOT NULL
            );
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_Users_NormalizedEmail" ON "Users" ("NormalizedEmail");
            CREATE TABLE IF NOT EXISTS "RefreshTokens" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_RefreshTokens" PRIMARY KEY AUTOINCREMENT,
                "UserId" INTEGER NOT NULL,
                "TokenHash" TEXT NOT NULL,
                "DeviceName" TEXT NULL,
                "CreatedAt" TEXT NOT NULL,
                "LastUsedAt" TEXT NOT NULL,
                "ExpiresAt" TEXT NOT NULL,
                "RevokedAt" TEXT NULL,
                CONSTRAINT "FK_RefreshTokens_Users_UserId"
                    FOREIGN KEY ("UserId") REFERENCES "Users" ("Id") ON DELETE CASCADE
            );
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_RefreshTokens_TokenHash" ON "RefreshTokens" ("TokenHash");
            CREATE INDEX IF NOT EXISTS "IX_RefreshTokens_UserId" ON "RefreshTokens" ("UserId");
            """);

        // Expense tables (missing before the expense feature existed).
        db.Database.ExecuteSqlRaw("""
            CREATE TABLE IF NOT EXISTS "ExpenseCategories" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_ExpenseCategories" PRIMARY KEY AUTOINCREMENT,
                "UserId" INTEGER NOT NULL DEFAULT 0,
                "Name" TEXT NOT NULL,
                "Icon" TEXT NULL,
                "Description" TEXT NULL,
                "IsSeeded" INTEGER NOT NULL,
                "CreatedAt" TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS "Expenses" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_Expenses" PRIMARY KEY AUTOINCREMENT,
                "UserId" INTEGER NOT NULL DEFAULT 0,
                "CategoryId" INTEGER NOT NULL,
                "Date" TEXT NOT NULL,
                "Description" TEXT NOT NULL,
                "Amount" TEXT NOT NULL,
                "Merchant" TEXT NULL,
                "PaymentMethod" TEXT NULL,
                "Note" TEXT NULL,
                "Currency" TEXT NOT NULL,
                "Source" TEXT NOT NULL,
                "Status" TEXT NOT NULL,
                "ErrorCode" TEXT NULL,
                "ErrorMessage" TEXT NULL,
                "OriginalFileName" TEXT NULL,
                "ImagePath" TEXT NULL,
                "RawJson" TEXT NULL,
                "CreatedAt" TEXT NOT NULL,
                "ParsedAt" TEXT NULL,
                CONSTRAINT "FK_Expenses_ExpenseCategories_CategoryId"
                    FOREIGN KEY ("CategoryId") REFERENCES "ExpenseCategories" ("Id") ON DELETE CASCADE
            );
            CREATE INDEX IF NOT EXISTS "IX_Expenses_CategoryId" ON "Expenses" ("CategoryId");
            CREATE INDEX IF NOT EXISTS "IX_Expenses_Date" ON "Expenses" ("Date");
            CREATE INDEX IF NOT EXISTS "IX_Expenses_UserId" ON "Expenses" ("UserId");
            """);

        // Columns added over time. Legacy rows (before auth) get UserId = 0,
        // so no account can see them (safer than assigning them to the first
        // user). To keep legacy data, UPDATE UserId to your own id in SQLite
        // after registering.
        AddColumnIfMissing(db, "InvoiceTypes", "UserId", "INTEGER NOT NULL DEFAULT 0");
        AddColumnIfMissing(db, "Invoices", "UserId", "INTEGER NOT NULL DEFAULT 0");
        AddColumnIfMissing(db, "Invoices", "Source", "TEXT NOT NULL DEFAULT 'Image'");
        AddColumnIfMissing(db, "Invoices", "ExtraFee", "TEXT NULL");
        AddColumnIfMissing(db, "Invoices", "ExtraFeeNote", "TEXT NULL");
        AddColumnIfMissing(db, "Invoices", "ErrorCode", "TEXT NULL");
        AddColumnIfMissing(db, "ExpenseCategories", "UserId", "INTEGER NOT NULL DEFAULT 0");
        AddColumnIfMissing(db, "Expenses", "UserId", "INTEGER NOT NULL DEFAULT 0");
        AddColumnIfMissing(db, "Expenses", "ErrorCode", "TEXT NULL");

        // Globally unique name indexes (legacy) -> unique per user (current).
        db.Database.ExecuteSqlRaw("""
            DROP INDEX IF EXISTS "IX_InvoiceTypes_Name";
            DROP INDEX IF EXISTS "IX_ExpenseCategories_Name";
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_InvoiceTypes_UserId_Name" ON "InvoiceTypes" ("UserId", "Name");
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_ExpenseCategories_UserId_Name" ON "ExpenseCategories" ("UserId", "Name");
            CREATE INDEX IF NOT EXISTS "IX_Invoices_UserId" ON "Invoices" ("UserId");
            """);
    }

    private static void AddColumnIfMissing(AppDbContext db, string table, string column, string definition)
    {
        var conn = db.Database.GetDbConnection();
        if (conn.State != System.Data.ConnectionState.Open) conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"SELECT COUNT(*) FROM pragma_table_info('{table}') WHERE name = '{column}'";
        var exists = Convert.ToInt64(cmd.ExecuteScalar()) > 0;
        if (!exists)
        {
            // Table/column names are internal constants, never user input.
            db.Database.ExecuteSqlRaw($"ALTER TABLE \"{table}\" ADD COLUMN \"{column}\" {definition}");
        }
    }
}
