using InvoiceApp.Api.Middleware;
using InvoiceApp.Application;
using InvoiceApp.Infrastructure;
using InvoiceApp.Infrastructure.Persistence;
using InvoiceApp.Infrastructure.Security;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);

// Render/Railway provide the port through an environment variable.
var port = Environment.GetEnvironmentVariable("PORT");
if (!string.IsNullOrWhiteSpace(port))
{
    builder.WebHost.UseUrls($"http://0.0.0.0:{port}");
}

builder.Services.AddControllers();
builder.Services.AddOpenApi();
builder.Services.AddHttpClient();

// Clean architecture composition root: Application use cases + Infrastructure adapters.
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);

// Auth: JWT access token + per-device refresh token.
var jwtIssuer = builder.Configuration["Jwt:Issuer"] ?? "InvoiceApp.Api";
var jwtAudience = builder.Configuration["Jwt:Audience"] ?? "InvoiceApp.Web";
using (var keyLoggerFactory = LoggerFactory.Create(b => b.AddConsole()))
{
    var signingKey = TokenService.ResolveSigningKey(
        builder.Configuration, builder.Environment, keyLoggerFactory.CreateLogger("Jwt"));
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

// CORS for the Vue client in dev (5173) and deployed origins (Cors:AllowedOrigins).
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

// Create the database when missing and upgrade legacy databases.
DatabaseInitializer.Initialize(app.Services);

var uploadsRoot = Path.Combine(app.Environment.ContentRootPath, "uploads");
Directory.CreateDirectory(uploadsRoot);

app.UseMiddleware<ExceptionHandlingMiddleware>();
app.UseCors();
app.UseAuthentication();
app.UseAuthorization();
app.MapOpenApi(); // /openapi/v1.json
// Note: there is no public static /uploads route. Images are served through
// GET /api/invoices/{id}/image and /api/expenses/{id}/image (auth + owner check).
app.MapControllers();
var parserProvider = builder.Configuration["InvoiceParser:Provider"] ?? "Mock";
app.MapGet("/", () => Results.Ok(new
{
    service = "InvoiceApp.Api",
    parser = parserProvider,
    docs = "/openapi/v1.json"
}));
app.MapGet("/health", () => Results.Ok(new { status = "ok" }));

app.Run();
