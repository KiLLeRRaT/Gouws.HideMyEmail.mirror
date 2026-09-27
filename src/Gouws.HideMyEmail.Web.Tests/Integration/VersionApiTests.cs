using System.Net;
using System.Text.Json;
using FluentAssertions;
using Gouws.HideMyEmail.Web.Tests.TestSupport;

namespace Gouws.HideMyEmail.Web.Tests.Integration;

public sealed class VersionApiTests : IDisposable
{
	private readonly HideMyEmailFactory _factory = new();

	public void Dispose() => _factory.Dispose();

	[Fact]
	public async Task Version_Anonymous_Returns401()
	{
		var response = await _factory.CreateApiClient().GetAsync("/api/version");

		response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
	}

	[Fact]
	public async Task Version_Authenticated_ReturnsVersionAndEnvironment()
	{
		var admin = await _factory.LoginAsync();

		var response = await admin.GetAsync("/api/version");

		response.StatusCode.Should().Be(HttpStatusCode.OK);
		var json = await response.ReadJsonAsync();
		json.EnumerateObject().Select(p => p.Name).Should().Equal(
			"version", "informationalVersion", "environment", "isProduction");
		var version = json.GetProperty("version").GetString();
		version.Should().MatchRegex(@"^\d+\.\d+\.\d+$");
		json.GetProperty("informationalVersion").GetString().Should().NotBeNullOrEmpty()
			.And.StartWith(version);
		json.GetProperty("environment").GetString().Should().Be("Testing");
		json.GetProperty("isProduction").ValueKind.Should().Be(JsonValueKind.False);
	}

	[Fact]
	public async Task Version_InProduction_ReportsIsProduction()
	{
		_factory.EnvironmentName = "Production";
		var admin = await _factory.LoginAsync();

		var json = await (await admin.GetAsync("/api/version")).ReadJsonAsync();

		json.GetProperty("environment").GetString().Should().Be("Production");
		json.GetProperty("isProduction").ValueKind.Should().Be(JsonValueKind.True);
	}
}
