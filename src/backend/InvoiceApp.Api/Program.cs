using InvoiceApp.Api.Middleware;
using InvoiceApp.Application;
using InvoiceApp.Infrastructure;
using InvoiceApp.Infrastructure.Options;
using InvoiceApp.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;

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

// Composition root: Application use cases + Infrastructure adapters.
// Every service is registered against an interface there and injected
// via constructors; nothing below creates dependencies manually.
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);

// Auth: JWT access token + per-device refresh token. Validation parameters
// come from IOptions<JwtOptions> + IJwtSigningKeyProvider through
// IPostConfigureOptions<JwtBearerOptions> (registered in Infrastructure).
builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer();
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
// Resolved from DI in a scope (Scoped initializer + DbContext).
using (var scope = app.Services.CreateScope())
{
    scope.ServiceProvider.GetRequiredService<IDatabaseInitializer>().Initialize();
}

app.UseMiddleware<ExceptionHandlingMiddleware>();
app.UseCors();
app.UseAuthentication();
app.UseAuthorization();
app.MapOpenApi(); // /openapi/v1.json
// Note: there is no public static /uploads route. Images are served through
// GET /api/invoices/{id}/image and /api/expenses/{id}/image (auth + owner check).
app.MapControllers();
app.MapGet("/", (IOptions<ParserOptions> parser) => Results.Ok(new
{
    service = "InvoiceApp.Api",
    parser = parser.Value.Provider,
    docs = "/openapi/v1.json"
}));
app.MapGet("/health", () => Results.Ok(new { status = "ok" }));

app.Run();
