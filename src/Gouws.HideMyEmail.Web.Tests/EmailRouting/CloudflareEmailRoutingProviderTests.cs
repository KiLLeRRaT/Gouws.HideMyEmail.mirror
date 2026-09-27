using System.Net;
using System.Text.Json;
using FluentAssertions;
using Gouws.HideMyEmail.Web.EmailRouting;
using Gouws.HideMyEmail.Web.EmailRouting.Cloudflare;
using Gouws.HideMyEmail.Web.Tests.TestSupport;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace Gouws.HideMyEmail.Web.Tests.EmailRouting;

public class CloudflareEmailRoutingProviderTests
{
	private const string Token = "cf-secret-token-123";
	private const string ZoneId = "zone-abc";
	private const string AccountId = "acct-42";
	private const string RulesUrl =
		"https://api.cloudflare.test/client/v4/zones/zone-abc/email/routing/rules";

	private static readonly CloudflareOptions Options = new()
	{
		Enabled = true,
		ApiToken = Token,
		AccountId = AccountId,
		BaseUrl = "https://api.cloudflare.test/client/v4",
		Zones = [new CloudflareZone { ZoneId = ZoneId, Domain = "example.com" }],
	};

	private static (CloudflareEmailRoutingProvider Provider, StubHttpMessageHandler Handler)
		Create(Func<HttpRequestMessage, HttpResponseMessage> respond,
			CloudflareOptions? options = null)
	{
		var handler = new StubHttpMessageHandler(respond);
		var monitor = Mock.Of<IOptionsMonitor<CloudflareOptions>>(m =>
			m.CurrentValue == (options ?? Options));
		return (new CloudflareEmailRoutingProvider(new HttpClient(handler), monitor,
			NullLogger<CloudflareEmailRoutingProvider>.Instance), handler);
	}

	private static CloudflareOptions CopyOptions() => new()
	{
		Enabled = Options.Enabled,
		ApiToken = Options.ApiToken,
		AccountId = Options.AccountId,
		BaseUrl = Options.BaseUrl,
		Zones = [.. Options.Zones],
	};

	private static string RuleJson(string id, string address, string forwardTo,
		string name = "n", bool enabled = true) => $$"""
		{ "id": "{{id}}", "name": "{{name}}", "enabled": {{(enabled ? "true" : "false")}},
		  "priority": 0,
		  "matchers": [ { "type": "literal", "field": "to", "value": "{{address}}" } ],
		  "actions": [ { "type": "forward", "value": [ "{{forwardTo}}" ] } ] }
		""";

	private static string Envelope(string result, string? resultInfo = null)
	{
		var info = resultInfo is null ? string.Empty : $", \"result_info\": {resultInfo}";
		return $$"""{ "success": true, "errors": [], "result": {{result}}{{info}} }""";
	}

	private static string Info(int page, int totalPages, int count) =>
		$$"""{ "page": {{page}}, "per_page": 50, "total_pages": {{totalPages}}, """
		+ $$""" "count": {{count}}, "total_count": {{count}} }""";

	[Fact]
	public async Task CreateRule_PostsRuleBodyWithBearerToken()
	{
		var (provider, handler) = Create(_ => StubHttpMessageHandler.Json(
			Envelope(RuleJson("r1", "shop@example.com", "me@home.test", "Shop"))));

		var rule = await provider.CreateRuleAsync(new CreateRoutingRule("example.com",
			"shop@example.com", "me@home.test", "Shop", true), CancellationToken.None);

		var request = handler.Requests.Should().ContainSingle().Subject;
		request.Method.Should().Be(HttpMethod.Post);
		request.Uri.ToString().Should().Be(RulesUrl);
		request.Authorization.Should().Be($"Bearer {Token}");
		using var body = JsonDocument.Parse(request.Body!);
		body.RootElement.GetProperty("name").GetString().Should().Be("Shop");
		body.RootElement.GetProperty("enabled").GetBoolean().Should().BeTrue();
		var matcher = body.RootElement.GetProperty("matchers").EnumerateArray().Single();
		matcher.GetProperty("type").GetString().Should().Be("literal");
		matcher.GetProperty("field").GetString().Should().Be("to");
		matcher.GetProperty("value").GetString().Should().Be("shop@example.com");
		var action = body.RootElement.GetProperty("actions").EnumerateArray().Single();
		action.GetProperty("type").GetString().Should().Be("forward");
		action.GetProperty("value").EnumerateArray().Select(v => v.GetString())
			.Should().Equal("me@home.test");
		body.RootElement.TryGetProperty("id", out _).Should().BeFalse();

		rule.Id.Should().Be("r1");
		rule.TryGetSimpleForward(out var address, out var forwardTo).Should().BeTrue();
		address.Should().Be("shop@example.com");
		forwardTo.Should().Be("me@home.test");
	}

	[Fact]
	public async Task UpdateRule_PutsFullRuleToRuleUrl()
	{
		var (provider, handler) = Create(_ => StubHttpMessageHandler.Json(
			Envelope(RuleJson("r9", "a@example.com", "b@home.test", "Label", false))));

		var rule = await provider.UpdateRuleAsync("example.com", "r9",
			new UpdateRoutingRule("a@example.com", "b@home.test", "Label", false),
			CancellationToken.None);

		var request = handler.Requests.Should().ContainSingle().Subject;
		request.Method.Should().Be(HttpMethod.Put);
		request.Uri.ToString().Should().Be($"{RulesUrl}/r9");
		request.Authorization.Should().Be($"Bearer {Token}");
		using var body = JsonDocument.Parse(request.Body!);
		body.RootElement.GetProperty("enabled").GetBoolean().Should().BeFalse();
		body.RootElement.GetProperty("name").GetString().Should().Be("Label");
		body.RootElement.GetProperty("matchers")[0].GetProperty("value").GetString()
			.Should().Be("a@example.com");
		body.RootElement.GetProperty("actions")[0].GetProperty("value")[0].GetString()
			.Should().Be("b@home.test");
		rule.Enabled.Should().BeFalse();
	}

	[Fact]
	public async Task DeleteRule_SendsDeleteToRuleUrl()
	{
		var (provider, handler) = Create(_ =>
			StubHttpMessageHandler.Json(Envelope("""{ "id": "r5" }""")));

		await provider.DeleteRuleAsync("example.com", "r5", CancellationToken.None);

		var request = handler.Requests.Should().ContainSingle().Subject;
		request.Method.Should().Be(HttpMethod.Delete);
		request.Uri.ToString().Should().Be($"{RulesUrl}/r5");
		request.Authorization.Should().Be($"Bearer {Token}");
		request.Body.Should().BeNull();
	}

	[Fact]
	public async Task DeleteRule_404_IsSuccess()
	{
		var (provider, _) = Create(_ => StubHttpMessageHandler.Json(
			"""{ "success": false, "errors": [ { "code": 1000, "message": "not found" } ] }""",
			HttpStatusCode.NotFound));

		var act = () => provider.DeleteRuleAsync("example.com", "gone", CancellationToken.None);

		await act.Should().NotThrowAsync();
	}

	[Fact]
	public async Task ListRules_FollowsPaginationAcrossPages()
	{
		var (provider, handler) = Create(request =>
		{
			var page = request.RequestUri!.Query.Contains("page=1&") ? 1 : 2;
			var result = page == 1
				? $"[{RuleJson("r1", "a@example.com", "x@home.test")}, "
					+ $"{RuleJson("r2", "b@example.com", "x@home.test")}]"
				: $"[{RuleJson("r3", "c@example.com", "x@home.test")}]";
			return StubHttpMessageHandler.Json(Envelope(result, Info(page, 2, 2)));
		});

		var rules = await provider.ListRulesAsync("example.com", CancellationToken.None);

		rules.Select(r => r.Id).Should().Equal("r1", "r2", "r3");
		rules.Should().OnlyContain(r => r.Domain == "example.com");
		handler.Requests.Select(r => r.Uri.ToString()).Should().Equal(
			$"{RulesUrl}?page=1&per_page={CloudflareEmailRoutingProvider.PageSize}",
			$"{RulesUrl}?page=2&per_page={CloudflareEmailRoutingProvider.PageSize}");
		handler.Requests.Should().OnlyContain(r => r.Method == HttpMethod.Get
			&& r.Authorization == $"Bearer {Token}");
	}

	[Fact]
	public async Task ListRules_MapsNonForwardRulesSoTheyCanBeSkipped()
	{
		var (provider, _) = Create(_ => StubHttpMessageHandler.Json(Envelope("""
			[ { "id": "catch", "name": "catch-all", "enabled": true,
			    "matchers": [ { "type": "all" } ],
			    "actions": [ { "type": "worker", "value": [ "my-worker" ] } ] } ]
			""", Info(1, 1, 1))));

		var rule = (await provider.ListRulesAsync("example.com", CancellationToken.None)).Single();

		rule.Matchers.Single().Type.Should().Be("all");
		rule.Actions.Single().Type.Should().Be("worker");
		rule.TryGetSimpleForward(out _, out _).Should().BeFalse();
	}

	[Fact]
	public async Task GetDestinations_MapsVerifiedFlagAndUsesAccountUrl()
	{
		var (provider, handler) = Create(_ => StubHttpMessageHandler.Json(Envelope("""
			[ { "id": "d1", "email": "ok@home.test", "verified": "2024-05-01T10:00:00Z" },
			  { "id": "d2", "email": "pending@home.test", "verified": null } ]
			""", Info(1, 1, 2))));

		var destinations = await provider.GetDestinationsAsync(CancellationToken.None);

		destinations.Should().Equal(
			new RoutingDestination("ok@home.test", true),
			new RoutingDestination("pending@home.test", false));
		handler.Requests.Single().Uri.ToString().Should().Be(
			"https://api.cloudflare.test/client/v4/accounts/acct-42/email/routing/addresses"
			+ $"?page=1&per_page={CloudflareEmailRoutingProvider.PageSize}");
	}

	[Fact]
	public async Task GetDestinations_ConfiguredList_ReturnsVerifiedWithoutCallingTheApi()
	{
		var options = CopyOptions();
		options.Destinations = [" Me@Home.test ", "other@home.test", "me@home.test"];
		var (provider, handler) = Create(_ => StubHttpMessageHandler.Json(Envelope("[]")),
			options);

		var destinations = await provider.GetDestinationsAsync(CancellationToken.None);

		handler.Requests.Should().BeEmpty();
		destinations.Should().Equal(
			new RoutingDestination("me@home.test", true),
			new RoutingDestination("other@home.test", true));
	}

	[Theory]
	[InlineData("")]
	[InlineData("not-an-email")]
	[InlineData("a@")]
	[InlineData("Me <me@home.test>")]
	public void Validate_InvalidDestination_FailsWithIndexedMessage(string destination)
	{
		var options = CopyOptions();
		options.Destinations = ["ok@home.test", destination];

		options.Validate().Should().ContainSingle()
			.Which.Should().StartWith("Destinations[1] ");
	}

	[Fact]
	public void Validate_ValidDestinations_Passes()
	{
		var options = CopyOptions();
		options.Destinations = ["ok@home.test", " Other@Home.Test "];

		options.Validate().Should().BeEmpty();
	}

	[Fact]
	public async Task GetDomains_ReturnsConfiguredZonesWithoutCallingTheApi()
	{
		var (provider, handler) = Create(_ => throw new InvalidOperationException("no HTTP"));

		var domains = await provider.GetDomainsAsync(CancellationToken.None);

		domains.Should().Equal(new RoutingDomain("example.com"));
		handler.Requests.Should().BeEmpty();
	}

	[Fact]
	public async Task ErrorEnvelope_ThrowsWithCloudflareMessages()
	{
		var (provider, _) = Create(_ => StubHttpMessageHandler.Json("""
			{ "success": false,
			  "errors": [ { "code": 2020, "message": "Invalid destination" },
			              { "code": 2021, "message": "Rule limit reached" } ],
			  "result": null }
			""", HttpStatusCode.BadRequest));

		var act = () => provider.CreateRuleAsync(new CreateRoutingRule("example.com",
			"a@example.com", "x@home.test", null, true), CancellationToken.None);

		var ex = (await act.Should().ThrowAsync<EmailRoutingProviderException>()).Which;
		ex.ProviderKey.Should().Be("Cloudflare");
		ex.StatusCode.Should().Be(HttpStatusCode.BadRequest);
		ex.ProviderErrors.Should().Equal("[2020] Invalid destination", "[2021] Rule limit reached");
		ex.Message.Should().Contain("Invalid destination").And.Contain("Rule limit reached");
	}

	[Fact]
	public async Task SuccessFalseWithHttp200_Throws()
	{
		var (provider, _) = Create(_ => StubHttpMessageHandler.Json(
			"""{ "success": false, "errors": [ { "code": 7003, "message": "bad zone" } ] }"""));

		var act = () => provider.ListRulesAsync("example.com", CancellationToken.None);

		(await act.Should().ThrowAsync<EmailRoutingProviderException>())
			.Which.ProviderErrors.Should().Equal("[7003] bad zone");
	}

	[Fact]
	public async Task Http500WithHtmlBody_Throws()
	{
		var (provider, _) = Create(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError)
		{
			Content = new StringContent("<html>oops</html>"),
		});

		var act = () => provider.ListRulesAsync("example.com", CancellationToken.None);

		var ex = (await act.Should().ThrowAsync<EmailRoutingProviderException>()).Which;
		ex.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
		ex.Message.Should().Contain("500");
	}

	[Fact]
	public async Task NetworkFailure_IsWrappedInProviderException()
	{
		var (provider, _) = Create(_ => throw new HttpRequestException("connection refused"));

		var act = () => provider.GetDestinationsAsync(CancellationToken.None);

		(await act.Should().ThrowAsync<EmailRoutingProviderException>())
			.Which.StatusCode.Should().BeNull();
	}

	[Fact]
	public async Task TokenNeverAppearsInExceptionEvenWhenEchoedByCloudflare()
	{
		var (provider, _) = Create(_ => StubHttpMessageHandler.Json($$"""
			{ "success": false,
			  "errors": [
			    { "code": 10000, "message": "Authentication error for token {{Token}}" } ] }
			""", HttpStatusCode.Forbidden));

		var act = () => provider.CreateRuleAsync(new CreateRoutingRule("example.com",
			"a@example.com", "x@home.test", null, true), CancellationToken.None);

		var ex = (await act.Should().ThrowAsync<EmailRoutingProviderException>()).Which;
		ex.ToString().Should().NotContain(Token);
		ex.ProviderErrors.Should().NotContain(e => e.Contains(Token));
		ex.Message.Should().Contain("Authentication error");
	}

	[Fact]
	public async Task UnknownDomain_ThrowsArgumentException()
	{
		var (provider, handler) = Create(_ => throw new InvalidOperationException("no HTTP"));

		var act = () => provider.ListRulesAsync("other.com", CancellationToken.None);

		await act.Should().ThrowAsync<ArgumentException>();
		handler.Requests.Should().BeEmpty();
	}
}
