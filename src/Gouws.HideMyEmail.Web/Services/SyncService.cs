using Gouws.HideMyEmail.Web.Data;
using Gouws.HideMyEmail.Web.Dtos;
using Gouws.HideMyEmail.Web.EmailRouting;
using Gouws.HideMyEmail.Web.Entities;
using Microsoft.EntityFrameworkCore;

namespace Gouws.HideMyEmail.Web.Services;

/// <summary>Imports provider rules into the local index (admin only).</summary>
public interface ISyncService
{
	/// <summary>
	/// Upserts plain forwarding rules keyed on (Provider, ProviderRuleId) and flags local aliases
	/// whose rule is gone. New aliases are owned by the calling admin. Rules addressed to another
	/// domain than the zone are skipped.
	/// </summary>
	/// <exception cref="EmailRoutingProviderException">Every requested domain failed.</exception>
	Task<SyncResultDto> SyncAsync(SyncRequest request, CancellationToken ct);
}

public sealed class SyncService(
	HideMyEmailDbContext db,
	IEmailRoutingProviderRegistry registry,
	ICurrentUser currentUser,
	TimeProvider timeProvider,
	ILogger<SyncService> logger) : ISyncService
{
	public async Task<SyncResultDto> SyncAsync(SyncRequest request, CancellationToken ct)
	{
		if (!currentUser.IsAdmin)
		{
			throw new ForbiddenException("Only admins can sync.");
		}

		var targets = await ResolveTargetsAsync(request, ct);
		var tally = new Tally();
		EmailRoutingProviderException? firstFailure = null;
		var failures = 0;

		foreach (var (provider, domain) in targets)
		{
			IReadOnlyList<RoutingRule> rules;
			try
			{
				rules = await provider.ListRulesAsync(domain, ct);
			}
			catch (EmailRoutingProviderException ex)
			{
				logger.LogWarning(ex, "Sync of {Provider}/{Domain} failed", provider.Key, domain);
				tally.Errors.Add($"{provider.Key}/{domain}: {ex.Message}");
				firstFailure ??= ex;
				failures++;
				continue;
			}

			await SyncDomainAsync(provider.Key, domain, rules, tally, ct);
		}

		if (failures > 0 && failures == targets.Count)
		{
			throw firstFailure!;
		}

		return new SyncResultDto(tally.Imported, tally.Updated, tally.Unchanged, tally.Skipped,
			tally.Missing, tally.Errors);
	}

	private async Task SyncDomainAsync(string providerKey, string domain,
		IReadOnlyList<RoutingRule> rules, Tally tally, CancellationToken ct)
	{
		var now = timeProvider.GetUtcNow().UtcDateTime;
		var local = await db.EmailAliases
			.Where(a => a.Provider == providerKey && a.Domain == domain)
			.ToListAsync(ct);
		var byRuleId = local.ToDictionary(a => a.ProviderRuleId, StringComparer.Ordinal);
		var seenAddresses = new HashSet<string>(StringComparer.Ordinal);

		foreach (var rule in rules)
		{
			// A rule addressed outside the zone being synced is never imported under it.
			if (!rule.TryGetSimpleForward(out var rawAddress, out var forwardTo)
				|| !AliasAddress.TrySplit(rawAddress.ToLowerInvariant(), out var localPart,
					out var addressDomain)
				|| addressDomain != domain)
			{
				tally.Skipped++;
				continue;
			}

			var address = $"{localPart}@{addressDomain}";
			if (!seenAddresses.Add(address))
			{
				tally.Skipped++;
				tally.Errors.Add($"{providerKey}/{domain}: more than one rule for '{address}'.");
				continue;
			}

			var label = string.IsNullOrWhiteSpace(rule.Name) ? null : rule.Name.Trim();

			if (!byRuleId.TryGetValue(rule.Id, out var alias))
			{
				alias = await db.EmailAliases.FirstOrDefaultAsync(a => a.Address == address, ct);
				if (alias is not null && alias.Provider != providerKey)
				{
					tally.Errors.Add($"{providerKey}/{domain}: '{address}' already belongs to "
						+ $"{alias.Provider}.");
					continue;
				}
			}

			if (alias is null)
			{
				db.EmailAliases.Add(new EmailAlias
				{
					OwnerId = currentUser.Id,
					Address = address,
					LocalPart = localPart,
					Domain = addressDomain,
					ForwardTo = forwardTo,
					Label = label,
					IsEnabled = rule.Enabled,
					Provider = providerKey,
					ProviderRuleId = rule.Id,
					Source = AliasSource.Imported,
					CreatedUtc = now,
					UpdatedUtc = now,
					LastSyncedUtc = now,
				});
				tally.Imported++;
				continue;
			}

			var changed = alias.ProviderRuleId != rule.Id
				|| alias.Address != address
				|| alias.ForwardTo != forwardTo
				|| alias.Label != label
				|| alias.IsEnabled != rule.Enabled
				|| alias.IsMissingAtProvider;
			alias.LastSyncedUtc = now;
			if (!changed)
			{
				tally.Unchanged++;
				continue;
			}

			// Relinks a local alias whose rule was recreated at the provider under a new id.
			alias.ProviderRuleId = rule.Id;
			alias.Address = address;
			alias.LocalPart = localPart;
			alias.Domain = addressDomain;
			alias.ForwardTo = forwardTo;
			alias.Label = label;
			alias.IsEnabled = rule.Enabled;
			alias.IsMissingAtProvider = false;
			alias.UpdatedUtc = now;
			tally.Updated++;
		}

		var remoteIds = rules.Select(r => r.Id).ToHashSet(StringComparer.Ordinal);
		foreach (var alias in local.Where(a => !remoteIds.Contains(a.ProviderRuleId)))
		{
			if (!alias.IsMissingAtProvider)
			{
				alias.IsMissingAtProvider = true;
				alias.UpdatedUtc = now;
			}

			tally.Missing++;
		}

		await db.SaveChangesAsync(ct);
	}

	private async Task<List<(IEmailRoutingProvider Provider, string Domain)>> ResolveTargetsAsync(
		SyncRequest request, CancellationToken ct)
	{
		var providers = string.IsNullOrWhiteSpace(request.Provider)
			? registry.GetEnabled()
			: [registry.ResolveForRequest(request.Provider)];
		var requestedDomain = request.Domain?.Trim().ToLowerInvariant();

		var targets = new List<(IEmailRoutingProvider, string)>();
		foreach (var provider in providers)
		{
			var domains = await provider.GetDomainsAsync(ct);
			targets.AddRange(domains
				.Select(d => d.Domain.ToLowerInvariant())
				.Where(d => string.IsNullOrEmpty(requestedDomain) || d == requestedDomain)
				.Select(d => (provider, d)));
		}

		if (targets.Count == 0)
		{
			throw string.IsNullOrEmpty(requestedDomain)
				? new RequestValidationException("provider",
					"No email routing provider is enabled.")
				: new RequestValidationException("domain",
					$"Domain '{requestedDomain}' is not served by any enabled provider.");
		}

		return targets;
	}

	private sealed class Tally
	{
		public int Imported { get; set; }

		public int Updated { get; set; }

		public int Unchanged { get; set; }

		public int Skipped { get; set; }

		public int Missing { get; set; }

		public List<string> Errors { get; } = [];
	}
}
