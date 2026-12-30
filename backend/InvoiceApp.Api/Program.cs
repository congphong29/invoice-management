using InvoiceApp.Api.Data;
using InvoiceApp.Api.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);

// Render/Railway cấp PORT qua biến môi trường
var port = Environment.GetEnvironmentVariable("PORT");
if (!string.IsNullOrWhiteSpace(port))
{
    builder.WebHost.UseUrls($"http://0.0.0.0:{port}");
}

builder.Services.AddControllers();
builder.Services.AddOpenApi();
builder.Services.AddHttpClient();

var connectionString = builder.Configuration.GetConnectionString("Default")
    ?? "Data Source=invoice-app.db";
builder.Services.AddDbContext<AppDbContext>(options => options.UseSqlite(connectionString));

// ---- Auth: JWT access token + refresh token riêng từng thiết bị ----
builder.Services.AddScoped<TokenService>();
var jwtIssuer = builder.Configuration["Jwt:Issuer"] ?? "InvoiceApp.Api";
var jwtAudience = builder.Configuration["Jwt:Audience"] ?? "InvoiceApp.Web";
using (var keyLoggerFactory = LoggerFactory.Create(b => b.AddConsole()))
{
    var signingKey = TokenService.ResolveSigningKey(builder.Configuration, builder.Environment,
        keyLoggerFactory.CreateLogger("Jwt"));
    builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
        .AddJwtBearer(options =>
        {
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = jwtIssuer,
                ValidateAudience = true,
                ValidAudience = jwtAudience,
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = signingKey,
                ValidateLifetime = true,
                ClockSkew = TimeSpan.FromSeconds(30)
            };
        });
}
builder.Services.AddAuthorization();

// Chọn parser: Mock (demo, không cần key) hoặc OpenAI (vision thật)
var provider = builder.Configuration["InvoiceParser:Provider"] ?? "Mock";
if (string.Equals(provider, "OpenAI", StringComparison.OrdinalIgnoreCase))
{
    builder.Services.AddScoped<IInvoiceParser, OpenAiInvoiceParser>();
    builder.Services.AddScoped<IExpenseParser, OpenAiExpenseParser>();
}
else
{
    builder.Services.AddScoped<IInvoiceParser, MockInvoiceParser>();
    builder.Services.AddScoped<IExpenseParser, MockExpenseParser>();
}
builder.Services.AddScoped<InvoiceProcessingService>();
builder.Services.AddScoped<ExpenseProcessingService>();

// CORS cho frontend Vue dev (5173) và domain deploy (cấu hình Cors:AllowedOrigins)
var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
    ?? ["http://localhost:5173"];
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
        policy.WithOrigins(allowedOrigins)
              .AllowAnyHeader()
              .AllowAnyMethod());
});

var app = builder.Build();

// Tạo DB nếu chưa có (demo: EnsureCreated, chưa dùng migrations) +
// nâng cấp DB cũ thời chưa có auth/chi tiêu bằng SQL bổ sung.
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    db.Database.EnsureCreated();
    UpgradeLegacyDatabase(db);
}

static void UpgradeLegacyDatabase(AppDbContext db)
{
    // Bảng auth (DB cũ chưa có)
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

    // Bảng chi tiêu (DB cũ trước khi có chi tiêu)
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

    // Cột UserId/Source cho bảng cũ. Dữ liệu cũ (trước auth) nhận UserId = 0:
    // không tài khoản nào thấy được nữa (an toàn hơn là gán bừa cho user đầu tiên).
    // Muốn giữ dữ liệu cũ: tự UPDATE UserId = <id của bạn> trong SQLite sau khi đăng ký.
    AddColumnIfMissing(db, "InvoiceTypes", "UserId", "INTEGER NOT NULL DEFAULT 0");
    AddColumnIfMissing(db, "Invoices", "UserId", "INTEGER NOT NULL DEFAULT 0");
    AddColumnIfMissing(db, "Invoices", "Source", "TEXT NOT NULL DEFAULT 'Image'");
    AddColumnIfMissing(db, "Invoices", "ExtraFee", "TEXT NULL");
    AddColumnIfMissing(db, "Invoices", "ExtraFeeNote", "TEXT NULL");
    AddColumnIfMissing(db, "ExpenseCategories", "UserId", "INTEGER NOT NULL DEFAULT 0");
    AddColumnIfMissing(db, "Expenses", "UserId", "INTEGER NOT NULL DEFAULT 0");

    // Index tên duy nhất toàn cục (cũ) -> duy nhất theo từng user (mới)
    db.Database.ExecuteSqlRaw("""
        DROP INDEX IF EXISTS "IX_InvoiceTypes_Name";
        DROP INDEX IF EXISTS "IX_ExpenseCategories_Name";
        CREATE UNIQUE INDEX IF NOT EXISTS "IX_InvoiceTypes_UserId_Name" ON "InvoiceTypes" ("UserId", "Name");
        CREATE UNIQUE INDEX IF NOT EXISTS "IX_ExpenseCategories_UserId_Name" ON "ExpenseCategories" ("UserId", "Name");
        CREATE INDEX IF NOT EXISTS "IX_Invoices_UserId" ON "Invoices" ("UserId");
        """);
}

static void AddColumnIfMissing(AppDbContext db, string table, string column, string definition)
{
    var conn = db.Database.GetDbConnection();
    if (conn.State != System.Data.ConnectionState.Open) conn.Open();
    using var cmd = conn.CreateCommand();
    cmd.CommandText = $"SELECT COUNT(*) FROM pragma_table_info('{table}') WHERE name = '{column}'";
    var exists = Convert.ToInt64(cmd.ExecuteScalar()) > 0;
    if (!exists)
    {
        // Tên bảng/cột là hằng số nội bộ, không phải input người dùng
        db.Database.ExecuteSqlRaw($"ALTER TABLE \"{table}\" ADD COLUMN \"{column}\" {definition}");
    }
}

var uploadsRoot = Path.Combine(app.Environment.ContentRootPath, "uploads");
Directory.CreateDirectory(uploadsRoot);

app.UseCors();
app.UseAuthentication();
app.UseAuthorization();
app.MapOpenApi(); // /openapi/v1.json
// LƯU Ý: không còn static /uploads công khai. Ảnh tải qua
// GET /api/invoices/{id}/image và /api/expenses/{id}/image (auth + chủ sở hữu).
app.MapControllers();
app.MapGet("/", () => Results.Ok(new
{
    service = "InvoiceApp.Api",
    parser = provider,
    docs = "/openapi/v1.json"
}));
app.MapGet("/health", () => Results.Ok(new { status = "ok" }));

app.Run();
