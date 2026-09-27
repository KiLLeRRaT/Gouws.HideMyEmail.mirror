using System.Net;

namespace Gouws.HideMyEmail.Web.EmailRouting;

/// <summary>An email-routing provider call failed; surfaced to clients as 502.</summary>
public class EmailRoutingProviderException : Exception
{
	public EmailRoutingProviderException(string providerKey, string message,
		HttpStatusCode? statusCode = null, IReadOnlyList<string>? providerErrors = null,
		Exception? innerException = null)
		: base(message, innerException)
	{
		ProviderKey = providerKey;
		StatusCode = statusCode;
		ProviderErrors = providerErrors ?? [];
	}

	public string ProviderKey { get; }

	/// <summary>HTTP status returned by the provider, when there was a response.</summary>
	public HttpStatusCode? StatusCode { get; }

	public IReadOnlyList<string> ProviderErrors { get; }
}

/// <summary>No enabled provider is registered under the requested key.</summary>
public class UnknownEmailRoutingProviderException(string key, IEnumerable<string> enabledKeys)
	: Exception($"Email routing provider '{key}' is not registered or not enabled. "
		+ $"Enabled providers: {FormatKeys(enabledKeys)}.")
{
	public string Key { get; } = key;

	private static string FormatKeys(IEnumerable<string> keys)
	{
		var list = string.Join(", ", keys);
		return list.Length == 0 ? "(none)" : list;
	}
}
