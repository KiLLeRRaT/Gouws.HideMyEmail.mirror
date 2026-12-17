using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Gouws.HideMyEmail.Web.Dtos;
using Gouws.HideMyEmail.Web.Entities;
using Gouws.HideMyEmail.Web.Infrastructure;
using Gouws.HideMyEmail.Web.Tests.TestSupport;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace Gouws.HideMyEmail.Web.Tests.Integration;

public sealed class AuthApiTests : IDisposable
{
	private readonly HideMyEmailFactory _factory = new();

	private static readonly object WrongCurrentPassword =
		new { currentPassword = "Wrong-Passw0rd!", newPassword = "Brand-New-Passw0rd!" };

	public void Dispose() => _factory.Dispose();

	public static TheoryData<string, string> ProtectedEndpoints => new()
	{
		{ "POST", "/api/auth/logout" },
		{ "GET", "/api/auth/me" },
		{ "POST", "/api/auth/change-password" },
		{ "GET", "/api/users" },
		{ "POST", "/api/users" },
		{ "PATCH", "/api/users/some-id" },
		{ "DELETE", "/api/users/some-id" },
		{ "GET", "/api/providers" },
		{ "GET", "/api/destinations" },
		{ "GET", "/api/aliases" },
		{ "GET", "/api/aliases/1" },
		{ "GET", "/api/aliases/suggestion" },
		{ "POST", "/api/aliases" },
		{ "PATCH", "/api/aliases/1" },
		{ "DELETE", "/api/aliases/1" },
		{ "POST", "/api/sync" },
	};

	[Theory]
	[MemberData(nameof(ProtectedEndpoints))]
	public async Task ProtectedEndpoint_Anonymous_Returns401WithoutRedirect(string method,
		string path)
	{
		var client = _factory.CreateApiClient();
		var request = new HttpRequestMessage(new HttpMethod(method), path);
		if (method is "POST" or "PATCH")
		{
			request.Content = JsonContent.Create(new { });
		}

		var response = await client.SendAsync(request);

		response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
		response.Headers.Location.Should().BeNull();
	}

	[Theory]
	[MemberData(nameof(ProtectedEndpoints))]
	public async Task ProtectedEndpoint_AnonymousWithoutAntiForgeryHeader_Returns401Not400(
		string method, string path)
	{
		var client = _factory.CreateApiClient(antiForgeryHeader: false);
		var request = new HttpRequestMessage(new HttpMethod(method), path);
		if (method is "POST" or "PATCH")
		{
			request.Content = JsonContent.Create(new { });
		}

		var response = await client.SendAsync(request);

		response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
	}

	public static TheoryData<string, string> UnsafeAdminEndpoints => new()
	{
		{ "POST", "/api/auth/logout" },
		{ "POST", "/api/auth/change-password" },
		{ "POST", "/api/sync" },
		{ "POST", "/api/aliases" },
		{ "PATCH", "/api/aliases/1" },
		{ "DELETE", "/api/aliases/1" },
		{ "POST", "/api/users" },
	};

	[Theory]
	[MemberData(nameof(UnsafeAdminEndpoints))]
	public async Task UnsafeEndpoint_AuthenticatedWithoutAntiForgeryHeader_Returns400Problem(
		string method, string path)
	{
		var client = (await _factory.LoginAsync()).WithoutAntiForgeryHeader();
		var request = new HttpRequestMessage(new HttpMethod(method), path);
		if (method is "POST" or "PATCH")
		{
			request.Content = JsonContent.Create(new { domain = HideMyEmailFactory.FakeDomain });
		}

		var response = await client.SendAsync(request);

		response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
		response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
		(await response.ReadJsonAsync()).GetProperty("title").GetString()
			.Should().Be("Missing anti-forgery header");
	}

	[Fact]
	public async Task Logout_WithoutAntiForgeryHeader_KeepsTheSession()
	{
		var client = (await _factory.LoginAsync()).WithoutAntiForgeryHeader();

		(await client.PostAsync("/api/auth/logout", null)).StatusCode
			.Should().Be(HttpStatusCode.BadRequest);

		(await client.GetAsync("/api/auth/me")).StatusCode.Should().Be(HttpStatusCode.OK,
			"a safe GET needs no header and the session must survive the rejected logout");
	}

	[Fact]
	public async Task Sync_NonAdminWithoutAntiForgeryHeader_Returns403Not400()
	{
		var admin = await _factory.LoginAsync();
		var (_, alice) = await _factory.CreateUserAndLoginAsync(admin, "alice@example.test");
		alice.WithoutAntiForgeryHeader();

		(await alice.PostAsJsonAsync("/api/sync", new { })).StatusCode
			.Should().Be(HttpStatusCode.Forbidden);
	}

	[Fact]
	public async Task Login_WithoutAntiForgeryHeader_Returns400AndNoCookie()
	{
		var client = _factory.CreateApiClient(antiForgeryHeader: false);

		var response = await client.PostAsJsonAsync("/api/auth/login", new
		{
			email = HideMyEmailFactory.AdminEmail,
			password = HideMyEmailFactory.AdminPassword,
		});

		response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
		(await response.ReadJsonAsync()).GetProperty("title").GetString()
			.Should().Be("Missing anti-forgery header");
		response.Headers.Contains("Set-Cookie").Should().BeFalse();
	}

	[Fact]
	public async Task Login_UnknownEmail_StillVerifiesThePasswordAgainstADummyHash()
	{
		var hasher = new RecordingPasswordHasher();
		_factory.ConfigureServices += services =>
			services.AddSingleton<IPasswordHasher<AppUser>>(hasher);
		var client = _factory.CreateApiClient();

		var response = await client.PostAsJsonAsync("/api/auth/login",
			new { email = "nobody@example.test", password = "Timing-Probe-Passw0rd!" });

		response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
		hasher.VerifiedPasswords.Should().Contain("Timing-Probe-Passw0rd!");
	}

	[Fact]
	public async Task ChangePassword_WrongCurrentPassword_CountsTowardsLockout()
	{
		var admin = await _factory.LoginAsync();
		var (_, bob) = await _factory.CreateUserAndLoginAsync(admin, "bob@example.test");

		for (var i = 0; i < 5; i++)
		{
			(await bob.PostAsJsonAsync("/api/auth/change-password", WrongCurrentPassword))
				.StatusCode.Should().Be(HttpStatusCode.BadRequest);
		}

		var locked = await bob.PostAsJsonAsync("/api/auth/change-password", new
		{
			currentPassword = HideMyEmailFactory.UserPassword,
			newPassword = "Brand-New-Passw0rd!",
		});
		locked.StatusCode.Should().Be(HttpStatusCode.BadRequest, "the account is locked out");
		(await locked.ReadJsonAsync()).GetProperty("errors").GetProperty("currentPassword")[0]
			.GetString().Should().Contain("Too many failed attempts");
		(await _factory.CreateApiClient().PostAsJsonAsync("/api/auth/login",
				new { email = "bob@example.test", password = HideMyEmailFactory.UserPassword }))
			.StatusCode.Should().Be(HttpStatusCode.Unauthorized, "login is locked out too");
	}

	[Fact]
	public async Task ChangePassword_SharesTheLoginRateLimit()
	{
		var client = await _factory.LoginAsync();
		var statuses = new List<HttpStatusCode>();

		// The login above used one permit of the shared window.
		for (var i = 1; i <= RateLimitPolicies.LoginPermitsPerMinute; i++)
		{
			statuses.Add((await client.PostAsJsonAsync("/api/auth/change-password",
				WrongCurrentPassword)).StatusCode);
		}

		statuses.Take(RateLimitPolicies.LoginPermitsPerMinute - 1)
			.Should().OnlyContain(s => s == HttpStatusCode.BadRequest);
		statuses.Last().Should().Be(HttpStatusCode.TooManyRequests);
	}

	[Fact]
	public async Task Login_WrongPassword_Returns401ProblemAndNoCookie()
	{
		var client = _factory.CreateApiClient();

		var response = await client.PostAsJsonAsync("/api/auth/login",
			new { email = HideMyEmailFactory.AdminEmail, password = "Wrong-Passw0rd!" });

		response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
		response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
		response.Headers.Contains("Set-Cookie").Should().BeFalse();
		(await client.GetAsync("/api/auth/me")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
	}

	[Fact]
	public async Task Login_UnknownEmail_Returns401()
	{
		var response = await _factory.CreateApiClient().PostAsJsonAsync("/api/auth/login",
			new { email = "nobody@example.test", password = HideMyEmailFactory.AdminPassword });

		response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
	}

	[Fact]
	public async Task Login_RightPassword_SetsHardenedCookieAndMeReturnsUser()
	{
		var client = _factory.CreateApiClient();

		var login = await client.PostAsJsonAsync("/api/auth/login", new
		{
			email = HideMyEmailFactory.AdminEmail,
			password = HideMyEmailFactory.AdminPassword,
		});

		login.StatusCode.Should().Be(HttpStatusCode.NoContent);
		var cookie = login.Headers.GetValues("Set-Cookie")
			.Single(c => c.StartsWith(HostingExtensions.AuthCookieName + "="));
		cookie.Should().ContainEquivalentOf("httponly").And.ContainEquivalentOf("samesite=strict");

		var me = await client.GetAsync("/api/auth/me");
		me.StatusCode.Should().Be(HttpStatusCode.OK);
		var user = await me.ReadAsync<UserDto>();
		user.Email.Should().Be(HideMyEmailFactory.AdminEmail);
		user.IsAdmin.Should().BeTrue();
		user.Roles.Should().Equal("Admin");
	}

	[Fact]
	public async Task Me_HasExactlyTheUserDtoProperties()
	{
		var client = await _factory.LoginAsync();

		var json = await (await client.GetAsync("/api/auth/me")).ReadJsonAsync();

		json.EnumerateObject().Select(p => p.Name).Should().BeEquivalentTo(
			"id", "email", "displayName", "roles", "isAdmin", "createdUtc", "aliasCount",
			"defaultForwardTo");
		json.GetProperty("roles").ValueKind.Should().Be(JsonValueKind.Array);
		json.GetProperty("createdUtc").GetString().Should().EndWith("Z");
	}

	[Fact]
	public async Task Logout_ClearsSession()
	{
		var client = await _factory.LoginAsync();

		(await client.PostAsync("/api/auth/logout", null)).StatusCode
			.Should().Be(HttpStatusCode.NoContent);

		(await client.GetAsync("/api/auth/me")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
	}

	[Fact]
	public async Task Lockout_AfterFiveFailures_EvenTheRightPasswordIs401_UntilAdminResets()
	{
		var admin = await _factory.LoginAsync();
		var (bob, _) = await _factory.CreateUserAndLoginAsync(admin, "bob@example.test");
		var anonymous = _factory.CreateApiClient();

		for (var i = 0; i < 5; i++)
		{
			(await anonymous.PostAsJsonAsync("/api/auth/login",
					new { email = "bob@example.test", password = "Wrong-Passw0rd!" }))
				.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
		}

		(await anonymous.PostAsJsonAsync("/api/auth/login",
				new { email = "bob@example.test", password = HideMyEmailFactory.UserPassword }))
			.StatusCode.Should().Be(HttpStatusCode.Unauthorized, "the account is locked out");

		(await admin.PatchAsJsonAsync($"/api/users/{bob.Id}",
				new { password = "Reset-Passw0rd!!" }))
			.StatusCode.Should().Be(HttpStatusCode.OK);
		(await anonymous.PostAsJsonAsync("/api/auth/login",
				new { email = "bob@example.test", password = "Reset-Passw0rd!!" }))
			.StatusCode.Should().Be(HttpStatusCode.NoContent);
	}

	[Fact]
	public async Task Login_IsRateLimited()
	{
		var client = _factory.CreateApiClient();
		var statuses = new List<HttpStatusCode>();

		for (var i = 0; i <= RateLimitPolicies.LoginPermitsPerMinute; i++)
		{
			statuses.Add((await client.PostAsJsonAsync("/api/auth/login",
				new { email = "nobody@example.test", password = "whatever-password" })).StatusCode);
		}

		statuses.Take(RateLimitPolicies.LoginPermitsPerMinute)
			.Should().OnlyContain(s => s == HttpStatusCode.Unauthorized);
		statuses.Last().Should().Be(HttpStatusCode.TooManyRequests);
	}

	[Fact]
	public async Task ChangePassword_Works_AndRejectsWrongCurrentOrWeakNew()
	{
		var client = await _factory.LoginAsync();

		var wrong = await client.PostAsJsonAsync("/api/auth/change-password",
			new { currentPassword = "nope-nope-nope", newPassword = "Brand-New-Passw0rd!" });
		wrong.StatusCode.Should().Be(HttpStatusCode.BadRequest);
		(await wrong.ReadJsonAsync()).GetProperty("errors").TryGetProperty("currentPassword", out _)
			.Should().BeTrue();

		var weak = await client.PostAsJsonAsync("/api/auth/change-password",
			new { currentPassword = HideMyEmailFactory.AdminPassword, newPassword = "short" });
		weak.StatusCode.Should().Be(HttpStatusCode.BadRequest);
		(await weak.ReadJsonAsync()).GetProperty("errors").TryGetProperty("newPassword", out _)
			.Should().BeTrue();

		(await client.PostAsJsonAsync("/api/auth/change-password", new
		{
			currentPassword = HideMyEmailFactory.AdminPassword,
			newPassword = "Brand-New-Passw0rd!",
		})).StatusCode.Should().Be(HttpStatusCode.NoContent);
		(await client.GetAsync("/api/auth/me")).StatusCode.Should().Be(HttpStatusCode.OK);
		await _factory.LoginAsync(HideMyEmailFactory.AdminEmail, "Brand-New-Passw0rd!");
	}
}
