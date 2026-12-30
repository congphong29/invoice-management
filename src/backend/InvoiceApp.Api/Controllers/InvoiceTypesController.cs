using InvoiceApp.Application.Dtos;
using InvoiceApp.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace InvoiceApp.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/invoice-types")]
public class InvoiceTypesController(IInvoiceTypeService types) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<List<InvoiceTypeDto>>> GetAll(CancellationToken ct) =>
        Ok(await types.ListAsync(User.GetUserId(), ct));

    [HttpGet("{id:int}")]
    public async Task<ActionResult<InvoiceTypeDto>> GetById(int id, CancellationToken ct) =>
        Ok(await types.GetAsync(User.GetUserId(), id, ct));

    [HttpPost]
    public async Task<ActionResult<InvoiceTypeDto>> Create(CreateInvoiceTypeRequest req, CancellationToken ct)
    {
        var created = await types.CreateAsync(User.GetUserId(), req, ct);
        return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<InvoiceTypeDto>> Update(int id, UpdateInvoiceTypeRequest req, CancellationToken ct) =>
        Ok(await types.UpdateAsync(User.GetUserId(), id, req, ct));

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        await types.DeleteAsync(User.GetUserId(), id, ct);
        return NoContent();
    }
}
