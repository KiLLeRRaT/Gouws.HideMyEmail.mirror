using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Gouws.HideMyEmail.Web.Dtos;
using Gouws.HideMyEmail.Web.Tests.TestSupport;

namespace Gouws.HideMyEmail.Web.Tests.Integration;

public sealed class UsersApiTests : IDisposable
{
	private readonly HideMyEmailFactory _factory = new();

	public void Dispose() => _factory.Dispose();

	private async Task<UserDto> MeAsync(HttpClient client) =>
		await (await client.GetAsync("/api/auth/me")).ReadAsync<UserDto>();

	[Fact]
	public async Task Admin_CreatesAndListsUsers()
	{
		var admin = await _factory.LoginAsync();

		var response = await admin.PostAsJsonAsync("/api/users", new
		{
			email = "alice@example.test",
			displayName = "Alice",
			password = HideMyEmailFactory.UserPassword,
			isAdmin = false,
		});

		response.StatusCode.Should().Be(HttpStatusCode.Created);
		var alice = await response.ReadAsync<UserDto>();
		alice.Should().BeEquivalentTo(new
		{
			Email = "alice@example.test",
			DisplayName = "Alice",
			Roles = new[] { "User" },
			IsAdmin = false,
			AliasCount = 0,
		});
		var users = await (await admin.GetAsync("/api/users")).ReadAsync<List<UserDto>>();
		users.Select(u => u.Email).Should().BeEquivalentTo(
			HideMyEmailFactory.AdminEmail, "alice@example.test");
	}

	[Fact]
	public async Task Create_DuplicateEmail_Returns409()
	{
		var admin = await _factory.LoginAsync();

		var response = await admin.PostAsJsonAsync("/api/users", new
		{
			email = HideMyEmailFactory.AdminEmail.ToUpperInvariant(),
			password = HideMyEmailFactory.UserPassword,
			isAdmin = false,
		});

		response.StatusCode.Should().Be(HttpStatusCode.Conflict);
	}

	[Theory]
	[InlineData("short1!A")]
	[InlineData("alllowercaseletters")]
	public async Task Create_WeakPassword_Returns400(string password)
	{
		var admin = await _factory.LoginAsync();

		var response = await admin.PostAsJsonAsync("/api/users",
			new { email = "weak@example.test", password, isAdmin = false });

		response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
		(await response.ReadJsonAsync()).GetProperty("errors").TryGetProperty("password", out _)
			.Should().BeTrue();
	}

	[Fact]
	public async Task NonAdmin_Gets403OnUserAdminAndSync()
	{
		var admin = await _factory.LoginAsync();
		var (alice, client) = await _factory.CreateUserAndLoginAsync(admin, "alice@example.test");

		(await client.GetAsync("/api/users")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
		(await client.PostAsJsonAsync("/api/users", new
		{
			email = "evil@example.test",
			password = HideMyEmailFactory.UserPassword,
			isAdmin = true,
		})).StatusCode.Should().Be(HttpStatusCode.Forbidden);
		(await client.PatchAsJsonAsync($"/api/users/{alice.Id}", new { isAdmin = true }))
			.StatusCode.Should().Be(HttpStatusCode.Forbidden);
		(await client.DeleteAsync($"/api/users/{alice.Id}")).StatusCode
			.Should().Be(HttpStatusCode.Forbidden);
		(await client.PostAsJsonAsync("/api/sync", new { })).StatusCode
			.Should().Be(HttpStatusCode.Forbidden);

		(await MeAsync(client)).IsAdmin.Should().BeFalse();
	}

	[Fact]
	public async Task DemotingTheLastAdmin_Returns409()
	{
		var admin = await _factory.LoginAsync();
		var me = await MeAsync(admin);

		var response = await admin.PatchAsJsonAsync($"/api/users/{me.Id}", new { isAdmin = false });

		response.StatusCode.Should().Be(HttpStatusCode.Conflict);
		(await MeAsync(admin)).IsAdmin.Should().BeTrue();
	}

	[Fact]
	public async Task DemotingAnAdmin_WhenAnotherAdminExists_Works()
	{
		var admin = await _factory.LoginAsync();
		var (second, _) = await _factory.CreateUserAndLoginAsync(admin, "second@example.test",
			isAdmin: true);

		var response = await admin.PatchAsJsonAsync($"/api/users/{second.Id}",
			new { isAdmin = false, displayName = "Demoted" });

		response.StatusCode.Should().Be(HttpStatusCode.OK);
		var updated = await response.ReadAsync<UserDto>();
		updated.IsAdmin.Should().BeFalse();
		updated.Roles.Should().Equal("User");
		updated.DisplayName.Should().Be("Demoted");
	}

	[Fact]
	public async Task DeletingSelf_Returns409()
	{
		var admin = await _factory.LoginAsync();
		var me = await MeAsync(admin);

		(await admin.DeleteAsync($"/api/users/{me.Id}")).StatusCode
			.Should().Be(HttpStatusCode.Conflict);
	}

	[Fact]
	public async Task DeletingUserWhoOwnsAliases_Returns409_ThenWorksOnceTheyAreGone()
	{
		var admin = await _factory.LoginAsync();
		var (alice, aliceClient) =
			await _factory.CreateUserAndLoginAsync(admin, "alice@example.test");
		var create = await aliceClient.PostAsJsonAsync("/api/aliases",
			new { domain = HideMyEmailFactory.FakeDomain, localPart = "owned" });
		var alias = await create.ReadAsync<AliasDto>();

		var users = await (await admin.GetAsync("/api/users")).ReadAsync<List<UserDto>>();
		users.Single(u => u.Id == alice.Id).AliasCount.Should().Be(1);
		(await admin.DeleteAsync($"/api/users/{alice.Id}")).StatusCode
			.Should().Be(HttpStatusCode.Conflict);

		(await aliceClient.DeleteAsync($"/api/aliases/{alias.Id}")).StatusCode
			.Should().Be(HttpStatusCode.NoContent);
		(await admin.DeleteAsync($"/api/users/{alice.Id}")).StatusCode
			.Should().Be(HttpStatusCode.NoContent);
		(await admin.DeleteAsync($"/api/users/{alice.Id}")).StatusCode
			.Should().Be(HttpStatusCode.NotFound);
	}

	[Fact]
	public async Task UnknownUser_Returns404OnPatch()
	{
		var admin = await _factory.LoginAsync();

		(await admin.PatchAsJsonAsync("/api/users/does-not-exist", new { displayName = "x" }))
			.StatusCode.Should().Be(HttpStatusCode.NotFound);
	}
}
