using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using InvoiceApp.Application.Abstractions;

namespace InvoiceApp.Api.Controllers;

public static class CurrentUserExtensions
{
    /// <summary>Current user id from the JWT. Only call inside [Authorize] endpoints.</summary>
    public static int GetUserId(this ClaimsPrincipal user)
    {
        var value = user.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? user.FindFirstValue(JwtRegisteredClaimNames.Sub);
        return int.TryParse(value, out var id)
            ? id
            : throw new InvalidOperationException("The JWT does not contain a valid user id.");
    }

    public static int? GetSessionId(this ClaimsPrincipal user) =>
        int.TryParse(user.FindFirstValue("sid"), out var id) ? id : null;
}

public static class UploadedFileAdapter
{
    /// <summary>Adapts multipart form files to the framework-agnostic Application type.</summary>
    public static List<UploadedFile> FromFormFiles(List<IFormFile>? files) =>
        (files ?? [])
            .Select(f => new UploadedFile(f.FileName, f.OpenReadStream()))
            .ToList();

    public static void DisposeAll(IEnumerable<UploadedFile> files)
    {
        foreach (var file in files) file.Content.Dispose();
    }
}
