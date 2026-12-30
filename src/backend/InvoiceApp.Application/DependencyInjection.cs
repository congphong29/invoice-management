using InvoiceApp.Application.Services;
using Microsoft.Extensions.DependencyInjection;

namespace InvoiceApp.Application;

/// <summary>
/// Composition root for the Application layer. Every use-case service is
/// registered against its interface and injected via constructors;
/// controllers/services never instantiate concrete implementations.
/// Lifetimes: services that touch repositories/unit of work are Scoped
/// (one per request, matching DbContext); the stateless image validator
/// and the system clock are Singletons.
/// </summary>
public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IImageFileValidator, ImageFileValidator>();

        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IDefaultExpenseCategorySeeder, DefaultExpenseCategorySeeder>();
        services.AddScoped<IInvoiceTypeService, InvoiceTypeService>();
        services.AddScoped<IInvoiceService, InvoiceService>();
        services.AddScoped<IExpenseCategoryService, ExpenseCategoryService>();
        services.AddScoped<IExpenseService, ExpenseService>();
        services.AddScoped<IExpenseSummaryService, ExpenseSummaryService>();
        services.AddScoped<IInvoiceProcessingService, InvoiceProcessingService>();
        services.AddScoped<IExpenseProcessingService, ExpenseProcessingService>();
        return services;
    }
}
