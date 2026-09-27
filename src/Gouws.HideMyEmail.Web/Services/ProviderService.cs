using Gouws.HideMyEmail.Web.Data;
using Gouws.HideMyEmail.Web.Dtos;
using Gouws.HideMyEmail.Web.EmailRouting;
using Microsoft.EntityFrameworkCore;

namespace Gouws.HideMyEmail.Web.Services;

/// <summary>Enabled providers, their domains, and the destinations the caller may use.</summary>
public interface IProviderService
{
	Task<IReadOnlyList<ProviderDto>> GetProvidersAsync(CancellationToken ct);

	/// <summary>All destinations for admins; only the caller's own email otherwise.</summary>
	Task<IReadOnlyList<DestinationDto>> GetDestinationsAsync(string? provider,
		CancellationToken ct);
}

public sealed class ProviderService(
	HideMyEmailDbContext db,
	IEmailRoutingProviderRegistry registry,
	ICurrentUser currentUser) : IProviderService
{
	public async Task<IReadOnlyList<ProviderDto>> GetProvidersAsync(CancellationToken ct)
	{
		var result = new List<ProviderDto>();
		foreach (var provider in registry.GetEnabled())
		{
			var domains = await provider.GetDomainsAsync(ct);
			result.Add(new ProviderDto(provider.Key,
				domains.Select(d => new ProviderDomainDto(d.Domain)).ToList()));
		}

		return result;
	}

	public async Task<IReadOnlyList<DestinationDto>> GetDestinationsAsync(string? provider,
		CancellationToken ct)
	{
		var resolved = registry.ResolveForRequest(provider);
		var destinations = await resolved.GetDestinationsAsync(ct);
		if (!currentUser.IsAdmin)
		{
			var email = await db.Users
				.Where(u => u.Id == currentUser.Id)
				.Select(u => u.Email)
				.SingleAsync(ct);
			destinations = destinations
				.Where(d => string.Equals(d.Email, email, StringComparison.OrdinalIgnoreCase))
				.ToList();
		}

		return destinations.Select(d => new DestinationDto(d.Email, d.Verified)).ToList();
	}
}
