using Gouws.HideMyEmail.Web.Dtos;
using Gouws.HideMyEmail.Web.Entities;
using Gouws.HideMyEmail.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Gouws.HideMyEmail.Web.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = AppRoles.Admin)]
public sealed class UsersController(IUserService users) : ControllerBase
{
	[HttpGet]
	public Task<IReadOnlyList<UserDto>> List(CancellationToken ct) => users.ListAsync(ct);

	[HttpPost]
	public async Task<ActionResult<UserDto>> Create(CreateUserRequest request, CancellationToken ct)
	{
		var user = await users.CreateAsync(request, ct);
		return Created($"/api/users/{Uri.EscapeDataString(user.Id)}", user);
	}

	[HttpPatch("{id}")]
	public Task<UserDto> Update(string id, UpdateUserRequest request, CancellationToken ct) =>
		users.UpdateAsync(id, request, ct);

	[HttpGet("{id}/destinations")]
	public Task<IReadOnlyList<DestinationDto>> Destinations(string id, CancellationToken ct) =>
		users.GetDestinationsAsync(id, ct);

	[HttpDelete("{id}")]
	public async Task<IActionResult> Delete(string id, CancellationToken ct)
	{
		await users.DeleteAsync(id, ct);
		return NoContent();
	}
}
