namespace InvoiceApp.Domain.Common;

/// <summary>
/// A business rule violation. Carries a stable machine-readable
/// <see cref="Code"/>; the message is always English. Clients localize
/// user-facing text from the code.
/// </summary>
public class DomainException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}
