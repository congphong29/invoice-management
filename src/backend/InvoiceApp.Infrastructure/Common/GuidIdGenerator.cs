using InvoiceApp.Application.Abstractions;

namespace InvoiceApp.Infrastructure.Common;

/// <summary>Default IIdGenerator backed by Guid.NewGuid (stateless singleton).</summary>
public class GuidIdGenerator : IIdGenerator
{
    public Guid NewGuid() => Guid.NewGuid();
}
