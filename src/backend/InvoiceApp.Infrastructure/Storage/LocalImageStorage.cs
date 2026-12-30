using InvoiceApp.Application.Abstractions;
using Microsoft.Extensions.Hosting;

namespace InvoiceApp.Infrastructure.Storage;

/// <summary>
/// Stores uploaded images on local disk under
/// {contentRoot}/uploads/{userId}/{kind}/{ownerId}/.
/// Images are only served through authenticated, owner-checked endpoints;
/// there is no public static /uploads route.
/// </summary>
public class LocalImageStorage(IHostEnvironment env, TimeProvider clock, IIdGenerator idGenerator) : IImageStorage
{
    private string UploadsRoot => Path.Combine(env.ContentRootPath, "uploads");

    public async Task<string> SaveAsync(
        int userId, string kind, int ownerId, string originalFileName, Stream content, CancellationToken ct)
    {
        var dir = Path.Combine(UploadsRoot, userId.ToString(), kind, ownerId.ToString());
        Directory.CreateDirectory(dir);

        var ext = Path.GetExtension(originalFileName).ToLowerInvariant();
        var storedName = $"{clock.GetUtcNow():yyyyMMddHHmmss}_{idGenerator.NewGuid():N}{ext}";
        var fullPath = Path.Combine(dir, storedName);
        await using (var stream = File.Create(fullPath))
        {
            await content.CopyToAsync(stream, ct);
        }
        return $"{userId}/{kind}/{ownerId}/{storedName}";
    }

    public string? ResolveFullPath(string relativePath)
    {
        var root = Path.GetFullPath(UploadsRoot);
        var fullPath = Path.GetFullPath(Path.Combine(root, relativePath));
        // Block path traversal outside the uploads root.
        return fullPath.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            ? fullPath
            : null;
    }

    public bool Exists(string relativePath)
    {
        var fullPath = ResolveFullPath(relativePath);
        return fullPath is not null && File.Exists(fullPath);
    }

    public void Delete(string? relativePath)
    {
        if (string.IsNullOrEmpty(relativePath)) return;
        var fullPath = ResolveFullPath(relativePath);
        if (fullPath is not null && File.Exists(fullPath)) File.Delete(fullPath);
    }
}
