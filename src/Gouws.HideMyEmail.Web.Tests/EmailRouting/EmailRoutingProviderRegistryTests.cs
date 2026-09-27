using FluentAssertions;
using Gouws.HideMyEmail.Web.EmailRouting;
using Gouws.HideMyEmail.Web.EmailRouting.Cloudflare;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Gouws.HideMyEmail.Web.Tests.EmailRouting;

public class EmailRoutingProviderRegistryTests
{
	private static ServiceProvider Build(Dictionary<string, string?> settings,
		Action<IServiceCollection>? extra = null)
	{
		var services = new ServiceCollection();
		services.AddSingleton<IConfiguration>(
			new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
		services.AddLogging();
		services.AddEmailRoutingProvider<AlphaProvider, SimpleOptions>(
			"EmailRouting:Providers:Alpha");
		services.AddEmailRoutingProvider<BetaProvider, SimpleOptions2>(
			"EmailRouting:Providers:Beta");
		extra?.Invoke(services);
		return services.BuildServiceProvider(validateScopes: true);
	}

	[Fact]
	public void GetEnabled_ReturnsOnlyProvidersWithEnabledTrue()
	{
		using var sp = Build(new()
		{
			["EmailRouting:Providers:Alpha:Enabled"] = "true",
			["EmailRouting:Providers:Beta:Enabled"] = "false",
		});
		using var scope = sp.CreateScope();

		var registry = scope.ServiceProvider.GetRequiredService<IEmailRoutingProviderRegistry>();

		registry.GetEnabled().Select(p => p.Key).Should().Equal("Alpha");
		registry.TryGet("beta", out _).Should().BeFalse();
	}

	[Fact]
	public void MissingSection_MeansDisabled()
	{
		using var sp = Build([]);
		using var scope = sp.CreateScope();

		scope.ServiceProvider.GetRequiredService<IEmailRoutingProviderRegistry>().GetEnabled()
			.Should().BeEmpty();
	}

	[Fact]
	public void Get_IsCaseInsensitive()
	{
		using var sp = Build(new() { ["EmailRouting:Providers:Alpha:Enabled"] = "true" });
		using var scope = sp.CreateScope();

		var registry = scope.ServiceProvider.GetRequiredService<IEmailRoutingProviderRegistry>();

		registry.Get("ALPHA").Should().BeOfType<AlphaProvider>();
	}

	[Theory]
	[InlineData("Beta")]
	[InlineData("Nope")]
	public void Get_UnknownOrDisabledKey_ThrowsClearError(string key)
	{
		using var sp = Build(new() { ["EmailRouting:Providers:Alpha:Enabled"] = "true" });
		using var scope = sp.CreateScope();
		var registry = scope.ServiceProvider.GetRequiredService<IEmailRoutingProviderRegistry>();

		var act = () => registry.Get(key);

		act.Should().Throw<UnknownEmailRoutingProviderException>()
			.WithMessage($"*'{key}' is not registered or not enabled*Enabled providers: Alpha*");
	}

	[Fact]
	public void EnabledCloudflareWithoutSecrets_FailsValidation()
	{
		using var sp = Build(new()
		{
			["EmailRouting:Providers:Cloudflare:Enabled"] = "true",
		}, s => s.AddCloudflareEmailRouting());

		var act = () => sp.GetRequiredService<IOptions<CloudflareOptions>>().Value;

		act.Should().Throw<OptionsValidationException>()
			.Which.Failures.Should().Contain(f => f.Contains("ApiToken"))
			.And.Contain(f => f.Contains("AccountId"))
			.And.Contain(f => f.Contains("zone"));
	}

	[Fact]
	public void DisabledCloudflareWithoutSecrets_IsFine()
	{
		using var sp = Build(new()
		{
			["EmailRouting:Providers:Cloudflare:Enabled"] = "false",
		}, s => s.AddCloudflareEmailRouting());

		var act = () => sp.GetRequiredService<IOptions<CloudflareOptions>>().Value;

		act.Should().NotThrow();
	}

	[Fact]
	public void EnabledCloudflare_BindsZones()
	{
		using var sp = Build(new()
		{
			["EmailRouting:Providers:Cloudflare:Enabled"] = "true",
			["EmailRouting:Providers:Cloudflare:ApiToken"] = "t",
			["EmailRouting:Providers:Cloudflare:AccountId"] = "a",
			["EmailRouting:Providers:Cloudflare:Zones:0:ZoneId"] = "z1",
			["EmailRouting:Providers:Cloudflare:Zones:0:Domain"] = "example.com",
		}, s => s.AddCloudflareEmailRouting());
		using var scope = sp.CreateScope();

		var registry = scope.ServiceProvider.GetRequiredService<IEmailRoutingProviderRegistry>();

		registry.Get("Cloudflare").Should().BeOfType<CloudflareEmailRoutingProvider>();
		sp.GetRequiredService<IOptions<CloudflareOptions>>().Value.Zones.Single().ZoneId
			.Should().Be("z1");
	}

	public sealed class SimpleOptions : EmailRoutingProviderOptions
	{
		public override IEnumerable<string> Validate() => [];
	}

	public sealed class SimpleOptions2 : EmailRoutingProviderOptions
	{
		public override IEnumerable<string> Validate() => [];
	}

	private abstract class NoopProvider(string key) : IEmailRoutingProvider
	{
		public string Key => key;

		public Task<IReadOnlyList<RoutingDomain>> GetDomainsAsync(CancellationToken ct) =>
			Task.FromResult<IReadOnlyList<RoutingDomain>>([]);

		public Task<IReadOnlyList<RoutingDestination>> GetDestinationsAsync(CancellationToken ct) =>
			Task.FromResult<IReadOnlyList<RoutingDestination>>([]);

		public Task<IReadOnlyList<RoutingRule>> ListRulesAsync(string domain,
			CancellationToken ct) => Task.FromResult<IReadOnlyList<RoutingRule>>([]);

		public Task<RoutingRule> CreateRuleAsync(CreateRoutingRule request, CancellationToken ct) =>
			throw new NotSupportedException();

		public Task<RoutingRule> UpdateRuleAsync(string domain, string ruleId,
			UpdateRoutingRule request, CancellationToken ct) => throw new NotSupportedException();

		public Task DeleteRuleAsync(string domain, string ruleId, CancellationToken ct) =>
			Task.CompletedTask;
	}

	private sealed class AlphaProvider() : NoopProvider("Alpha");

	private sealed class BetaProvider() : NoopProvider("Beta");
}
