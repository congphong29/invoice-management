namespace InvoiceApp.Application.Services;

/// <summary>Stateless image-extension validator; registered as a singleton.</summary>
public class ImageFileValidator : IImageFileValidator
{
    private static readonly HashSet<string> AllowedExtensions =
        new(StringComparer.OrdinalIgnoreCase) { ".jpg", ".jpeg", ".png", ".webp", ".gif", ".bmp" };

    public string SupportedExtensionsText => string.Join(", ", AllowedExtensions);

    public bool IsSupported(string fileName) =>
        AllowedExtensions.Contains(Path.GetExtension(fileName));
}
