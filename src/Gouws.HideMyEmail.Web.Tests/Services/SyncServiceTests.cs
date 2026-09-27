using FluentAssertions;
using Gouws.HideMyEmail.Web.Data;
using Gouws.HideMyEmail.Web.Dtos;
using Gouws.HideMyEmail.Web.EmailRouting;
using Gouws.HideMyEmail.Web.Entities;
using Gouws.HideMyEmail.Web.Services;
using Gouws.HideMyEmail.Web.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace Gouws.HideMyEmail.Web.Tests.Services;

public sealed class SyncServiceTests : IAsyncLifetime
{
	private const string Domain = "example.test";
	private static readonly DateTimeOffset Now = new(2026, 9, 1, 12, 0, 0, TimeSpan.Zero);

	private readonly TestDatabase _database = new();
	private readonly Mock<IEmailRoutingProvider> _provider = new();
	private readonly List<RoutingRule> _rules = [];
	private readonly TestCurrentUser _currentUser = new("pending", isAdmin: true);
	private readonly FixedTimeProvider _time = new(Now);
	private AppUser _admin = null!;
	private AppUser _alice = null!;

	public async Task InitializeAsync()
	{
		_admin = await _database.AddUserAsync("admin@example.test");
		_alice = await _database.AddUserAsync("alice@example.test");
		_currentUser.Id = _admin.Id;

		_provider.SetupGet(p => p.Key).Returns("Test");
		_provider.Setup(p => p.GetDomainsAsync(It.IsAny<CancellationToken>()))
			.ReturnsAsync([new RoutingDomain(Domain)]);
		_provider.Setup(p => p.ListRulesAsync(Domain, It.IsAny<CancellationToken>()))
			.ReturnsAsync(() => _rules.ToList());
	}

	public Task DisposeAsync()
	{
		_database.Dispose();
		return Task.CompletedTask;
	}

	private async Task<SyncResultDto> SyncAsync(SyncRequest? request = null)
	{
		await using var db = _database.CreateContext();
		var service = new SyncService(db, new TestRegistry(_provider.Object), _currentUser, _time,
			NullLogger<SyncService>.Instance);
		return await service.SyncAsync(request ?? new SyncRequest(), CancellationToken.None);
	}

	private async Task<List<EmailAlias>> StoredAsync()
	{
		await using var db = _database.CreateContext();
		return await db.EmailAliases.OrderBy(a => a.Address).ToListAsync();
	}

	private static RoutingRule Simple(string id, string address, string forwardTo = "me@home.test",
		string? name = null, bool enabled = true) =>
		RoutingRule.SimpleForward(id, Domain, name, enabled, address, forwardTo);

	private static IEnumerable<RoutingRule> Unimportable() =>
	[
		new RoutingRule("catch-all", Domain, "catch-all", true,
			[new RoutingMatcher("all", null, null)],
			[new RoutingAction("forward", ["x@home.test"])]),
		new RoutingRule("worker", Domain, null, true,
			[new RoutingMatcher("literal", "to", "w@example.test")],
			[new RoutingAction("worker", ["my-worker"])]),
		new RoutingRule("drop", Domain, null, true,
			[new RoutingMatcher("literal", "to", "d@example.test")],
			[new RoutingAction("drop", [])]),
		new RoutingRule("multi", Domain, null, true,
			[new RoutingMatcher("literal", "to", "m1@example.test"),
				new RoutingMatcher("literal", "to", "m2@example.test")],
			[new RoutingAction("forward", ["x@home.test"])]),
	];

	[Fact]
	public async Task Sync_ImportsNewUpdatesChangedCountsUnchangedAndSkipsNonForwardRules()
	{
		await _database.AddAliasAsync(_alice.Id, "changed@example.test", ruleId: "r-changed",
			forwardTo: "me@home.test", label: "Old");
		await _database.AddAliasAsync(_alice.Id, "same@example.test", ruleId: "r-same",
			forwardTo: "me@home.test", label: "Same");
		_rules.AddRange([
			Simple("r-new", "New@Example.test", name: "Imported one"),
			Simple("r-changed", "changed@example.test", name: "New label", enabled: false),
			Simple("r-same", "same@example.test", name: "Same"),
		]);
		_rules.AddRange(Unimportable());

		var result = await SyncAsync();

		result.Should().BeEquivalentTo(new SyncResultDto(1, 1, 1, 4, 0, []));
		var stored = await StoredAsync();
		var imported = stored.Single(a => a.ProviderRuleId == "r-new");
		imported.Address.Should().Be("new@example.test");
		imported.Source.Should().Be(AliasSource.Imported);
		imported.OwnerId.Should().Be(_admin.Id);
		imported.Label.Should().Be("Imported one");
		imported.Provider.Should().Be("Test");
		imported.LastSyncedUtc.Should().Be(Now.UtcDateTime);

		var changed = stored.Single(a => a.ProviderRuleId == "r-changed");
		changed.Label.Should().Be("New label");
		changed.IsEnabled.Should().BeFalse();
		changed.OwnerId.Should().Be(_alice.Id, "existing aliases keep their owner");
		changed.UpdatedUtc.Should().Be(Now.UtcDateTime);

		stored.Should().NotContain(a => a.Address.StartsWith("w@") || a.Address.StartsWith("d@")
			|| a.Address.StartsWith("m1@"));
	}

	[Fact]
	public async Task Sync_FlagsMissingAtProviderWithoutDeleting_AndClearsFlagWhenRuleReappears()
	{
		await _database.AddAliasAsync(_alice.Id, "gone@example.test", ruleId: "r-gone",
			forwardTo: "me@home.test");

		var first = await SyncAsync();

		first.MissingAtProvider.Should().Be(1);
		(await StoredAsync()).Single().IsMissingAtProvider.Should().BeTrue();

		_rules.Add(Simple("r-gone", "gone@example.test"));
		var second = await SyncAsync();

		second.MissingAtProvider.Should().Be(0);
		second.Updated.Should().Be(1);
		(await StoredAsync()).Single().IsMissingAtProvider.Should().BeFalse();
	}

	[Fact]
	public async Task Sync_IsIdempotent()
	{
		await _database.AddAliasAsync(_alice.Id, "gone@example.test", ruleId: "r-gone");
		_rules.AddRange([Simple("r1", "one@example.test"), Simple("r2", "two@example.test")]);
		_rules.AddRange(Unimportable());

		var first = await SyncAsync();
		_time.Now = Now.AddHours(1);
		var second = await SyncAsync();

		first.Should().BeEquivalentTo(new SyncResultDto(2, 0, 0, 4, 1, []));
		second.Should().BeEquivalentTo(new SyncResultDto(0, 0, 2, 4, 1, []));
		var stored = await StoredAsync();
		stored.Should().HaveCount(3);
		stored.Where(a => a.Source == AliasSource.Imported)
			.Should().OnlyContain(a => a.UpdatedUtc == Now.UtcDateTime
				&& a.LastSyncedUtc == Now.AddHours(1).UtcDateTime);
	}

	[Fact]
	public async Task Sync_RelinksLocalAliasWhoseRuleWasRecreated()
	{
		await _database.AddAliasAsync(_alice.Id, "keep@example.test", ruleId: "old-id",
			forwardTo: "me@home.test");
		_rules.Add(Simple("new-id", "keep@example.test"));

		var result = await SyncAsync();

		result.Should().BeEquivalentTo(new SyncResultDto(0, 1, 0, 0, 0, []));
		var alias = (await StoredAsync()).Single();
		alias.ProviderRuleId.Should().Be("new-id");
		alias.OwnerId.Should().Be(_alice.Id);
		alias.IsMissingAtProvider.Should().BeFalse();
	}

	[Fact]
	public async Task Sync_RuleAddressedToAnotherDomain_IsSkippedNotImported()
	{
		_rules.AddRange([
			Simple("r-in", "in@example.test"),
			Simple("r-out", "out@elsewhere.test"),
			Simple("r-sub", "sub@mail.example.test"),
		]);

		var result = await SyncAsync();

		result.Should().BeEquivalentTo(new SyncResultDto(1, 0, 0, 2, 0, []));
		(await StoredAsync()).Select(a => a.Address).Should().Equal("in@example.test");
	}

	[Fact]
	public async Task Sync_ByNonAdmin_IsForbidden()
	{
		_currentUser.IsAdmin = false;

		var act = () => SyncAsync();

		await act.Should().ThrowAsync<ForbiddenException>();
	}

	[Fact]
	public async Task Sync_WhenEveryDomainFails_ThrowsProviderException()
	{
		_provider.Setup(p => p.ListRulesAsync(Domain, It.IsAny<CancellationToken>()))
			.ThrowsAsync(new EmailRoutingProviderException("Test", "down"));

		var act = () => SyncAsync();

		await act.Should().ThrowAsync<EmailRoutingProviderException>();
	}

	[Fact]
	public async Task Sync_PartialFailure_ReportsErrorAndDoesNotFlagFailedDomain()
	{
		_provider.Setup(p => p.GetDomainsAsync(It.IsAny<CancellationToken>()))
			.ReturnsAsync([new RoutingDomain(Domain), new RoutingDomain("broken.test")]);
		_provider.Setup(p => p.ListRulesAsync("broken.test", It.IsAny<CancellationToken>()))
			.ThrowsAsync(new EmailRoutingProviderException("Test", "zone offline"));
		await _database.AddAliasAsync(_alice.Id, "keep@broken.test", ruleId: "b-1");
		_rules.Add(Simple("r1", "one@example.test"));

		var result = await SyncAsync();

		result.Imported.Should().Be(1);
		result.Errors.Should().ContainSingle().Which.Should().Contain("zone offline");
		(await StoredAsync()).Single(a => a.ProviderRuleId == "b-1").IsMissingAtProvider
			.Should().BeFalse();
	}

	[Fact]
	public async Task Sync_UnknownDomain_IsValidationError()
	{
		var act = () => SyncAsync(new SyncRequest { Domain = "nowhere.test" });

		(await act.Should().ThrowAsync<RequestValidationException>())
			.Which.Errors.Should().ContainKey("domain");
	}
}
