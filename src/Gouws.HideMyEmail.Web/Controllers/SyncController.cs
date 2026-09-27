using Gouws.HideMyEmail.Web.Dtos;
using Gouws.HideMyEmail.Web.Entities;
using Gouws.HideMyEmail.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Gouws.HideMyEmail.Web.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = AppRoles.Admin)]
public sealed class SyncController(ISyncService sync) : ControllerBase
{
	[HttpPost]
	public Task<SyncResultDto> Sync(
		[FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] SyncRequest? request,
		CancellationToken ct) => sync.SyncAsync(request ?? new SyncRequest(), ct);
}
