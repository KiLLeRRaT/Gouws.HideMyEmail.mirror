using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Gouws.HideMyEmail.Web.Dtos;
using Gouws.HideMyEmail.Web.Tests.TestSupport;

namespace Gouws.HideMyEmail.Web.Tests.Integration;

public sealed class SeedingTests : IDisposable
{
	private readonly string _databasePath =
		Path.Combine(Path.GetTempPath(), $"hme-seed-{Guid.NewGuid():N}.db");

	public void Dispose() => HideMyEmailFactory.DeleteDatabase(_databasePath);

	[Fact]
	public async Task EmptyDatabase_SeedsAdminFromConfig()
	{
		using var factory = new HideMyEmailFactory(_databasePath);
		var client = await factory.LoginAsync();

		var me = await (await client.GetAsync("/api/auth/me")).ReadAsync<UserDto>();

		me.Email.Should().Be(HideMyEmailFactory.AdminEmail);
		me.IsAdmin.Should().BeTrue();
		me.Roles.Should().Equal("Admin");
	}

	[Theory]
	[InlineData("", HideMyEmailFactory.AdminPassword)]
	[InlineData(HideMyEmailFactory.AdminEmail, "")]
	public void EmptyDatabase_WithoutAdminSettings_RefusesToStart(string email, string password)
	{
		using var factory = new HideMyEmailFactory(_databasePath);
		factory.Settings["Admin:Email"] = email;
		factory.Settings["Admin:Password"] = password;

		var act = () => factory.CreateClient();

		act.Should().Throw<InvalidOperationException>().WithMessage("*Admin:Email*Admin:Password*");
	}

	[Fact]
	public async Task ExistingUsers_StartWithoutAdminSettings_AndAreNeverReseeded()
	{
		using (var first = new HideMyEmailFactory(_databasePath) { KeepDatabase = true })
		{
			await first.LoginAsync();
		}

		using var second = new HideMyEmailFactory(_databasePath);
		second.Settings["Admin:Email"] = "";
		second.Settings["Admin:Password"] = "";
		var admin = await second.LoginAsync();

		var users = await (await admin.GetAsync("/api/users")).ReadAsync<List<UserDto>>();
		users.Should().ContainSingle();

		using var third = new HideMyEmailFactory(_databasePath);
		third.Settings["Admin:Email"] = "other@example.test";
		third.Settings["Admin:Password"] = "Other-Passw0rd!!";
		var client = third.CreateApiClient();
		(await client.PostAsJsonAsync("/api/auth/login",
				new { email = "other@example.test", password = "Other-Passw0rd!!" }))
			.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
	}
}
