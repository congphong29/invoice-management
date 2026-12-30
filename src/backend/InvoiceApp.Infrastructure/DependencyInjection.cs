using InvoiceApp.Application.Abstractions;
using InvoiceApp.Infrastructure.Common;
using InvoiceApp.Infrastructure.Excel;
using InvoiceApp.Infrastructure.Options;
using InvoiceApp.Infrastructure.Parsing;
using InvoiceApp.Infrastructure.Persistence;
using InvoiceApp.Infrastructure.Security;
using InvoiceApp.Infrastructure.Storage;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace InvoiceApp.Infrastructure;

/// <summary>
/// Composition root for the Infrastructure layer. Everything is registered
/// against an interface and constructor-injected; nothing in business code
/// creates its own dependencies or reads IConfiguration directly
/// (configuration is bound once here into IOptions&lt;T&gt;).
///
/// Lifetimes:
/// - Scoped: DbContext, repositories, unit of work, token service and the
///   database initializer (they share one DbContext per request/startup).
/// - Singleton: stateless services (password hasher, image storage, Excel
///   exporter, parsers, OpenAI client, signing-key provider, id generator).
/// </summary>
public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services, IConfiguration configuration)
    {
        // Strongly-typed options, bound once. Environment fallbacks are
        // mapped here in the composition root only.
        services.Configure<JwtOptions>(configuration.GetSection(JwtOptions.SectionName));
        services.PostConfigure<JwtOptions>(jwt =>
            jwt.Key ??= Environment.GetEnvironmentVariable("JWT_KEY"));
        services.Configure<ParserOptions>(configuration.GetSection(ParserOptions.SectionName));
        services.PostConfigure<ParserOptions>(parser =>
            parser.OpenAiApiKey ??= Environment.GetEnvironmentVariable("OPENAI_API_KEY"));

        var connectionString = configuration.GetConnectionString("Default")
            ?? "Data Source=invoice-app.db";
        services.AddDbContext<AppDbContext>(options => options.UseSqlite(connectionString));

        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<ISessionRepository, SessionRepository>();
        services.AddScoped<IInvoiceTypeRepository, InvoiceTypeRepository>();
        services.AddScoped<IInvoiceRepository, InvoiceRepository>();
        services.AddScoped<IExpenseCategoryRepository, ExpenseCategoryRepository>();
        services.AddScoped<IExpenseRepository, ExpenseRepository>();
        services.AddScoped<IDatabaseInitializer, DatabaseInitializer>();

        services.AddScoped<ITokenService, TokenService>();
        services.AddSingleton<IPasswordHasher, PasswordHasher>();
        services.AddSingleton<IJwtSigningKeyProvider, JwtSigningKeyProvider>();
        services.AddSingleton<IPostConfigureOptions<JwtBearerOptions>, ConfigureJwtBearerOptions>();
        services.AddSingleton<IIdGenerator, GuidIdGenerator>();
        services.AddSingleton<IImageStorage, LocalImageStorage>();
        services.AddSingleton<IExcelExporter, ClosedXmlExcelExporter>();

        // Parser provider: Mock (demo, no key) or OpenAI (real vision).
        // The choice is made once here; consumers only see the interfaces.
        var provider = configuration[$"{ParserOptions.SectionName}:Provider"] ?? "Mock";
        if (string.Equals(provider, "OpenAI", StringComparison.OrdinalIgnoreCase))
        {
            services.AddSingleton<IOpenAiVisionClient, OpenAiVisionClient>();
            services.AddSingleton<IInvoiceParser, OpenAiInvoiceParser>();
            services.AddSingleton<IExpenseParser, OpenAiExpenseParser>();
        }
        else
        {
            services.AddSingleton<IInvoiceParser, MockInvoiceParser>();
            services.AddSingleton<IExpenseParser, MockExpenseParser>();
        }

        return services;
    }
}
