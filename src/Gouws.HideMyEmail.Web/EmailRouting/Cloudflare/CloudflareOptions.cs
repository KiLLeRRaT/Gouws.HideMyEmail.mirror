namespace Gouws.HideMyEmail.Web.EmailRouting.Cloudflare;

/// <summary><c>EmailRouting:Providers:Cloudflare</c> settings.</summary>
public sealed class CloudflareOptions : EmailRoutingProviderOptions
{
	public const string SectionName = "EmailRouting:Providers:Cloudflare";

	public string ApiToken { get; set; } = string.Empty;

	public string AccountId { get; set; } = string.Empty;

	public List<CloudflareZone> Zones { get; set; } = [];

	public string BaseUrl { get; set; } = "https://api.cloudflare.com/client/v4/";

	public override IEnumerable<string> Validate()
	{
		if (string.IsNullOrWhiteSpace(ApiToken))
		{
			yield return "ApiToken is required.";
		}

		if (string.IsNullOrWhiteSpace(AccountId))
		{
			yield return "AccountId is required.";
		}

		if (!Uri.TryCreate(BaseUrl, UriKind.Absolute, out _))
		{
			yield return "BaseUrl must be an absolute URL.";
		}

		if (Zones.Count == 0)
		{
			yield return "At least one zone is required.";
		}

		for (var i = 0; i < Zones.Count; i++)
		{
			if (string.IsNullOrWhiteSpace(Zones[i].ZoneId)
				|| string.IsNullOrWhiteSpace(Zones[i].Domain))
			{
				yield return $"Zones[{i}] needs both ZoneId and Domain.";
			}
		}
	}
}

/// <summary>A Cloudflare zone and the domain it serves.</summary>
public sealed class CloudflareZone
{
	public string ZoneId { get; set; } = string.Empty;

	public string Domain { get; set; } = string.Empty;
}
