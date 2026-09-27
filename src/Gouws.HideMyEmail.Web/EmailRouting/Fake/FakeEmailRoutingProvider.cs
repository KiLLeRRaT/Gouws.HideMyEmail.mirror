using System.Net;
using Microsoft.Extensions.Options;

namespace Gouws.HideMyEmail.Web.EmailRouting.Fake;

/// <summary>Thread-safe in-memory provider for local development and demos.</summary>
public sealed class FakeEmailRoutingProvider : IEmailRoutingProvider
{
	public const string ProviderKey = "Fake";

	private readonly object _gate = new();
	private readonly List<string> _domains;
	private readonly List<string> _destinations;
	private readonly Dictionary<string, RoutingRule> _rules = new(StringComparer.Ordinal);

	public FakeEmailRoutingProvider(IOptions<FakeOptions> options)
	{
		var value = options.Value;
		_domains = value.Domains
			.Where(d => !string.IsNullOrWhiteSpace(d))
			.Select(d => d.Trim().ToLowerInvariant())
			.Distinct()
			.ToList();
		_destinations = value.Destinations
			.Where(d => !string.IsNullOrWhiteSpace(d))
			.Select(d => d.Trim())
			.Distinct(StringComparer.OrdinalIgnoreCase)
			.ToList();

		if (value.SeedSampleRules && _domains.Count > 0)
		{
			Seed(_domains[0], _destinations.FirstOrDefault() ?? $"me@{_domains[0]}");
		}
	}

	public string Key => ProviderKey;

	public Task<IReadOnlyList<RoutingDomain>> GetDomainsAsync(CancellationToken ct) =>
		Task.FromResult<IReadOnlyList<RoutingDomain>>(
			_domains.Select(d => new RoutingDomain(d)).ToList());

	public Task<IReadOnlyList<RoutingDestination>> GetDestinationsAsync(CancellationToken ct) =>
		Task.FromResult<IReadOnlyList<RoutingDestination>>(
			_destinations.Select(d => new RoutingDestination(d, true)).ToList());

	public Task<IReadOnlyList<RoutingRule>> ListRulesAsync(string domain, CancellationToken ct)
	{
		RequireDomain(domain);
		lock (_gate)
		{
			return Task.FromResult<IReadOnlyList<RoutingRule>>(_rules.Values
				.Where(r => string.Equals(r.Domain, domain, StringComparison.OrdinalIgnoreCase))
				.ToList());
		}
	}

	public Task<RoutingRule> CreateRuleAsync(CreateRoutingRule request, CancellationToken ct)
	{
		RequireDomain(request.Domain);
		lock (_gate)
		{
			if (_rules.Values.Any(r => r.TryGetSimpleForward(out var address, out _)
				&& string.Equals(address, request.Address, StringComparison.OrdinalIgnoreCase)))
			{
				throw new EmailRoutingProviderException(ProviderKey,
					$"A rule for '{request.Address}' already exists.", HttpStatusCode.Conflict,
					["Duplicate rule."]);
			}

			var rule = RoutingRule.SimpleForward(NewId(), request.Domain.ToLowerInvariant(),
				request.Name, request.Enabled, request.Address, request.ForwardTo);
			_rules[rule.Id] = rule;
			return Task.FromResult(rule);
		}
	}

	public Task<RoutingRule> UpdateRuleAsync(string domain, string ruleId,
		UpdateRoutingRule request, CancellationToken ct)
	{
		RequireDomain(domain);
		lock (_gate)
		{
			if (!_rules.ContainsKey(ruleId))
			{
				throw new EmailRoutingProviderException(ProviderKey,
					$"Rule '{ruleId}' does not exist.", HttpStatusCode.NotFound, ["Not found."]);
			}

			var rule = RoutingRule.SimpleForward(ruleId, domain.ToLowerInvariant(), request.Name,
				request.Enabled, request.Address, request.ForwardTo);
			_rules[ruleId] = rule;
			return Task.FromResult(rule);
		}
	}

	public Task DeleteRuleAsync(string domain, string ruleId, CancellationToken ct)
	{
		lock (_gate)
		{
			_rules.Remove(ruleId);
		}

		return Task.CompletedTask;
	}

	private void Seed(string domain, string forwardTo)
	{
		foreach (var (local, name) in new[]
		{
			("newsletter.otter.417", "Newsletters"),
			("shopping.maple.082", "Online shopping"),
		})
		{
			var rule = RoutingRule.SimpleForward(NewId(), domain, name, true, $"{local}@{domain}",
				forwardTo);
			_rules[rule.Id] = rule;
		}

		// Not importable: demonstrates a skipped rule on sync.
		var drop = new RoutingRule(NewId(), domain, "Drop spam", true,
			[new RoutingMatcher("literal", "to", $"spam@{domain}")],
			[new RoutingAction("drop", [])]);
		_rules[drop.Id] = drop;
	}

	private void RequireDomain(string domain)
	{
		if (!_domains.Contains(domain.ToLowerInvariant()))
		{
			throw new EmailRoutingProviderException(ProviderKey,
				$"Domain '{domain}' is not configured.", HttpStatusCode.NotFound,
				["Unknown domain."]);
		}
	}

	private static string NewId() => Guid.NewGuid().ToString("N");
}
