using InvoiceApp.Application.Abstractions;
using InvoiceApp.Application.Common;
using InvoiceApp.Application.Dtos;
using InvoiceApp.Domain.Invoices;

namespace InvoiceApp.Application.Services;

/// <summary>Use cases for invoice types (categories).</summary>
public class InvoiceTypeService(
    IInvoiceTypeRepository types,
    IImageStorage storage,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : IInvoiceTypeService
{
    public async Task<List<InvoiceTypeDto>> ListAsync(int userId, CancellationToken ct)
    {
        var owned = await types.ListOwnedAsync(userId, ct);
        return owned.Select(ToDto).ToList();
    }

    public async Task<InvoiceTypeDto> GetAsync(int userId, int id, CancellationToken ct)
    {
        var type = await GetOwnedOrThrowAsync(userId, id, includeInvoices: true, ct);
        return ToDto(type);
    }

    public async Task<InvoiceTypeDto> CreateAsync(int userId, CreateInvoiceTypeRequest req, CancellationToken ct)
    {
        var name = RequireName(req.Name);
        if (await types.NameExistsAsync(userId, name, excludeId: null, ct))
            throw AlreadyExists(name);

        var type = new InvoiceType { UserId = userId, Name = name, Description = req.Description?.Trim(), CreatedAt = clock.GetUtcNow().UtcDateTime };
        types.Add(type);
        await unitOfWork.SaveChangesAsync(ct);
        return ToDto(type);
    }

    public async Task<InvoiceTypeDto> UpdateAsync(int userId, int id, UpdateInvoiceTypeRequest req, CancellationToken ct)
    {
        var type = await GetOwnedOrThrowAsync(userId, id, includeInvoices: true, ct);
        var name = RequireName(req.Name);
        if (await types.NameExistsAsync(userId, name, excludeId: id, ct))
            throw AlreadyExists(name);

        type.Name = name;
        type.Description = req.Description?.Trim();
        await unitOfWork.SaveChangesAsync(ct);
        return ToDto(type);
    }

    public async Task DeleteAsync(int userId, int id, CancellationToken ct)
    {
        var type = await GetOwnedOrThrowAsync(userId, id, includeInvoices: true, ct);
        foreach (var invoice in type.Invoices)
            storage.Delete(invoice.ImagePath);
        types.Remove(type); // cascades to invoices
        await unitOfWork.SaveChangesAsync(ct);
    }

    private async Task<InvoiceType> GetOwnedOrThrowAsync(int userId, int id, bool includeInvoices, CancellationToken ct) =>
        await types.GetOwnedAsync(id, userId, includeInvoices, ct)
        ?? throw AppException.NotFound(ErrorCodes.InvoiceTypeNotFound, $"Invoice type #{id} was not found.");

    private static string RequireName(string? name)
    {
        var trimmed = name?.Trim();
        if (string.IsNullOrWhiteSpace(trimmed))
            throw AppException.BadRequest(ErrorCodes.InvoiceTypeNameRequired, "The invoice type name must not be empty.");
        return trimmed;
    }

    private static AppException AlreadyExists(string name) =>
        AppException.Conflict(ErrorCodes.InvoiceTypeAlreadyExists, $"Invoice type '{name}' already exists.");

    private static InvoiceTypeDto ToDto(InvoiceType t) =>
        new(t.Id, t.Name, t.Description, t.Invoices.Count, t.CreatedAt);
}

/// <summary>Use cases for invoices inside one invoice type.</summary>
public class InvoiceService(
    IInvoiceTypeRepository types,
    IInvoiceRepository invoices,
    IInvoiceProcessingService processing,
    IImageStorage storage,
    IExcelExporter excel,
    IImageFileValidator imageValidator,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : IInvoiceService
{

    public async Task<List<InvoiceDto>> ListByTypeAsync(int userId, int typeId, CancellationToken ct)
    {
        await EnsureTypeOwnedAsync(userId, typeId, ct);
        var rows = await invoices.ListByTypeAsync(userId, typeId, newestFirst: true, ct);
        return rows.Select(InvoiceDto.From).ToList();
    }

    /// <summary>Uploads several images at once; one image = one row, parsed immediately, errors reported per image.</summary>
    public async Task<UploadResultDto> UploadAsync(int userId, int typeId, IReadOnlyList<UploadedFile> files, CancellationToken ct)
    {
        await EnsureTypeOwnedAsync(userId, typeId, ct);
        if (files.Count == 0)
            throw AppException.BadRequest(ErrorCodes.NoFilesUploaded, "No invoice image was selected.");

        var created = new List<Invoice>();
        foreach (var file in files)
        {
            var invoice = new Invoice
            {
                UserId = userId,
                InvoiceTypeId = typeId,
                Source = InvoiceSource.Image,
                OriginalFileName = file.FileName,
                Status = InvoiceStatus.Pending,
                CreatedAt = clock.GetUtcNow().UtcDateTime
            };

            if (!imageValidator.IsSupported(file.FileName))
            {
                invoice.MarkParseError(
                    ErrorCodes.UnsupportedImageFile,
                    $"File '{file.FileName}' is not a supported image ({imageValidator.SupportedExtensionsText}).");
                invoices.Add(invoice);
                await unitOfWork.SaveChangesAsync(ct);
                created.Add(invoice);
                continue;
            }

            invoice.ImagePath = await storage.SaveAsync(userId, "invoices", typeId, file.FileName, file.Content, ct);
            invoices.Add(invoice);
            await unitOfWork.SaveChangesAsync(ct);

            await processing.ParseAndSaveAsync(invoice, ct);
            created.Add(invoice);
        }

        var dtos = created.Select(InvoiceDto.From).ToList();
        return new UploadResultDto(
            dtos,
            dtos.Count(d => d.Status == "parsed"),
            dtos.Count(d => d.Status == "error"));
    }

    /// <summary>Creates a manually entered invoice (no image). Manual rows are directly editable.</summary>
    public async Task<InvoiceDto> CreateManualAsync(int userId, int typeId, UpsertManualInvoiceRequest req, CancellationToken ct)
    {
        await EnsureTypeOwnedAsync(userId, typeId, ct);
        ValidateManual(req);

        var invoice = new Invoice
        {
            UserId = userId,
            InvoiceTypeId = typeId,
            Source = InvoiceSource.Manual,
            Status = InvoiceStatus.Manual,
            CreatedAt = clock.GetUtcNow().UtcDateTime
        };
        ApplyManual(invoice, req);
        invoices.Add(invoice);
        await unitOfWork.SaveChangesAsync(ct);
        return InvoiceDto.From(invoice);
    }

    /// <summary>
    /// Directly edits a MANUAL invoice. Image-parsed rows are rejected by the
    /// domain rule: re-read the original image to update them.
    /// </summary>
    public async Task<InvoiceDto> UpdateManualAsync(int userId, int typeId, int invoiceId, UpsertManualInvoiceRequest req, CancellationToken ct)
    {
        var invoice = await GetOwnedOrThrowAsync(userId, typeId, invoiceId, ct);
        invoice.EnsureDirectlyEditable();
        ValidateManual(req);

        ApplyManual(invoice, req);
        await unitOfWork.SaveChangesAsync(ct);
        return InvoiceDto.From(invoice);
    }

    /// <summary>
    /// Updates the manually entered extra fee. Applies to every invoice
    /// (any type, manual or image-parsed) and is directly editable because
    /// it is manual input, not parsed data. Grand total = total + extra fee.
    /// </summary>
    public async Task<InvoiceDto> UpdateExtraFeeAsync(int userId, int typeId, int invoiceId, UpdateExtraFeeRequest req, CancellationToken ct)
    {
        var invoice = await GetOwnedOrThrowAsync(userId, typeId, invoiceId, ct);
        if (req.ExtraFee < 0)
            throw AppException.BadRequest(ErrorCodes.AmountNegative, "The extra fee must not be negative.");
        invoice.UpdateExtraFee(req.ExtraFee, req.ExtraFeeNote);
        await unitOfWork.SaveChangesAsync(ct);
        return InvoiceDto.From(invoice);
    }

    /// <summary>Re-reads the original image (the only way to update an image-parsed row).</summary>
    public async Task<InvoiceDto> ReparseAsync(int userId, int typeId, int invoiceId, CancellationToken ct)
    {
        var invoice = await GetOwnedOrThrowAsync(userId, typeId, invoiceId, ct);
        if (invoice.Source == InvoiceSource.Manual)
            throw AppException.BadRequest(ErrorCodes.ManualRowHasNoImage, "A manually entered invoice has no image to re-read. Edit it directly.");
        if (string.IsNullOrEmpty(invoice.ImagePath))
            throw AppException.BadRequest(ErrorCodes.RowHasNoValidImage, "This invoice has no valid image to re-read. Delete it and upload a supported image.");

        await processing.ParseAndSaveAsync(invoice, ct);
        return InvoiceDto.From(invoice);
    }

    public async Task DeleteAsync(int userId, int typeId, int invoiceId, CancellationToken ct)
    {
        var invoice = await GetOwnedOrThrowAsync(userId, typeId, invoiceId, ct);
        storage.Delete(invoice.ImagePath);
        invoices.Remove(invoice);
        await unitOfWork.SaveChangesAsync(ct);
    }

    /// <summary>Exports one invoice type to Excel (.xlsx): one image = one row.</summary>
    public async Task<ExcelFile> ExportExcelAsync(int userId, int typeId, CancellationToken ct)
    {
        var type = await types.GetOwnedAsync(typeId, userId, includeInvoices: false, ct)
            ?? throw AppException.NotFound(ErrorCodes.InvoiceTypeNotFound, $"Invoice type #{typeId} was not found.");
        var rows = await invoices.ListByTypeAsync(userId, typeId, newestFirst: false, ct);
        return excel.ExportInvoices(type, rows);
    }

    /// <summary>Resolves the stored image of an owned invoice for download.</summary>
    public async Task<string> GetImageFullPathAsync(int userId, int invoiceId, CancellationToken ct)
    {
        var invoice = await invoices.GetOwnedByIdAsync(invoiceId, userId, ct);
        if (invoice is null || string.IsNullOrEmpty(invoice.ImagePath))
            throw AppException.NotFound(ErrorCodes.ImageNotFound, "The invoice image was not found.");
        return ResolveExistingImage(invoice.ImagePath);
    }

    internal string ResolveExistingImage(string relativePath)
    {
        var fullPath = storage.ResolveFullPath(relativePath);
        if (fullPath is null)
            throw AppException.NotFound(ErrorCodes.ImageNotFound, "The image was not found.");
        if (!storage.Exists(relativePath))
            throw AppException.NotFound(ErrorCodes.StoredImageMissing, "The image file no longer exists on the server.");
        return fullPath;
    }

    private async Task EnsureTypeOwnedAsync(int userId, int typeId, CancellationToken ct)
    {
        if (!await types.ExistsOwnedAsync(typeId, userId, ct))
            throw AppException.NotFound(ErrorCodes.InvoiceTypeNotFound, $"Invoice type #{typeId} was not found.");
    }

    private async Task<Invoice> GetOwnedOrThrowAsync(int userId, int typeId, int invoiceId, CancellationToken ct) =>
        await invoices.GetOwnedAsync(invoiceId, typeId, userId, ct)
        ?? throw AppException.NotFound(ErrorCodes.InvoiceNotFound, $"Invoice #{invoiceId} was not found in type #{typeId}.");

    private static void ValidateManual(UpsertManualInvoiceRequest req)
    {
        if (req.SubTotal < 0 || req.TaxAmount < 0 || req.TotalAmount < 0 || req.ExtraFee < 0)
            throw AppException.BadRequest(ErrorCodes.AmountNegative, "Amounts must not be negative.");
    }

    private static void ApplyManual(Invoice invoice, UpsertManualInvoiceRequest req)
    {
        invoice.Vendor = req.Vendor?.Trim();
        invoice.InvoiceNumber = req.InvoiceNumber?.Trim();
        invoice.InvoiceDate = req.InvoiceDate;
        invoice.SubTotal = req.SubTotal;
        invoice.TaxAmount = req.TaxAmount;
        invoice.TotalAmount = req.TotalAmount;
        invoice.ExtraFee = req.ExtraFee;
        invoice.ExtraFeeNote = req.ExtraFeeNote?.Trim();
        invoice.Currency = string.IsNullOrWhiteSpace(req.Currency) ? "VND" : req.Currency.Trim();
    }
}
