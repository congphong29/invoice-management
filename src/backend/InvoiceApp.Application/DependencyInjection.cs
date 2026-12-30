using InvoiceApp.Application.Services;
using Microsoft.Extensions.DependencyInjection;

namespace InvoiceApp.Application;

/// <summary>Registers the Application layer (use-case services).</summary>
public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<AuthService>();
        services.AddScoped<InvoiceTypeService>();
        services.AddScoped<InvoiceService>();
        services.AddScoped<ExpenseCategoryService>();
        services.AddScoped<ExpenseService>();
        services.AddScoped<InvoiceProcessingService>();
        services.AddScoped<ExpenseProcessingService>();
        return services;
    }
}
