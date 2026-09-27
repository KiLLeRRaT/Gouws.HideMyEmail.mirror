using System.Diagnostics.CodeAnalysis;
using System.Net;
using Gouws.HideMyEmail.Web.EmailRouting;
using Gouws.HideMyEmail.Web.Services;

namespace Gouws.HideMyEmail.Web.Tests.TestSupport;

public sealed class TestCurrentUser(string id, bool isAdmin) : ICurrentUser
{
	public string Id { get; set; } = id;

	public bool IsAdmin { get; set; } = isAdmin;
}

public sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
{
	public DateTimeOffset Now { get; set; } = now;

	public override DateTimeOffset GetUtcNow() => Now;
}

/// <summary>A registry over a fixed set of (always enabled) providers.</summary>
public sealed class TestRegistry(params IEmailRoutingProvider[] providers)
	: IEmailRoutingProviderRegistry
{
	public IReadOnlyList<IEmailRoutingProvider> GetEnabled() => providers;

	public IEmailRoutingProvider Get(string key) => TryGet(key, out var provider)
		? provider
		: throw new UnknownEmailRoutingProviderException(key, providers.Select(p => p.Key));

	public bool TryGet(string key, [NotNullWhen(true)] out IEmailRoutingProvider? provider)
	{
		provider = providers.FirstOrDefault(p =>
			string.Equals(p.Key, key, StringComparison.OrdinalIgnoreCase));
		return provider is not null;
	}
}

/// <summary>Records requests and answers them from a delegate.</summary>
public sealed class StubHttpMessageHandler(
	Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
{
	public List<RecordedRequest> Requests { get; } = [];

	protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
		CancellationToken cancellationToken)
	{
		var body = request.Content is null
			? null
			: await request.Content.ReadAsStringAsync(cancellationToken);
		Requests.Add(new RecordedRequest(request.Method, request.RequestUri!,
			request.Headers.Authorization?.ToString(), body));
		return respond(request);
	}

	public static HttpResponseMessage Json(string json,
		HttpStatusCode status = HttpStatusCode.OK) => new(status)
		{
			Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json"),
		};
}

public sealed record RecordedRequest(HttpMethod Method, Uri Uri, string? Authorization,
	string? Body);
