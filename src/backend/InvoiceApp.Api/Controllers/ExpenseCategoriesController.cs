using InvoiceApp.Application.Dtos;
using InvoiceApp.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace InvoiceApp.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/expense-categories")]
public class ExpenseCategoriesController(IExpenseCategoryService categories) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<List<ExpenseCategoryDto>>> GetAll(CancellationToken ct) =>
        Ok(await categories.ListAsync(User.GetUserId(), ct));

    [HttpGet("{id:int}")]
    public async Task<ActionResult<ExpenseCategoryDto>> GetById(int id, CancellationToken ct) =>
        Ok(await categories.GetAsync(User.GetUserId(), id, ct));

    [HttpPost]
    public async Task<ActionResult<ExpenseCategoryDto>> Create(CreateExpenseCategoryRequest req, CancellationToken ct)
    {
        var created = await categories.CreateAsync(User.GetUserId(), req, ct);
        return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<ExpenseCategoryDto>> Update(int id, UpdateExpenseCategoryRequest req, CancellationToken ct) =>
        Ok(await categories.UpdateAsync(User.GetUserId(), id, req, ct));

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        await categories.DeleteAsync(User.GetUserId(), id, ct);
        return NoContent();
    }
}
