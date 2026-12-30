using System.Text.Json;
using InvoiceApp.Application.Common;
using InvoiceApp.Domain.Common;

namespace InvoiceApp.Api.Middleware;

/// <summary>
/// Maps expected errors to a stable JSON shape: { code, message }.
/// Codes are machine-readable and messages are always English;
/// clients localize user-facing text from the code.
/// </summary>
public class ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (AppException ex)
        {
            await WriteErrorAsync(context, ex.StatusCode, ex.Code, ex.Message);
        }
        catch (DomainException ex)
        {
            // Domain rule violations are conflicts (e.g. IMAGE_PARSED_READ_ONLY).
            await WriteErrorAsync(context, StatusCodes.Status409Conflict, ex.Code, ex.Message);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unhandled exception for {Method} {Path}",
                context.Request.Method, context.Request.Path);
            await WriteErrorAsync(
                context, StatusCodes.Status500InternalServerError,
                ErrorCodes.Unexpected, "An unexpected error occurred.");
        }
    }

    private static async Task WriteErrorAsync(HttpContext context, int statusCode, string code, string message)
    {
        if (context.Response.HasStarted) throw new InvalidOperationException("Response already started.");
        context.Response.Clear();
        context.Response.StatusCode = statusCode;
        context.Response.ContentType = "application/json";
        var payload = JsonSerializer.Serialize(new { code, message });
        await context.Response.WriteAsync(payload);
    }
}
