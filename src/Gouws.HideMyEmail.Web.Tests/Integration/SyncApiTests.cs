using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Gouws.HideMyEmail.Web.Dtos;
using Gouws.HideMyEmail.Web.Entities;
using Gouws.HideMyEmail.Web.Tests.TestSupport;

namespace Gouws.HideMyEmail.Web.Tests.Integration;

public sealed class SyncApiTests : IDisposable
{
	private readonly HideMyEmailFactory _factory = new();

	public void Dispose() => _factory.Dispose();

	[Fact]
	public async Task Sync_ImportsFakeSampleRulesOwnedByTheAdmin_AndIsIdempotent()
	{
		var admin = await _factory.LoginAsync();

		var first = await admin.PostAsJsonAsync("/api/sync", new { });
		first.StatusCode.Should().Be(HttpStatusCode.OK);
		var json = await first.ReadJsonAsync();
		json.EnumerateObject().Select(p => p.Name).Should().BeEquivalentTo(
			"imported", "updated", "unchanged", "skipped", "missingAtProvider", "errors");
		(await first.ReadAsync<SyncResultDto>())
			.Should().BeEquivalentTo(new SyncResultDto(2, 0, 0, 1, 0, []));

		var aliases = await (await admin.GetAsync("/api/aliases")).ReadAsync<List<AliasDto>>();
		aliases.Should().HaveCount(2).And.OnlyContain(a => a.Source == AliasSource.Imported
			&& a.OwnerEmail == HideMyEmailFactory.AdminEmail && a.Provider == "Fake");

		var second = await (await admin.PostAsync("/api/sync", null)).ReadAsync<SyncResultDto>();
		second.Should().BeEquivalentTo(new SyncResultDto(0, 0, 2, 1, 0, []));
	}

	[Fact]
	public async Task Sync_ProviderFailure_Returns502()
	{
		BrokenProvider.Register(_factory);
		var admin = await _factory.LoginAsync();

		var response = await admin.PostAsJsonAsync("/api/sync",
			new { provider = BrokenProvider.ProviderKey });

		response.StatusCode.Should().Be(HttpStatusCode.BadGateway);
		(await response.ReadJsonAsync()).GetProperty("provider").GetString().Should().Be("Broken");
	}
}
