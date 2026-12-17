using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Gouws.HideMyEmail.Web.Dtos;
using Gouws.HideMyEmail.Web.EmailRouting;
using Gouws.HideMyEmail.Web.Tests.TestSupport;

namespace Gouws.HideMyEmail.Web.Tests.Integration;

/// <summary>Plus-address forwarding and the per-user default forward-to.</summary>
public sealed class ForwardToApiTests : IDisposable
{
	private const string Domain = HideMyEmailFactory.FakeDomain;
	private const string Alice = "alice@example.test";
	private const string AlicePlus = "Alice+CfRouting@example.test";
	private const string Bob = "bob@example.test";
	private const string BobPlus = "bob+cfrouting@example.test";

	private readonly HideMyEmailFactory _factory = new();

	public ForwardToApiTests()
	{
		_factory.Settings["EmailRouting:Providers:Fake:Destinations:3"] = AlicePlus;
		_factory.Settings["EmailRouting:Providers:Fake:Destinations:4"] = BobPlus;
	}

	public void Dispose() => _factory.Dispose();

	private static Task<HttpResponseMessage> PatchUserAsync(HttpClient admin, UserDto user,
		object body) => admin.PatchAsJsonAsync($"/api/users/{user.Id}", body);

	private static async Task<UserDto> PatchUserOkAsync(HttpClient admin, UserDto user, object body)
	{
		var response = await PatchUserAsync(admin, user, body);
		response.StatusCode.Should().Be(HttpStatusCode.OK,
			await response.Content.ReadAsStringAsync());
		return await response.ReadAsync<UserDto>();
	}

	private static async Task<UserDto> GetUserAsync(HttpClient admin, string id) =>
		(await (await admin.GetAsync("/api/users")).ReadAsync<List<UserDto>>())
			.Single(u => u.Id == id);

	private static async Task<AliasDto> CreateAliasAsync(HttpClient client, object body)
	{
		var response = await client.PostAsJsonAsync("/api/aliases", body);
		response.StatusCode.Should().Be(HttpStatusCode.Created,
			await response.Content.ReadAsStringAsync());
		return await response.ReadAsync<AliasDto>();
	}

	private static async Task ShouldRejectDefaultAsync(HttpResponseMessage response)
	{
		response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
		(await response.ReadJsonAsync()).GetProperty("errors")
			.TryGetProperty("defaultForwardTo", out _).Should().BeTrue();
	}

	[Fact]
	public async Task NonAdmin_CanCreateAndUpdateWithOwnPlusAddress()
	{
		var admin = await _factory.LoginAsync();
		var (_, alice) = await _factory.CreateUserAndLoginAsync(admin, Alice);

		var created = await CreateAliasAsync(alice, new
		{
			domain = Domain,
			localPart = "plus",
			forwardTo = AlicePlus.ToLowerInvariant(),
		});
		created.ForwardTo.Should().Be(AlicePlus, "the provider's spelling is stored");

		var plain = await CreateAliasAsync(alice, new { domain = Domain, localPart = "plain" });
		plain.ForwardTo.Should().Be(Alice);
		var patch = await alice.PatchAsJsonAsync($"/api/aliases/{plain.Id}",
			new { forwardTo = AlicePlus });
		patch.StatusCode.Should().Be(HttpStatusCode.OK);
		(await patch.ReadAsync<AliasDto>()).ForwardTo.Should().Be(AlicePlus);
	}

	[Theory]
	[InlineData(Bob)]
	[InlineData(BobPlus)]
	public async Task NonAdmin_ForwardingToSomeoneElse_Returns403(string forwardTo)
	{
		var admin = await _factory.LoginAsync();
		var (_, alice) = await _factory.CreateUserAndLoginAsync(admin, Alice);
		var own = await CreateAliasAsync(alice, new { domain = Domain, localPart = "mine" });

		(await alice.PostAsJsonAsync("/api/aliases",
			new { domain = Domain, localPart = "sneaky", forwardTo })).StatusCode
			.Should().Be(HttpStatusCode.Forbidden);
		(await alice.PatchAsJsonAsync($"/api/aliases/{own.Id}", new { forwardTo })).StatusCode
			.Should().Be(HttpStatusCode.Forbidden);
	}

	[Fact]
	public async Task NonAdmin_OwnPlusAddressUnknownToProvider_Returns400()
	{
		var admin = await _factory.LoginAsync();
		var (_, alice) = await _factory.CreateUserAndLoginAsync(admin, Alice);

		var response = await alice.PostAsJsonAsync("/api/aliases",
			new { domain = Domain, localPart = "nope", forwardTo = "alice+nope@example.test" });

		response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
		(await response.ReadJsonAsync()).GetProperty("errors").TryGetProperty("forwardTo", out _)
			.Should().BeTrue();
	}

	[Fact]
	public async Task Destinations_NonAdminSeesOwnAndPlusOnly()
	{
		var admin = await _factory.LoginAsync();
		var (_, alice) = await _factory.CreateUserAndLoginAsync(admin, Alice);

		var mine = await (await alice.GetAsync("/api/destinations"))
			.ReadAsync<List<DestinationDto>>();

		mine.Should().Equal(new DestinationDto(Alice, true), new DestinationDto(AlicePlus, true));
	}

	[Fact]
	public async Task DefaultForwardTo_SetUnchangedAndCleared()
	{
		var admin = await _factory.LoginAsync();
		var (user, alice) = await _factory.CreateUserAndLoginAsync(admin, Alice);
		user.DefaultForwardTo.Should().BeNull();

		(await PatchUserOkAsync(admin, user,
			new { defaultForwardTo = $" {AlicePlus.ToLowerInvariant()} " }))
			.DefaultForwardTo.Should().Be(AlicePlus, "the provider's spelling is stored");
		(await GetUserAsync(admin, user.Id)).DefaultForwardTo.Should().Be(AlicePlus);
		(await (await alice.GetAsync("/api/auth/me")).ReadAsync<UserDto>())
			.DefaultForwardTo.Should().Be(AlicePlus);

		await PatchUserOkAsync(admin, user, new { displayName = "Alice" });
		await PatchUserOkAsync(admin, user, new { defaultForwardTo = (string?)null });
		(await GetUserAsync(admin, user.Id)).DefaultForwardTo.Should().Be(AlicePlus);

		await PatchUserOkAsync(admin, user, new { defaultForwardTo = "  " });
		(await GetUserAsync(admin, user.Id)).DefaultForwardTo.Should().BeNull();
	}

	[Theory]
	[InlineData(Bob)]
	[InlineData(BobPlus)]
	[InlineData("alice+unknown@example.test")]
	public async Task DefaultForwardTo_Rejected_ChangesNothing(string defaultForwardTo)
	{
		var admin = await _factory.LoginAsync();
		var (user, _) = await _factory.CreateUserAndLoginAsync(admin, Alice);
		var before = await PatchUserOkAsync(admin, user,
			new { displayName = "Alice", defaultForwardTo = AlicePlus });

		await ShouldRejectDefaultAsync(await PatchUserAsync(admin, user, new
		{
			displayName = "Changed",
			password = "Another-Passw0rd!",
			defaultForwardTo,
		}));

		(await GetUserAsync(admin, user.Id)).Should().BeEquivalentTo(before);
		await _factory.LoginAsync(Alice, HideMyEmailFactory.UserPassword);
	}

	[Fact]
	public async Task DefaultForwardTo_WeakPassword_ChangesNothing()
	{
		var admin = await _factory.LoginAsync();
		var (user, _) = await _factory.CreateUserAndLoginAsync(admin, Alice);

		(await PatchUserAsync(admin, user, new { password = "weak", defaultForwardTo = AlicePlus }))
			.StatusCode.Should().Be(HttpStatusCode.BadRequest);

		(await GetUserAsync(admin, user.Id)).DefaultForwardTo.Should().BeNull();
	}

	[Fact]
	public async Task DefaultForwardTo_TooLong_Returns400()
	{
		var admin = await _factory.LoginAsync();
		var (user, _) = await _factory.CreateUserAndLoginAsync(admin, Alice);

		await ShouldRejectDefaultAsync(await PatchUserAsync(admin, user,
			new { defaultForwardTo = $"alice+{new string('x', 256)}@example.test" }));
	}

	[Fact]
	public async Task DefaultForwardTo_IsCheckedAgainstTheRoleAfterTheRequest()
	{
		var admin = await _factory.LoginAsync();
		var (user, _) = await _factory.CreateUserAndLoginAsync(admin, Alice);

		var promoted = await PatchUserOkAsync(admin, user,
			new { isAdmin = true, defaultForwardTo = Bob });
		promoted.IsAdmin.Should().BeTrue();
		promoted.DefaultForwardTo.Should().Be(Bob);

		await ShouldRejectDefaultAsync(await PatchUserAsync(admin, user,
			new { isAdmin = false, defaultForwardTo = BobPlus }));
		(await GetUserAsync(admin, user.Id)).Should().BeEquivalentTo(promoted);
	}

	[Theory]
	[InlineData(Bob, null)]
	[InlineData(AlicePlus, AlicePlus)]
	public async Task Demotion_ClearsOnlyADefaultThatIsNoLongerPermitted(string stored,
		string? expected)
	{
		var admin = await _factory.LoginAsync();
		var (user, _) = await _factory.CreateUserAndLoginAsync(admin, Alice, isAdmin: true);
		await PatchUserOkAsync(admin, user, new { defaultForwardTo = stored });

		var demoted = await PatchUserOkAsync(admin, user, new { isAdmin = false });

		demoted.IsAdmin.Should().BeFalse();
		demoted.DefaultForwardTo.Should().Be(expected);
		(await GetUserAsync(admin, user.Id)).DefaultForwardTo.Should().Be(expected);
	}

	[Fact]
	public async Task Create_WithoutForwardTo_UsesTheOwnersDefault()
	{
		_factory.Settings["EmailRouting:DefaultForwardTo"] = Bob;
		var admin = await _factory.LoginAsync();
		var (user, alice) = await _factory.CreateUserAndLoginAsync(admin, Alice);

		(await CreateAliasAsync(admin,
			new { domain = Domain, localPart = "before", ownerId = user.Id }))
			.ForwardTo.Should().Be(Bob, "the owner has no default yet");

		await PatchUserOkAsync(admin, user, new { defaultForwardTo = AlicePlus });

		(await CreateAliasAsync(alice, new { domain = Domain, localPart = "own" }))
			.ForwardTo.Should().Be(AlicePlus);
		(await CreateAliasAsync(admin,
			new { domain = Domain, localPart = "for-alice", ownerId = user.Id }))
			.ForwardTo.Should().Be(AlicePlus);
		(await CreateAliasAsync(admin, new { domain = Domain, localPart = "for-admin" }))
			.ForwardTo.Should().Be(Bob, "the admin has no default of their own");
		(await CreateAliasAsync(alice,
			new { domain = Domain, localPart = "explicit", forwardTo = Alice }))
			.ForwardTo.Should().Be(Alice);
	}

	[Fact]
	public async Task UserDestinations_MergesProvidersForTheTargetUser()
	{
		SecondProvider.Register(_factory,
			new RoutingDestination("ALICE@example.test", false),
			new RoutingDestination("alice+second@example.test", false),
			new RoutingDestination("carol@example.test", true));
		var admin = await _factory.LoginAsync();
		var (user, _) = await _factory.CreateUserAndLoginAsync(admin, Alice);

		var forAlice = await (await admin.GetAsync($"/api/users/{user.Id}/destinations"))
			.ReadAsync<List<DestinationDto>>();
		forAlice.Should().Equal(
			new DestinationDto(Alice, true),
			new DestinationDto(AlicePlus, true),
			new DestinationDto("alice+second@example.test", false));

		await PatchUserOkAsync(admin, user, new { isAdmin = true });
		var asAdmin = await (await admin.GetAsync($"/api/users/{user.Id}/destinations"))
			.ReadAsync<List<DestinationDto>>();
		asAdmin.Should().HaveCount(7).And.Contain(new DestinationDto("carol@example.test", true));
	}

	[Fact]
	public async Task DefaultForwardTo_MustBeVerifiedAtSomeProvider()
	{
		var second = SecondProvider.Register(_factory,
			new RoutingDestination("alice+pending@example.test", false),
			new RoutingDestination("alice+second@example.test", true));
		var admin = await _factory.LoginAsync();
		var (user, _) = await _factory.CreateUserAndLoginAsync(admin, Alice);

		await PatchUserOkAsync(admin, user, new { displayName = "Alice", defaultForwardTo = "" });
		second.DestinationCalls.Should().Be(0, "providers are only asked about a new default");

		await ShouldRejectDefaultAsync(await PatchUserAsync(admin, user,
			new { defaultForwardTo = "alice+pending@example.test" }));
		(await PatchUserOkAsync(admin, user,
			new { defaultForwardTo = "alice+second@example.test" }))
			.DefaultForwardTo.Should().Be("alice+second@example.test");
		second.DestinationCalls.Should().Be(2);
	}

	[Fact]
	public async Task UserDestinations_NonAdminGets403_UnknownUserGets404()
	{
		var admin = await _factory.LoginAsync();
		var (user, alice) = await _factory.CreateUserAndLoginAsync(admin, Alice);

		(await alice.GetAsync($"/api/users/{user.Id}/destinations")).StatusCode
			.Should().Be(HttpStatusCode.Forbidden);
		(await admin.GetAsync("/api/users/does-not-exist/destinations")).StatusCode
			.Should().Be(HttpStatusCode.NotFound);
	}
}
