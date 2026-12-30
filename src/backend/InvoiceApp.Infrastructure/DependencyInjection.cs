using InvoiceApp.Application.Abstractions;
using InvoiceApp.Infrastructure.Excel;
using InvoiceApp.Infrastructure.Parsing;
using InvoiceApp.Infrastructure.Persistence;
using InvoiceApp.Infrastructure.Security;
using InvoiceApp.Infrastructure.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace InvoiceApp.Infrastructure;

/// <summary>Registers the Infrastructure layer (persistence, security, parsing, storage, export).</summary>
public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services, IConfiguration configuration)
    {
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

        services.AddScoped<IPasswordHasher, PasswordHasher>();
        services.AddScoped<ITokenService, TokenService>();
        services.AddScoped<IImageStorage, LocalImageStorage>();
        services.AddScoped<IExcelExporter, ClosedXmlExcelExporter>();

        // Parser provider: Mock (demo, no key) or OpenAI (real vision).
        var provider = configuration["InvoiceParser:Provider"] ?? "Mock";
        if (string.Equals(provider, "OpenAI", StringComparison.OrdinalIgnoreCase))
        {
            services.AddScoped<OpenAiVisionClient>();
            services.AddScoped<IInvoiceParser, OpenAiInvoiceParser>();
            services.AddScoped<IExpenseParser, OpenAiExpenseParser>();
        }
        else
        {
            services.AddScoped<IInvoiceParser, MockInvoiceParser>();
            services.AddScoped<IExpenseParser, MockExpenseParser>();
        }

        return services;
    }
}
