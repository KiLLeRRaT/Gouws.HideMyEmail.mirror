namespace Gouws.HideMyEmail.Web.Entities;

/// <summary>A forwarding alias mirrored from (or pushed to) an email-routing provider.</summary>
public class EmailAlias
{
	public int Id { get; set; }

	public required string OwnerId { get; set; }

	public AppUser? Owner { get; set; }

	/// <summary>Full lower-case address, <c>local@domain</c>.</summary>
	public required string Address { get; set; }

	public required string LocalPart { get; set; }

	public required string Domain { get; set; }

	public required string ForwardTo { get; set; }

	public string? Label { get; set; }

	public string? Note { get; set; }

	public bool IsEnabled { get; set; }

	public required string Provider { get; set; }

	public required string ProviderRuleId { get; set; }

	public AliasSource Source { get; set; }

	public bool IsMissingAtProvider { get; set; }

	public DateTime CreatedUtc { get; set; }

	public DateTime UpdatedUtc { get; set; }

	public DateTime? LastSyncedUtc { get; set; }
}

/// <summary>How an alias came to exist locally.</summary>
public enum AliasSource
{
	Created,
	Imported,
}
