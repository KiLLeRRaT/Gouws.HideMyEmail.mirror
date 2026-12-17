using Gouws.HideMyEmail.Web.Data;
using Gouws.HideMyEmail.Web.Dtos;
using Gouws.HideMyEmail.Web.EmailRouting;
using Gouws.HideMyEmail.Web.Entities;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Gouws.HideMyEmail.Web.Services;

/// <summary>
/// Alias CRUD scoped to the current user (admins see all). Mutations hit the provider first,
/// then the local DB.
/// </summary>
public interface IAliasService
{
	/// <summary>Visible aliases, newest first.</summary>
	Task<IReadOnlyList<AliasDto>> ListAsync(AliasQuery query, CancellationToken ct);

	/// <exception cref="NotFoundException">Missing or owned by someone else.</exception>
	Task<AliasDto> GetAsync(int id, CancellationToken ct);

	/// <exception cref="ConflictException">Address exists locally or at the provider.</exception>
	Task<AliasDto> CreateAsync(CreateAliasRequest request, CancellationToken ct);

	Task<AliasDto> UpdateAsync(int id, UpdateAliasRequest request, CancellationToken ct);

	Task DeleteAsync(int id, CancellationToken ct);

	/// <summary>An unused generated address; defaults to the provider's first domain.</summary>
	Task<AliasSuggestionDto> SuggestAsync(string? provider, string? domain, CancellationToken ct);
}

public sealed class AliasService(
	HideMyEmailDbContext db,
	IEmailRoutingProviderRegistry registry,
	IAliasGenerator generator,
	ICurrentUser currentUser,
	IOptions<EmailRoutingOptions> routingOptions,
	TimeProvider timeProvider,
	ILogger<AliasService> logger) : IAliasService
{
	public async Task<IReadOnlyList<AliasDto>> ListAsync(AliasQuery query, CancellationToken ct)
	{
		var aliases = Visible();
		if (currentUser.IsAdmin && !string.IsNullOrWhiteSpace(query.OwnerId))
		{
			aliases = aliases.Where(a => a.OwnerId == query.OwnerId);
		}

		if (!string.IsNullOrWhiteSpace(query.Domain))
		{
			var domain = query.Domain.Trim().ToLowerInvariant();
			aliases = aliases.Where(a => a.Domain == domain);
		}

		if (query.Enabled is { } enabled)
		{
			aliases = aliases.Where(a => a.IsEnabled == enabled);
		}

		if (!string.IsNullOrWhiteSpace(query.Search))
		{
			var term = query.Search.Trim().ToLowerInvariant();
			aliases = aliases.Where(a => a.Address.Contains(term)
				|| a.ForwardTo.ToLower().Contains(term)
				|| (a.Label != null && a.Label.ToLower().Contains(term))
				|| (a.Note != null && a.Note.ToLower().Contains(term)));
		}

		var list = await aliases
			.OrderByDescending(a => a.CreatedUtc)
			.ThenByDescending(a => a.Id)
			.ToListAsync(ct);
		return list.Select(AliasDto.From).ToList();
	}

	public async Task<AliasDto> GetAsync(int id, CancellationToken ct) =>
		AliasDto.From(await FindVisibleAsync(id, ct));

	public async Task<AliasDto> CreateAsync(CreateAliasRequest request, CancellationToken ct)
	{
		var provider = registry.ResolveForRequest(request.Provider);
		var domain = await provider.RequireDomainAsync(request.Domain, ct);
		var ownerId = await ResolveOwnerAsync(request.OwnerId, ct);

		string localPart;
		if (string.IsNullOrWhiteSpace(request.LocalPart))
		{
			localPart = await generator.GenerateLocalPartAsync(domain, ct);
		}
		else
		{
			localPart = AliasAddress.Normalize(request.LocalPart);
			if (AliasAddress.Validate(localPart) is { } error)
			{
				throw new RequestValidationException("localPart", error);
			}

			if (!currentUser.IsAdmin && AliasAddress.IsReserved(localPart))
			{
				throw new RequestValidationException("localPart",
					$"'{localPart}' is a reserved name; only admins can create it.");
			}
		}

		var requestedForwardTo = EmptyToNull(request.ForwardTo)
			?? await GetDefaultForwardToAsync(ownerId, ct);
		var forwardTo = await ResolveForwardToAsync(provider, requestedForwardTo, ct);
		var address = $"{localPart}@{domain}";
		if (await db.EmailAliases.AnyAsync(a => a.Address == address, ct))
		{
			throw new ConflictException($"Alias '{address}' already exists.");
		}

		var remoteRules = await provider.ListRulesAsync(domain, ct);
		if (remoteRules.Any(r => MatchesAddress(r, address)))
		{
			throw new ConflictException($"A rule for '{address}' already exists at provider "
				+ $"'{provider.Key}'. " + (currentUser.IsAdmin
					? "Run Sync to import it."
					: "Ask an administrator to sync it, or choose another address."));
		}

		var label = EmptyToNull(request.Label);
		var rule = await provider.CreateRuleAsync(
			new CreateRoutingRule(domain, address, forwardTo, label, Enabled: true), ct);

		var now = timeProvider.GetUtcNow().UtcDateTime;
		var alias = new EmailAlias
		{
			OwnerId = ownerId,
			Address = address,
			LocalPart = localPart,
			Domain = domain,
			ForwardTo = forwardTo,
			Label = label,
			Note = EmptyToNull(request.Note),
			IsEnabled = rule.Enabled,
			Provider = provider.Key,
			ProviderRuleId = rule.Id,
			Source = AliasSource.Created,
			CreatedUtc = now,
			UpdatedUtc = now,
		};

		db.EmailAliases.Add(alias);
		try
		{
			await db.SaveChangesAsync(ct);
		}
		catch (Exception ex)
		{
			await CompensateCreateAsync(provider, domain, rule.Id, ex);
			if (ex is DbUpdateException { InnerException: SqliteException { SqliteErrorCode: 19 } })
			{
				throw new ConflictException($"Alias '{address}' already exists.");
			}

			throw;
		}

		await db.Entry(alias).Reference(a => a.Owner).LoadAsync(ct);
		return AliasDto.From(alias);
	}

	public async Task<AliasDto> UpdateAsync(int id, UpdateAliasRequest request,
		CancellationToken ct)
	{
		var alias = await FindVisibleAsync(id, ct);

		var label = request.Label is null ? alias.Label : EmptyToNull(request.Label);
		var isEnabled = request.IsEnabled ?? alias.IsEnabled;
		var forwardTo = alias.ForwardTo;
		IEmailRoutingProvider? provider = null;

		if (!string.IsNullOrWhiteSpace(request.ForwardTo)
			&& !string.Equals(request.ForwardTo.Trim(), alias.ForwardTo,
				StringComparison.OrdinalIgnoreCase))
		{
			provider = registry.ResolveForAlias(alias.Provider);
			forwardTo = await ResolveForwardToAsync(provider, request.ForwardTo, ct);
		}

		var providerChanged = label != alias.Label || isEnabled != alias.IsEnabled
			|| forwardTo != alias.ForwardTo;
		if (providerChanged)
		{
			provider ??= registry.ResolveForAlias(alias.Provider);
			await provider.UpdateRuleAsync(alias.Domain, alias.ProviderRuleId,
				new UpdateRoutingRule(alias.Address, forwardTo, label, isEnabled), ct);
		}

		alias.Label = label;
		alias.IsEnabled = isEnabled;
		alias.ForwardTo = forwardTo;
		if (request.Note is not null)
		{
			alias.Note = EmptyToNull(request.Note);
		}

		if (db.ChangeTracker.HasChanges())
		{
			alias.UpdatedUtc = timeProvider.GetUtcNow().UtcDateTime;
			await db.SaveChangesAsync(ct);
		}

		return AliasDto.From(alias);
	}

	public async Task DeleteAsync(int id, CancellationToken ct)
	{
		var alias = await FindVisibleAsync(id, ct);
		var provider = registry.ResolveForAlias(alias.Provider);
		await provider.DeleteRuleAsync(alias.Domain, alias.ProviderRuleId, ct);

		db.EmailAliases.Remove(alias);
		await db.SaveChangesAsync(ct);
	}

	public async Task<AliasSuggestionDto> SuggestAsync(string? provider, string? domain,
		CancellationToken ct)
	{
		var resolved = registry.ResolveForRequest(provider);
		var normalizedDomain = await resolved.RequireDomainAsync(domain, ct);
		var localPart = await generator.GenerateLocalPartAsync(normalizedDomain, ct);
		return new AliasSuggestionDto(localPart, $"{localPart}@{normalizedDomain}");
	}

	private IQueryable<EmailAlias> Visible()
	{
		var aliases = db.EmailAliases.Include(a => a.Owner).AsQueryable();
		if (!currentUser.IsAdmin)
		{
			var userId = currentUser.Id;
			aliases = aliases.Where(a => a.OwnerId == userId);
		}

		return aliases;
	}

	// Another user's alias is reported as missing, never as forbidden.
	private async Task<EmailAlias> FindVisibleAsync(int id, CancellationToken ct) =>
		await Visible().FirstOrDefaultAsync(a => a.Id == id, ct)
			?? throw new NotFoundException($"Alias {id} was not found.");

	private async Task<string> ResolveOwnerAsync(string? requestedOwnerId, CancellationToken ct)
	{
		if (string.IsNullOrWhiteSpace(requestedOwnerId) || requestedOwnerId == currentUser.Id)
		{
			return currentUser.Id;
		}

		if (!currentUser.IsAdmin)
		{
			throw new ForbiddenException("Only admins can create aliases for other users.");
		}

		return await db.Users.AnyAsync(u => u.Id == requestedOwnerId, ct)
			? requestedOwnerId
			: throw new RequestValidationException("ownerId",
				$"User '{requestedOwnerId}' does not exist.");
	}

	private Task<string?> GetDefaultForwardToAsync(string userId, CancellationToken ct) =>
		db.Users.Where(u => u.Id == userId).Select(u => u.DefaultForwardTo).SingleAsync(ct);

	// Non-admins may only forward to their own addresses; the target must be verified for everyone.
	private async Task<string> ResolveForwardToAsync(IEmailRoutingProvider provider,
		string? requested, CancellationToken ct)
	{
		var callerEmail = await db.Users
			.Where(u => u.Id == currentUser.Id)
			.Select(u => u.Email)
			.SingleAsync(ct) ?? string.Empty;

		var forwardTo = requested?.Trim();
		if (string.IsNullOrEmpty(forwardTo))
		{
			forwardTo = currentUser.IsAdmin
				&& !string.IsNullOrWhiteSpace(routingOptions.Value.DefaultForwardTo)
					? routingOptions.Value.DefaultForwardTo.Trim()
					: callerEmail;
		}

		if (!ForwardToPolicy.IsPermitted(currentUser.IsAdmin, callerEmail, forwardTo))
		{
			throw new ForbiddenException(
				"You may only forward to your own account email or a plus address of it.");
		}

		var destinations = await provider.GetDestinationsAsync(ct);
		var match = destinations.FirstOrDefault(d =>
			string.Equals(d.Email, forwardTo, StringComparison.OrdinalIgnoreCase));
		if (match is not { Verified: true })
		{
			throw new RequestValidationException("forwardTo",
				$"'{forwardTo}' is not a verified destination at provider '{provider.Key}'.");
		}

		return match.Email;
	}

	private async Task CompensateCreateAsync(IEmailRoutingProvider provider, string domain,
		string ruleId, Exception cause)
	{
		logger.LogError(cause,
			"Saving alias failed after creating {Provider} rule {RuleId}; deleting the rule",
			provider.Key, ruleId);
		try
		{
			await provider.DeleteRuleAsync(domain, ruleId, CancellationToken.None);
		}
		catch (Exception ex)
		{
			logger.LogError(ex, "Compensating delete of {Provider} rule {RuleId} failed",
				provider.Key, ruleId);
		}
	}

	// Any rule on the address counts, not just plain forwards: e.g. a drop rule owns it too.
	private static bool MatchesAddress(RoutingRule rule, string address) => rule.Matchers.Any(m =>
		string.Equals(m.Type, "literal", StringComparison.OrdinalIgnoreCase)
		&& string.Equals(m.Field, "to", StringComparison.OrdinalIgnoreCase)
		&& string.Equals(m.Value?.Trim(), address, StringComparison.OrdinalIgnoreCase));

	private static string? EmptyToNull(string? value) =>
		string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
