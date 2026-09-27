namespace Gouws.HideMyEmail.Web.EmailRouting;

/// <summary>Base options for a provider config section.</summary>
public abstract class EmailRoutingProviderOptions
{
	public bool Enabled { get; set; }

	/// <summary>Configuration errors; only checked when <see cref="Enabled"/> is true.</summary>
	public abstract IEnumerable<string> Validate();
}

/// <summary>App-wide routing settings (<c>EmailRouting</c> section).</summary>
public sealed class EmailRoutingOptions
{
	public const string SectionName = "EmailRouting";

	/// <summary>Forward-to used when an admin creates an alias without one.</summary>
	public string? DefaultForwardTo { get; set; }
}
