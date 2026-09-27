using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Gouws.HideMyEmail.Web.Dtos;
using Gouws.HideMyEmail.Web.Entities;
using Gouws.HideMyEmail.Web.Tests.TestSupport;
using Microsoft.Extensions.Logging;

namespace Gouws.HideMyEmail.Web.Tests.Integration;

public sealed class AliasApiTests : IDisposable
{
	private const string Domain = HideMyEmailFactory.FakeDomain;
	private readonly HideMyEmailFactory _factory = new();

	public void Dispose() => _factory.Dispose();

	private static async Task<AliasDto> CreateAliasAsync(HttpClient client, object body)
	{
		var response = await client.PostAsJsonAsync("/api/aliases", body);
		response.StatusCode.Should().Be(HttpStatusCode.Created,
			await response.Content.ReadAsStringAsync());
		return await response.ReadAsync<AliasDto>();
	}

	[Fact]
	public async Task Crud_RoundTrip()
	{
		var client = await _factory.LoginAsync();

		var create = await client.PostAsJsonAsync("/api/aliases", new
		{
			provider = "Fake",
			domain = Domain,
			forwardTo = HideMyEmailFactory.AdminEmail,
			label = "Shopping",
			note = "only here",
		});
		create.StatusCode.Should().Be(HttpStatusCode.Created);
		var created = await create.ReadAsync<AliasDto>();
		create.Headers.Location!.ToString().Should().EndWith($"/api/aliases/{created.Id}");
		created.LocalPart.Should().MatchRegex(@"^[a-z]+\.[a-z]+\.\d{3}$");
		created.Source.Should().Be(AliasSource.Created);
		created.ProviderRuleId.Should().NotBeNullOrEmpty();

		var fetched = await (await client.GetAsync($"/api/aliases/{created.Id}"))
			.ReadAsync<AliasDto>();
		fetched.Should().BeEquivalentTo(created);

		var patch = await client.PatchAsJsonAsync($"/api/aliases/{created.Id}",
			new { label = "Groceries", isEnabled = false });
		patch.StatusCode.Should().Be(HttpStatusCode.OK);
		var patched = await patch.ReadAsync<AliasDto>();
		patched.Label.Should().Be("Groceries");
		patched.IsEnabled.Should().BeFalse();
		patched.Note.Should().Be("only here");

		var list = await (await client.GetAsync("/api/aliases?search=grocer"))
			.ReadAsync<List<AliasDto>>();
		list.Select(a => a.Id).Should().Equal(created.Id);

		(await client.DeleteAsync($"/api/aliases/{created.Id}")).StatusCode
			.Should().Be(HttpStatusCode.NoContent);
		(await client.GetAsync($"/api/aliases/{created.Id}")).StatusCode
			.Should().Be(HttpStatusCode.NotFound);
	}

	[Fact]
	public async Task AliasJson_HasExactlyTheSpecifiedCamelCaseProperties()
	{
		var client = await _factory.LoginAsync();
		var created = await CreateAliasAsync(client,
			new { provider = "Fake", domain = Domain, localPart = "shape.check" });

		var json = await (await client.GetAsync($"/api/aliases/{created.Id}")).ReadJsonAsync();

		json.EnumerateObject().Select(p => p.Name).Should().BeEquivalentTo(
			"id", "address", "localPart", "domain", "forwardTo", "label", "note", "isEnabled",
			"provider", "providerRuleId", "source", "isMissingAtProvider", "ownerId", "ownerEmail",
			"createdUtc", "updatedUtc", "lastSyncedUtc");
		json.GetProperty("source").GetString().Should().Be("Created");
		json.GetProperty("address").GetString().Should().Be("shape.check@example.test");
		json.GetProperty("ownerEmail").GetString().Should().Be(HideMyEmailFactory.AdminEmail);
		json.GetProperty("createdUtc").GetString().Should().EndWith("Z");
	}

	[Fact]
	public async Task Create_Duplicate_Returns409Problem()
	{
		var client = await _factory.LoginAsync();
		await CreateAliasAsync(client, new { domain = Domain, localPart = "dupe" });

		var response = await client.PostAsJsonAsync("/api/aliases",
			new { domain = Domain, localPart = "DUPE" });

		response.StatusCode.Should().Be(HttpStatusCode.Conflict);
		response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
		(await response.ReadJsonAsync()).GetProperty("status").GetInt32().Should().Be(409);
	}

	[Fact]
	public async Task Create_InvalidLocalPart_Returns400ValidationProblem()
	{
		var client = await _factory.LoginAsync();

		var response = await client.PostAsJsonAsync("/api/aliases",
			new { domain = Domain, localPart = "a" });

		response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
		var json = await response.ReadJsonAsync();
		json.GetProperty("errors").GetProperty("localPart").EnumerateArray().Should().NotBeEmpty();
	}

	[Fact]
	public async Task Create_MissingDomain_Returns400WithCamelCaseKey()
	{
		var client = await _factory.LoginAsync();

		var response = await client.PostAsJsonAsync("/api/aliases", new { localPart = "abc" });

		response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
		(await response.ReadJsonAsync()).GetProperty("errors").TryGetProperty("domain", out _)
			.Should().BeTrue();
	}

	[Fact]
	public async Task Create_UnknownDomain_Returns400()
	{
		var client = await _factory.LoginAsync();

		var response = await client.PostAsJsonAsync("/api/aliases",
			new { domain = "nope.test", localPart = "abc" });

		response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
		(await response.ReadJsonAsync()).GetProperty("errors").TryGetProperty("domain", out _)
			.Should().BeTrue();
	}

	[Fact]
	public async Task ProviderFailure_Returns502ProblemWithProviderDetails()
	{
		BrokenProvider.Register(_factory);
		var client = await _factory.LoginAsync();

		var response = await client.PostAsJsonAsync("/api/aliases", new
		{
			provider = BrokenProvider.ProviderKey,
			domain = BrokenProvider.Domain,
			localPart = "abc",
			forwardTo = HideMyEmailFactory.AdminEmail,
		});

		response.StatusCode.Should().Be(HttpStatusCode.BadGateway);
		response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
		var json = await response.ReadJsonAsync();
		json.GetProperty("status").GetInt32().Should().Be(502);
		json.GetProperty("title").GetString().Should().Be("Email routing provider error");
		json.GetProperty("detail").GetString().Should().Be("Upstream exploded.");
		json.GetProperty("provider").GetString().Should().Be("Broken");
		json.GetProperty("providerStatus").GetInt32().Should().Be(500);
		json.GetProperty("providerErrors").EnumerateArray().Select(e => e.GetString())
			.Should().Equal("[1000] boom");

		var list = await (await client.GetAsync("/api/aliases")).ReadAsync<List<AliasDto>>();
		list.Should().BeEmpty();
	}

	[Fact]
	public async Task ProviderFailure_ForNonAdmin_Returns502WithGenericDetailOnly()
	{
		BrokenProvider.Register(_factory);
		var admin = await _factory.LoginAsync();
		var (_, alice) = await _factory.CreateUserAndLoginAsync(admin, "alice@example.test");

		var response = await alice.PostAsJsonAsync("/api/aliases", new
		{
			provider = BrokenProvider.ProviderKey,
			domain = BrokenProvider.Domain,
			localPart = "abc",
		});

		response.StatusCode.Should().Be(HttpStatusCode.BadGateway);
		var json = await response.ReadJsonAsync();
		json.GetProperty("detail").GetString()
			.Should().Be("The email routing provider rejected the request.");
		json.TryGetProperty("providerErrors", out _).Should().BeFalse();
		json.TryGetProperty("providerStatus", out _).Should().BeFalse();
		json.GetRawText().Should().NotContain("Upstream exploded").And.NotContain("boom");
		_factory.Logs.Entries.Should().Contain(e => e.Level == LogLevel.Warning
			&& e.Message.Contains("Upstream exploded") && e.Message.Contains("[1000] boom"));
	}

	[Theory]
	[InlineData("admin")]
	[InlineData("PostMaster")]
	[InlineData("no-reply")]
	[InlineData("mailer-daemon")]
	[InlineData("billing")]
	public async Task Create_ReservedLocalPart_ByNonAdmin_Returns400OnLocalPart(string localPart)
	{
		var admin = await _factory.LoginAsync();
		var (_, alice) = await _factory.CreateUserAndLoginAsync(admin, "alice@example.test");

		var response = await alice.PostAsJsonAsync("/api/aliases",
			new { domain = Domain, localPart });

		response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
		var errors = (await response.ReadJsonAsync()).GetProperty("errors")
			.GetProperty("localPart").EnumerateArray().Select(e => e.GetString());
		errors.Should().ContainSingle().Which.Should().Contain("reserved");
		(await (await alice.GetAsync("/api/aliases")).ReadAsync<List<AliasDto>>())
			.Should().BeEmpty();
	}

	[Fact]
	public async Task Create_ReservedLocalPart_ByAdmin_IsAllowed()
	{
		var admin = await _factory.LoginAsync();

		var created = await CreateAliasAsync(admin,
			new { domain = Domain, localPart = "postmaster" });

		created.Address.Should().Be($"postmaster@{Domain}");
	}

	[Fact]
	public async Task Create_AddressThatAlreadyHasAProviderRule_Returns409SuggestingSync()
	{
		var admin = await _factory.LoginAsync();

		// The Fake provider seeds a drop rule for spam@ that is not in the local index.
		var response = await admin.PostAsJsonAsync("/api/aliases",
			new { domain = Domain, localPart = "SPAM" });

		response.StatusCode.Should().Be(HttpStatusCode.Conflict);
		var detail = (await response.ReadJsonAsync()).GetProperty("detail").GetString();
		detail.Should().Contain($"spam@{Domain}").And.Contain("provider").And.Contain("Sync");
		(await (await admin.GetAsync("/api/aliases")).ReadAsync<List<AliasDto>>())
			.Should().BeEmpty();
	}

	[Fact]
	public async Task Create_LeavesLastSyncedUtcNull_UntilSyncRuns()
	{
		var admin = await _factory.LoginAsync();
		var created = await CreateAliasAsync(admin, new { domain = Domain, localPart = "fresh" });

		created.LastSyncedUtc.Should().BeNull();

		(await admin.PostAsJsonAsync("/api/sync", new { })).EnsureSuccessStatusCode();
		var synced = await (await admin.GetAsync($"/api/aliases/{created.Id}"))
			.ReadAsync<AliasDto>();
		synced.LastSyncedUtc.Should().NotBeNull();
	}

	[Fact]
	public async Task WithTwoProvidersEnabled_ProviderIsRequired()
	{
		BrokenProvider.Register(_factory);
		var client = await _factory.LoginAsync();

		var response = await client.PostAsJsonAsync("/api/aliases",
			new { domain = Domain, localPart = "abc" });

		response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
		(await response.ReadJsonAsync()).GetProperty("errors").TryGetProperty("provider", out _)
			.Should().BeTrue();
	}

	[Fact]
	public async Task NonAdmin_ForwardingToAnotherUsersEmail_Returns403()
	{
		var admin = await _factory.LoginAsync();
		var (_, alice) = await _factory.CreateUserAndLoginAsync(admin, "alice@example.test");

		var create = await alice.PostAsJsonAsync("/api/aliases", new
		{
			domain = Domain,
			localPart = "sneaky",
			forwardTo = "bob@example.test",
		});
		create.StatusCode.Should().Be(HttpStatusCode.Forbidden);
		create.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");

		var own = await CreateAliasAsync(alice, new { domain = Domain, localPart = "mine" });
		own.ForwardTo.Should().Be("alice@example.test");
		var patch = await alice.PatchAsJsonAsync($"/api/aliases/{own.Id}",
			new { forwardTo = HideMyEmailFactory.AdminEmail });
		patch.StatusCode.Should().Be(HttpStatusCode.Forbidden);
	}

	[Fact]
	public async Task NonAdmin_SeesOnlyOwnEmailAsDestination()
	{
		var admin = await _factory.LoginAsync();
		var (_, alice) = await _factory.CreateUserAndLoginAsync(admin, "alice@example.test");

		var mine = await (await alice.GetAsync("/api/destinations"))
			.ReadAsync<List<DestinationDto>>();
		var all = await (await admin.GetAsync("/api/destinations"))
			.ReadAsync<List<DestinationDto>>();

		mine.Should().Equal(new DestinationDto("alice@example.test", true));
		all.Should().HaveCount(3);
	}

	[Fact]
	public async Task CrossUser_AccessToAnotherUsersAlias_Returns404()
	{
		var admin = await _factory.LoginAsync();
		var (alice, aliceClient) =
			await _factory.CreateUserAndLoginAsync(admin, "alice@example.test");
		var (_, bobClient) = await _factory.CreateUserAndLoginAsync(admin, "bob@example.test");
		var alias = await CreateAliasAsync(aliceClient,
			new { domain = Domain, localPart = "alices" });

		(await bobClient.GetAsync($"/api/aliases/{alias.Id}")).StatusCode
			.Should().Be(HttpStatusCode.NotFound);
		(await bobClient.PatchAsJsonAsync($"/api/aliases/{alias.Id}",
			new { label = "pwned", isEnabled = false })).StatusCode
			.Should().Be(HttpStatusCode.NotFound);
		(await bobClient.DeleteAsync($"/api/aliases/{alias.Id}")).StatusCode
			.Should().Be(HttpStatusCode.NotFound);
		(await (await bobClient.GetAsync($"/api/aliases?ownerId={alice.Id}"))
			.ReadAsync<List<AliasDto>>()).Should().BeEmpty();

		var untouched = await (await aliceClient.GetAsync($"/api/aliases/{alias.Id}"))
			.ReadAsync<AliasDto>();
		untouched.Label.Should().BeNull();
		untouched.IsEnabled.Should().BeTrue();

		var adminView = await (await admin.GetAsync($"/api/aliases?ownerId={alice.Id}"))
			.ReadAsync<List<AliasDto>>();
		adminView.Select(a => a.Id).Should().Equal(alias.Id);
	}

	[Fact]
	public async Task Suggestion_ReturnsFreeAddressOnDomain()
	{
		var client = await _factory.LoginAsync();

		var json = await (await client.GetAsync($"/api/aliases/suggestion?domain={Domain}"))
			.ReadJsonAsync();

		var local = json.GetProperty("localPart").GetString()!;
		local.Should().MatchRegex(@"^[a-z]+\.[a-z]+\.\d{3}$");
		json.GetProperty("address").GetString().Should().Be($"{local}@{Domain}");
	}

	[Fact]
	public async Task Providers_ListsEnabledProvidersWithDomains()
	{
		var client = await _factory.LoginAsync();

		var json = await (await client.GetAsync("/api/providers")).ReadJsonAsync();

		json.ValueKind.Should().Be(JsonValueKind.Array);
		var provider = json.EnumerateArray().Single();
		provider.GetProperty("key").GetString().Should().Be("Fake");
		provider.GetProperty("domains").EnumerateArray()
			.Select(d => d.GetProperty("domain").GetString()).Should().Equal(Domain);
	}
}
