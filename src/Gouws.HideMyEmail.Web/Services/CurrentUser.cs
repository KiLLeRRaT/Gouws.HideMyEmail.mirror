using System.Security.Claims;
using Gouws.HideMyEmail.Web.Entities;

namespace Gouws.HideMyEmail.Web.Services;

/// <summary>The authenticated caller of the current request.</summary>
public interface ICurrentUser
{
	/// <summary>Identity user id.</summary>
	/// <exception cref="InvalidOperationException">No authenticated user.</exception>
	string Id { get; }

	bool IsAdmin { get; }
}

internal sealed class HttpContextCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
	private ClaimsPrincipal Principal => accessor.HttpContext?.User
		?? throw new InvalidOperationException("No HTTP context.");

	public string Id => Principal.FindFirstValue(ClaimTypes.NameIdentifier)
		?? throw new InvalidOperationException("No authenticated user.");

	public bool IsAdmin => Principal.IsInRole(AppRoles.Admin);
}
