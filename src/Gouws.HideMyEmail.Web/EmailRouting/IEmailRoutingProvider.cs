namespace Gouws.HideMyEmail.Web.EmailRouting;

/// <summary>
/// An external service that routes mail for aliases. Failures throw
/// <see cref="EmailRoutingProviderException"/>.
/// </summary>
public interface IEmailRoutingProvider
{
	/// <summary>Stable key stored on each alias, e.g. <c>Cloudflare</c>.</summary>
	string Key { get; }

	Task<IReadOnlyList<RoutingDomain>> GetDomainsAsync(CancellationToken ct);

	Task<IReadOnlyList<RoutingDestination>> GetDestinationsAsync(CancellationToken ct);

	Task<IReadOnlyList<RoutingRule>> ListRulesAsync(string domain, CancellationToken ct);

	Task<RoutingRule> CreateRuleAsync(CreateRoutingRule request, CancellationToken ct);

	/// <summary>Replaces the whole rule.</summary>
	Task<RoutingRule> UpdateRuleAsync(string domain, string ruleId, UpdateRoutingRule request,
		CancellationToken ct);

	/// <summary>Deletes a rule; a rule that no longer exists counts as success.</summary>
	Task DeleteRuleAsync(string domain, string ruleId, CancellationToken ct);
}
