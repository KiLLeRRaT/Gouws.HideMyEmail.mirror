namespace Gouws.HideMyEmail.Web.EmailRouting.Fake;

/// <summary><c>EmailRouting:Providers:Fake</c> settings.</summary>
public sealed class FakeOptions : EmailRoutingProviderOptions
{
	public const string SectionName = "EmailRouting:Providers:Fake";

	public List<string> Domains { get; set; } = [];

	/// <summary>Destinations; all are reported as verified.</summary>
	public List<string> Destinations { get; set; } = [];

	/// <summary>Seed a few sample rules so a first sync has something to import.</summary>
	public bool SeedSampleRules { get; set; } = true;

	public override IEnumerable<string> Validate()
	{
		if (Domains.Count == 0 || Domains.Any(string.IsNullOrWhiteSpace))
		{
			yield return "At least one non-empty domain is required.";
		}
	}
}
