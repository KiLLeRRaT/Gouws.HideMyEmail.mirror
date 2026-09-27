using System.Net.Mail;

namespace Gouws.HideMyEmail.Web.EmailRouting.Cloudflare;

/// <summary><c>EmailRouting:Providers:Cloudflare</c> settings.</summary>
public sealed class CloudflareOptions : EmailRoutingProviderOptions
{
	public const string SectionName = "EmailRouting:Providers:Cloudflare";

	public string ApiToken { get; set; } = string.Empty;

	public string AccountId { get; set; } = string.Empty;

	public List<CloudflareZone> Zones { get; set; } = [];

	/// <summary>Verified forward-to addresses; when set, the addresses API is not called.</summary>
	public List<string> Destinations { get; set; } = [];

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

		for (var i = 0; i < Destinations.Count; i++)
		{
			if (!IsEmail(Destinations[i]))
			{
				yield return $"Destinations[{i}] '{Destinations[i]}' is not an email address.";
			}
		}
	}

	private static bool IsEmail(string? value)
	{
		var trimmed = value?.Trim();
		return !string.IsNullOrEmpty(trimmed)
			&& MailAddress.TryCreate(trimmed, out var address)
			&& address.Address == trimmed;
	}
}

/// <summary>A Cloudflare zone and the domain it serves.</summary>
public sealed class CloudflareZone
{
	public string ZoneId { get; set; } = string.Empty;

	public string Domain { get; set; } = string.Empty;
}
