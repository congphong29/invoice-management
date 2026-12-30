namespace InvoiceApp.Infrastructure.Options;

/// <summary>Bound from the "Jwt" configuration section (Jwt__Key etc. via environment).</summary>
public class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Issuer { get; set; } = "InvoiceApp.Api";
    public string Audience { get; set; } = "InvoiceApp.Web";
    public string? Key { get; set; }
    public int AccessTokenMinutes { get; set; } = 30;
    public int RefreshTokenDays { get; set; } = 30;
}

/// <summary>Bound from the "InvoiceParser" configuration section.</summary>
public class ParserOptions
{
    public const string SectionName = "InvoiceParser";

    /// <summary>"Mock" (demo, no key) or "OpenAI" (real vision).</summary>
    public string Provider { get; set; } = "Mock";
    public string? OpenAiApiKey { get; set; }
    public string OpenAiModel { get; set; } = "gpt-4o-mini";
}
