using System.Net;
using Gouws.HideMyEmail.Web.EmailRouting;
using Microsoft.Extensions.DependencyInjection;

namespace Gouws.HideMyEmail.Web.Tests.TestSupport;

/// <summary>A provider whose mutating/list calls always fail, for 502 mapping tests.</summary>
public sealed class BrokenProvider : IEmailRoutingProvider
{
	public const string ProviderKey = "Broken";
	public const string Domain = "broken.test";
	public const string SectionName = "EmailRouting:Providers:Broken";

	public string Key => ProviderKey;

	public static void Register(HideMyEmailFactory factory)
	{
		factory.Settings[$"{SectionName}:Enabled"] = "true";
		factory.ConfigureServices += services => services
			.AddEmailRoutingProvider<BrokenProvider, BrokenOptions>(SectionName,
				ServiceLifetime.Singleton);
	}

	public Task<IReadOnlyList<RoutingDomain>> GetDomainsAsync(CancellationToken ct) =>
		Task.FromResult<IReadOnlyList<RoutingDomain>>([new RoutingDomain(Domain)]);

	public Task<IReadOnlyList<RoutingDestination>> GetDestinationsAsync(CancellationToken ct) =>
		Task.FromResult<IReadOnlyList<RoutingDestination>>(
			[
				new RoutingDestination(HideMyEmailFactory.AdminEmail, true),
				new RoutingDestination("alice@example.test", true),
			]);

	public Task<IReadOnlyList<RoutingRule>> ListRulesAsync(string domain, CancellationToken ct) =>
		throw Failure();

	public Task<RoutingRule> CreateRuleAsync(CreateRoutingRule request, CancellationToken ct) =>
		throw Failure();

	public Task<RoutingRule> UpdateRuleAsync(string domain, string ruleId,
		UpdateRoutingRule request, CancellationToken ct) => throw Failure();

	public Task DeleteRuleAsync(string domain, string ruleId, CancellationToken ct) =>
		throw Failure();

	private static EmailRoutingProviderException Failure() => new(ProviderKey,
		"Upstream exploded.", HttpStatusCode.InternalServerError, ["[1000] boom"]);
}

public sealed class BrokenOptions : EmailRoutingProviderOptions
{
	public override IEnumerable<string> Validate() => [];
}
