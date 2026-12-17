using Gouws.HideMyEmail.Web.EmailRouting;
using Microsoft.Extensions.DependencyInjection;

namespace Gouws.HideMyEmail.Web.Tests.TestSupport;

/// <summary>A second enabled provider, for destinations merged across providers.</summary>
public sealed class SecondProvider : IEmailRoutingProvider
{
	public const string SectionName = "EmailRouting:Providers:Second";

	public string Key => "Second";

	public int DestinationCalls { get; private set; }

	public List<RoutingDestination> Destinations { get; } = [];

	public static SecondProvider Register(HideMyEmailFactory factory,
		params RoutingDestination[] destinations)
	{
		var provider = new SecondProvider();
		provider.Destinations.AddRange(destinations);
		factory.Settings[$"{SectionName}:Enabled"] = "true";
		factory.ConfigureServices += services => services
			.AddSingleton(provider)
			.AddEmailRoutingProvider<SecondProvider, SecondOptions>(SectionName);
		return provider;
	}

	public Task<IReadOnlyList<RoutingDestination>> GetDestinationsAsync(CancellationToken ct)
	{
		DestinationCalls++;
		return Task.FromResult<IReadOnlyList<RoutingDestination>>(Destinations.ToList());
	}

	public Task<IReadOnlyList<RoutingDomain>> GetDomainsAsync(CancellationToken ct) =>
		throw new NotSupportedException();

	public Task<IReadOnlyList<RoutingRule>> ListRulesAsync(string domain, CancellationToken ct) =>
		throw new NotSupportedException();

	public Task<RoutingRule> CreateRuleAsync(CreateRoutingRule request, CancellationToken ct) =>
		throw new NotSupportedException();

	public Task<RoutingRule> UpdateRuleAsync(string domain, string ruleId,
		UpdateRoutingRule request, CancellationToken ct) => throw new NotSupportedException();

	public Task DeleteRuleAsync(string domain, string ruleId, CancellationToken ct) =>
		throw new NotSupportedException();
}

public sealed class SecondOptions : EmailRoutingProviderOptions
{
	public override IEnumerable<string> Validate() => [];
}
