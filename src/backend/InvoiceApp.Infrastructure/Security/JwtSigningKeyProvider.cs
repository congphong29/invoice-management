using System.Text;
using InvoiceApp.Infrastructure.Options;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace InvoiceApp.Infrastructure.Security;

/// <summary>Provides the JWT signing key (single responsibility, injected).</summary>
public interface IJwtSigningKeyProvider
{
    SymmetricSecurityKey GetSigningKey();
}

public class JwtSigningKeyProvider(
    IOptions<JwtOptions> options,
    IHostEnvironment env,
    ILogger<JwtSigningKeyProvider> logger) : IJwtSigningKeyProvider
{
    private SymmetricSecurityKey? _cached;

    public SymmetricSecurityKey GetSigningKey() => _cached ??= Resolve();

    private SymmetricSecurityKey Resolve()
    {
        var key = options.Value.Key;
        if (string.IsNullOrWhiteSpace(key) || Encoding.UTF8.GetByteCount(key) < 32)
        {
            if (env.IsDevelopment())
            {
                logger.LogWarning(
                    "Jwt:Key is not configured with a strong value; using the default DEV key. " +
                    "Set the Jwt__Key environment variable (at least 32 characters) before deploying.");
                key = "dev-only-invoice-app-jwt-key-change-me-please-0123456789";
            }
            else
            {
                throw new InvalidOperationException(
                    "Jwt:Key (environment variable Jwt__Key) of at least 32 characters is required. " +
                    "Refusing to start in production with a weak or default key.");
            }
        }
        return new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key));
    }
}

/// <summary>
/// Wires JwtBearer validation from injected options + signing-key provider,
/// so Program.cs needs no manual configuration reading or service creation.
/// </summary>
public class ConfigureJwtBearerOptions(
    IOptions<JwtOptions> jwtOptions,
    IJwtSigningKeyProvider signingKeys) : IPostConfigureOptions<JwtBearerOptions>
{
    public void PostConfigure(string? name, JwtBearerOptions options)
    {
        var jwt = jwtOptions.Value;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwt.Issuer,
            ValidateAudience = true,
            ValidAudience = jwt.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = signingKeys.GetSigningKey(),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30)
        };
    }
}
