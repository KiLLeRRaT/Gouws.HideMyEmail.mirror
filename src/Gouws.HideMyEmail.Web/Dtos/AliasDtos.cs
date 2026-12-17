using System.ComponentModel.DataAnnotations;
using Gouws.HideMyEmail.Web.Entities;

namespace Gouws.HideMyEmail.Web.Dtos;

public sealed record AliasDto(
	int Id,
	string Address,
	string LocalPart,
	string Domain,
	string ForwardTo,
	string? Label,
	string? Note,
	bool IsEnabled,
	string Provider,
	string ProviderRuleId,
	AliasSource Source,
	bool IsMissingAtProvider,
	string OwnerId,
	string? OwnerEmail,
	DateTime CreatedUtc,
	DateTime UpdatedUtc,
	DateTime? LastSyncedUtc)
{
	public static AliasDto From(EmailAlias alias) => new(
		alias.Id,
		alias.Address,
		alias.LocalPart,
		alias.Domain,
		alias.ForwardTo,
		alias.Label,
		alias.Note,
		alias.IsEnabled,
		alias.Provider,
		alias.ProviderRuleId,
		alias.Source,
		alias.IsMissingAtProvider,
		alias.OwnerId,
		alias.Owner?.Email,
		alias.CreatedUtc,
		alias.UpdatedUtc,
		alias.LastSyncedUtc);
}

public sealed record AliasSuggestionDto(string LocalPart, string Address);

public sealed class AliasQuery
{
	public string? Search { get; init; }

	public string? Domain { get; init; }

	public bool? Enabled { get; init; }

	/// <summary>Admin-only filter; ignored for other users.</summary>
	public string? OwnerId { get; init; }
}

public sealed class CreateAliasRequest
{
	/// <summary>Defaults to the only enabled provider.</summary>
	public string? Provider { get; init; }

	[Required]
	public string Domain { get; init; } = string.Empty;

	/// <summary>Generated when omitted.</summary>
	public string? LocalPart { get; init; }

	/// <summary>
	/// Defaults to the owner's <c>DefaultForwardTo</c>, then the caller's email (for admins,
	/// <c>EmailRouting:DefaultForwardTo</c> first).
	/// </summary>
	public string? ForwardTo { get; init; }

	[MaxLength(256)]
	public string? Label { get; init; }

	[MaxLength(4000)]
	public string? Note { get; init; }

	/// <summary>Admin-only; defaults to the caller.</summary>
	public string? OwnerId { get; init; }
}

/// <summary>Null properties are left unchanged; an empty string clears label/note.</summary>
public sealed class UpdateAliasRequest
{
	[MaxLength(256)]
	public string? Label { get; init; }

	[MaxLength(4000)]
	public string? Note { get; init; }

	public bool? IsEnabled { get; init; }

	public string? ForwardTo { get; init; }
}
