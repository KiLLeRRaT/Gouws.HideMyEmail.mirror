using Gouws.HideMyEmail.Web.EmailRouting;

namespace Gouws.HideMyEmail.Web.Services;

internal static class ProviderResolution
{
	/// <summary>The named provider, or the only enabled one if none is named; else 400.</summary>
	public static IEmailRoutingProvider ResolveForRequest(
		this IEmailRoutingProviderRegistry registry, string? key)
	{
		if (!string.IsNullOrWhiteSpace(key))
		{
			try
			{
				return registry.Get(key.Trim());
			}
			catch (UnknownEmailRoutingProviderException ex)
			{
				throw new RequestValidationException("provider", ex.Message);
			}
		}

		var enabled = registry.GetEnabled();
		return enabled.Count switch
		{
			1 => enabled[0],
			0 => throw new RequestValidationException("provider",
				"No email routing provider is enabled."),
			_ => throw new RequestValidationException("provider",
				"More than one provider is enabled; specify which one."),
		};
	}

	/// <summary>The enabled provider an existing alias lives on; else a 502 failure.</summary>
	public static IEmailRoutingProvider ResolveForAlias(this IEmailRoutingProviderRegistry registry,
		string key) => registry.TryGet(key, out var provider)
			? provider
			: throw new EmailRoutingProviderException(key,
				$"Email routing provider '{key}' is not enabled.");

	/// <summary>
	/// Destinations of every enabled provider, one per address (ignoring case); verified if any
	/// provider has it verified.
	/// </summary>
	public static async Task<IReadOnlyList<RoutingDestination>> GetAllDestinationsAsync(
		this IEmailRoutingProviderRegistry registry, CancellationToken ct)
	{
		var all = new List<RoutingDestination>();
		foreach (var provider in registry.GetEnabled())
		{
			all.AddRange(await provider.GetDestinationsAsync(ct));
		}

		return all
			.GroupBy(d => d.Email, StringComparer.OrdinalIgnoreCase)
			.Select(g => g.FirstOrDefault(d => d.Verified) ?? g.First())
			.ToList();
	}

	/// <summary>Lower-cased domain if the provider serves it; else 400.</summary>
	public static async Task<string> RequireDomainAsync(this IEmailRoutingProvider provider,
		string? domain, CancellationToken ct)
	{
		var domains = await provider.GetDomainsAsync(ct);
		if (string.IsNullOrWhiteSpace(domain))
		{
			return domains.Count > 0
				? domains[0].Domain
				: throw new RequestValidationException("domain",
					$"Provider '{provider.Key}' has no domains.");
		}

		var normalized = domain.Trim().ToLowerInvariant();
		return domains.Any(d =>
				string.Equals(d.Domain, normalized, StringComparison.OrdinalIgnoreCase))
			? normalized
			: throw new RequestValidationException("domain",
				$"Domain '{normalized}' is not served by provider '{provider.Key}'.");
	}
}
