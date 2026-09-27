using Gouws.HideMyEmail.Web.Dtos;
using Gouws.HideMyEmail.Web.Services;
using Microsoft.AspNetCore.Mvc;

namespace Gouws.HideMyEmail.Web.Controllers;

[ApiController]
[Route("api/[controller]")]
public sealed class ProvidersController(IProviderService providers) : ControllerBase
{
	[HttpGet]
	public Task<IReadOnlyList<ProviderDto>> List(CancellationToken ct) =>
		providers.GetProvidersAsync(ct);
}

[ApiController]
[Route("api/[controller]")]
public sealed class DestinationsController(IProviderService providers) : ControllerBase
{
	[HttpGet]
	public Task<IReadOnlyList<DestinationDto>> List([FromQuery] string? provider,
		CancellationToken ct) => providers.GetDestinationsAsync(provider, ct);
}
