using Gouws.HideMyEmail.Web.Dtos;
using Gouws.HideMyEmail.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace Gouws.HideMyEmail.Web.Controllers;

[ApiController]
[Route("api/[controller]")]
public sealed class VersionController(IWebHostEnvironment env) : ControllerBase
{
	/// <summary>The running app's version and environment; requires an authenticated user.</summary>
	[HttpGet]
	public VersionDto Get() => new(AppVersion.Version, AppVersion.InformationalVersion,
		env.EnvironmentName, env.IsProduction());
}
