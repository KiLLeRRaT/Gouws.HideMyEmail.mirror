using Gouws.HideMyEmail.Web.Dtos;
using Gouws.HideMyEmail.Web.Services;
using Microsoft.AspNetCore.Mvc;

namespace Gouws.HideMyEmail.Web.Controllers;

[ApiController]
[Route("api/[controller]")]
public sealed class AliasesController(IAliasService aliases) : ControllerBase
{
	[HttpGet]
	public Task<IReadOnlyList<AliasDto>> List([FromQuery] AliasQuery query, CancellationToken ct) =>
		aliases.ListAsync(query, ct);

	[HttpGet("{id:int}")]
	public Task<AliasDto> Get(int id, CancellationToken ct) => aliases.GetAsync(id, ct);

	[HttpGet("suggestion")]
	public Task<AliasSuggestionDto> Suggestion([FromQuery] string? domain,
		[FromQuery] string? provider, CancellationToken ct) =>
		aliases.SuggestAsync(provider, domain, ct);

	[HttpPost]
	public async Task<ActionResult<AliasDto>> Create(CreateAliasRequest request,
		CancellationToken ct)
	{
		var alias = await aliases.CreateAsync(request, ct);
		return CreatedAtAction(nameof(Get), new { id = alias.Id }, alias);
	}

	[HttpPatch("{id:int}")]
	public Task<AliasDto> Update(int id, UpdateAliasRequest request, CancellationToken ct) =>
		aliases.UpdateAsync(id, request, ct);

	[HttpDelete("{id:int}")]
	public async Task<IActionResult> Delete(int id, CancellationToken ct)
	{
		await aliases.DeleteAsync(id, ct);
		return NoContent();
	}
}
