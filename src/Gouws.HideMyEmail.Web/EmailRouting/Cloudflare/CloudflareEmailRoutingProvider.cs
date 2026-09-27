using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace Gouws.HideMyEmail.Web.EmailRouting.Cloudflare;

/// <summary>Cloudflare Email Routing over the v4 REST API.</summary>
public sealed class CloudflareEmailRoutingProvider(
	HttpClient httpClient,
	IOptionsMonitor<CloudflareOptions> options,
	ILogger<CloudflareEmailRoutingProvider> logger) : IEmailRoutingProvider
{
	public const string ProviderKey = "Cloudflare";
	internal const int PageSize = 50;
	private const int MaxPages = 1000;

	public string Key => ProviderKey;

	private CloudflareOptions Options => options.CurrentValue;

	public Task<IReadOnlyList<RoutingDomain>> GetDomainsAsync(CancellationToken ct) =>
		Task.FromResult<IReadOnlyList<RoutingDomain>>(Options.Zones
			.Select(z => new RoutingDomain(z.Domain.Trim().ToLowerInvariant()))
			.ToList());

	public async Task<IReadOnlyList<RoutingDestination>> GetDestinationsAsync(CancellationToken ct)
	{
		if (Options.Destinations.Count > 0)
		{
			return Options.Destinations
				.Select(d => d.Trim().ToLowerInvariant())
				.Distinct()
				.Select(d => new RoutingDestination(d, true))
				.ToList();
		}

		var path = $"accounts/{Uri.EscapeDataString(Options.AccountId)}/email/routing/addresses";
		var addresses = await GetAllPagesAsync<CloudflareAddress>(path, ct);
		return addresses
			.Select(a => new RoutingDestination(a.Email, a.Verified is not null))
			.ToList();
	}

	public async Task<IReadOnlyList<RoutingRule>> ListRulesAsync(string domain,
		CancellationToken ct)
	{
		var rules = await GetAllPagesAsync<CloudflareRule>(RulesPath(domain), ct);
		return rules.Select(r => ToRoutingRule(r, domain)).ToList();
	}

	public async Task<RoutingRule> CreateRuleAsync(CreateRoutingRule request,
		CancellationToken ct)
	{
		var body = ToRuleBody(request.Address, request.ForwardTo, request.Name, request.Enabled);
		var envelope = await SendAsync<CloudflareRule>(HttpMethod.Post, RulesPath(request.Domain),
			body, ct);
		return ToRoutingRule(RequireResult(envelope), request.Domain);
	}

	public async Task<RoutingRule> UpdateRuleAsync(string domain, string ruleId,
		UpdateRoutingRule request, CancellationToken ct)
	{
		var body = ToRuleBody(request.Address, request.ForwardTo, request.Name, request.Enabled);
		var envelope = await SendAsync<CloudflareRule>(HttpMethod.Put,
			$"{RulesPath(domain)}/{Uri.EscapeDataString(ruleId)}", body, ct);
		return ToRoutingRule(RequireResult(envelope), domain);
	}

	public async Task DeleteRuleAsync(string domain, string ruleId, CancellationToken ct)
	{
		await SendAsync<JsonElement>(HttpMethod.Delete,
			$"{RulesPath(domain)}/{Uri.EscapeDataString(ruleId)}", null, ct,
			notFoundIsSuccess: true);
	}

	private string RulesPath(string domain)
	{
		var zone = Options.Zones.FirstOrDefault(z =>
			string.Equals(z.Domain.Trim(), domain, StringComparison.OrdinalIgnoreCase));
		if (zone is null)
		{
			throw new ArgumentException(
				$"Domain '{domain}' is not a configured Cloudflare zone.", nameof(domain));
		}

		return $"zones/{Uri.EscapeDataString(zone.ZoneId)}/email/routing/rules";
	}

	private static CloudflareRule ToRuleBody(string address, string forwardTo, string? name,
		bool enabled) => new()
		{
			Name = name ?? string.Empty,
			Enabled = enabled,
			Matchers = [new CloudflareMatcher { Type = "literal", Field = "to", Value = address }],
			Actions = [new CloudflareAction { Type = "forward", Value = [forwardTo] }],
		};

	private static RoutingRule ToRoutingRule(CloudflareRule rule, string domain) => new(
		rule.Id ?? rule.Tag ?? string.Empty,
		domain,
		rule.Name,
		rule.Enabled,
		rule.Matchers.Select(m => new RoutingMatcher(m.Type, m.Field, m.Value)).ToList(),
		rule.Actions.Select(a => new RoutingAction(a.Type, a.Value ?? [])).ToList());

	private T RequireResult<T>(CloudflareEnvelope<T>? envelope) where T : class =>
		envelope?.Result ?? throw new EmailRoutingProviderException(ProviderKey,
			"Cloudflare returned a success response without a result.");

	private async Task<List<T>> GetAllPagesAsync<T>(string path, CancellationToken ct)
	{
		var items = new List<T>();
		for (var page = 1; page <= MaxPages; page++)
		{
			var envelope = await SendAsync<List<T>>(HttpMethod.Get,
				$"{path}?page={page}&per_page={PageSize}", null, ct);
			var result = envelope?.Result ?? [];
			items.AddRange(result);

			var info = envelope?.ResultInfo;
			if (info is null || result.Count == 0 || page >= info.TotalPages)
			{
				break;
			}
		}

		return items;
	}

	private async Task<CloudflareEnvelope<T>?> SendAsync<T>(HttpMethod method, string path,
		object? body, CancellationToken ct, bool notFoundIsSuccess = false)
	{
		var current = Options;
		using var request = new HttpRequestMessage(method, new Uri(BaseUri(current), path));
		request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", current.ApiToken);
		request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
		if (body is not null)
		{
			request.Content = JsonContent.Create(body, options: CloudflareJson.Options);
		}

		HttpResponseMessage response;
		try
		{
			response = await httpClient.SendAsync(request, ct);
		}
		catch (HttpRequestException ex)
		{
			throw Failure(current, $"Cloudflare request failed: {ex.Message}", null, [], ex);
		}
		catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
		{
			throw Failure(current, "Cloudflare request timed out.", null, [], ex);
		}

		using (response)
		{
			if (notFoundIsSuccess && response.StatusCode == HttpStatusCode.NotFound)
			{
				return null;
			}

			var payload = await response.Content.ReadAsStringAsync(ct);
			CloudflareEnvelope<T>? envelope = null;
			try
			{
				envelope = string.IsNullOrWhiteSpace(payload)
					? null
					: JsonSerializer.Deserialize<CloudflareEnvelope<T>>(payload,
						CloudflareJson.Options);
			}
			catch (JsonException)
			{
				// Non-JSON body (e.g. an HTML gateway error); reported by status below.
			}

			if (response.IsSuccessStatusCode && envelope is { Success: true })
			{
				return envelope;
			}

			var errors = (envelope?.Errors ?? [])
				.Select(e => $"[{e.Code}] {e.Message}")
				.ToList();
			var status = (int)response.StatusCode;
			var summary = errors.Count > 0 ? string.Join("; ", errors) : response.ReasonPhrase;
			logger.LogWarning("Cloudflare {Method} {Path} failed with HTTP {Status}: {Errors}",
				method, path, status, Scrub(current, summary));
			throw Failure(current,
				$"Cloudflare {method} {path} failed (HTTP {status}): {summary}",
				response.StatusCode, errors, null);
		}
	}

	private static Uri BaseUri(CloudflareOptions current)
	{
		var baseUrl = current.BaseUrl.EndsWith('/') ? current.BaseUrl : current.BaseUrl + "/";
		return new Uri(baseUrl, UriKind.Absolute);
	}

	private static EmailRoutingProviderException Failure(CloudflareOptions current,
		string message, HttpStatusCode? status, IReadOnlyList<string> errors, Exception? inner) =>
		new(ProviderKey, Scrub(current, message), status,
			errors.Select(e => Scrub(current, e)).ToList(), inner);

	// Never let the API token reach an exception message or log line.
	private static string Scrub(CloudflareOptions current, string? text) =>
		string.IsNullOrEmpty(current.ApiToken) || string.IsNullOrEmpty(text)
			? text ?? string.Empty
			: text.Replace(current.ApiToken, "***", StringComparison.Ordinal);
}
