using System.Net;
using FluentAssertions;
using Gouws.HideMyEmail.Web.Data;
using Gouws.HideMyEmail.Web.Dtos;
using Gouws.HideMyEmail.Web.EmailRouting;
using Gouws.HideMyEmail.Web.Entities;
using Gouws.HideMyEmail.Web.Services;
using Gouws.HideMyEmail.Web.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace Gouws.HideMyEmail.Web.Tests.Services;

public sealed class AliasServiceTests : IAsyncLifetime
{
	private const string Domain = "example.test";
	private static readonly DateTimeOffset Now = new(2026, 9, 1, 12, 0, 0, TimeSpan.Zero);

	private readonly TestDatabase _database = new();
	private readonly Mock<IEmailRoutingProvider> _provider = new();
	private readonly List<RoutingRule> _remoteRules = [];
	private readonly TestCurrentUser _currentUser = new("pending", isAdmin: false);
	private HideMyEmailDbContext _db = null!;
	private AppUser _admin = null!;
	private AppUser _alice = null!;
	private AppUser _bob = null!;
	private int _ruleCounter;

	public async Task InitializeAsync()
	{
		_admin = await _database.AddUserAsync("admin@example.test");
		_alice = await _database.AddUserAsync("alice@example.test");
		_bob = await _database.AddUserAsync("bob@example.test");
		_currentUser.Id = _alice.Id;
		_db = _database.CreateContext();

		_provider.SetupGet(p => p.Key).Returns("Test");
		_provider.Setup(p => p.GetDomainsAsync(It.IsAny<CancellationToken>()))
			.ReturnsAsync([new RoutingDomain(Domain)]);
		_provider.Setup(p => p.GetDestinationsAsync(It.IsAny<CancellationToken>()))
			.ReturnsAsync([
				new RoutingDestination("Alice@Example.test", true),
				new RoutingDestination("admin@example.test", true),
				new RoutingDestination("bob@example.test", true),
				new RoutingDestination("pending@example.test", false),
			]);
		_provider.Setup(p => p.CreateRuleAsync(It.IsAny<CreateRoutingRule>(),
				It.IsAny<CancellationToken>()))
			.ReturnsAsync((CreateRoutingRule r, CancellationToken _) => RoutingRule.SimpleForward(
				$"rule-{++_ruleCounter}", r.Domain, r.Name, r.Enabled, r.Address, r.ForwardTo));
		_provider.Setup(p => p.ListRulesAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync(() => _remoteRules.ToList());
	}

	public Task DisposeAsync()
	{
		_db.Dispose();
		_database.Dispose();
		return Task.CompletedTask;
	}

	private AliasService CreateService(string? defaultForwardTo = null) => new(
		_db,
		new TestRegistry(_provider.Object),
		new AliasGenerator(_db),
		_currentUser,
		Options.Create(new EmailRoutingOptions { DefaultForwardTo = defaultForwardTo }),
		new FixedTimeProvider(Now),
		NullLogger<AliasService>.Instance);

	private void ActAs(AppUser user, bool isAdmin = false)
	{
		_currentUser.Id = user.Id;
		_currentUser.IsAdmin = isAdmin;
	}

	private async Task<List<EmailAlias>> StoredAliasesAsync()
	{
		await using var db = _database.CreateContext();
		return await db.EmailAliases.ToListAsync();
	}

	[Fact]
	public async Task Create_CallsProviderFirstThenPersists()
	{
		var result = await CreateService().CreateAsync(new CreateAliasRequest
		{
			Domain = "Example.TEST",
			LocalPart = "  Shop.Test ",
			ForwardTo = "alice@example.test",
			Label = "Shop",
			Note = "local only",
		}, CancellationToken.None);

		_provider.Verify(p => p.CreateRuleAsync(
			new CreateRoutingRule(Domain, "shop.test@example.test", "Alice@Example.test", "Shop",
				true), It.IsAny<CancellationToken>()), Times.Once);

		var stored = (await StoredAliasesAsync()).Should().ContainSingle().Subject;
		stored.Address.Should().Be("shop.test@example.test");
		stored.LocalPart.Should().Be("shop.test");
		stored.Domain.Should().Be(Domain);
		stored.ProviderRuleId.Should().Be("rule-1");
		stored.Provider.Should().Be("Test");
		stored.OwnerId.Should().Be(_alice.Id);
		stored.Source.Should().Be(AliasSource.Created);
		stored.Note.Should().Be("local only");
		stored.IsEnabled.Should().BeTrue();
		stored.CreatedUtc.Should().Be(Now.UtcDateTime);
		stored.CreatedUtc.Kind.Should().Be(DateTimeKind.Utc);
		stored.LastSyncedUtc.Should().BeNull("only Sync sets it");

		result.Id.Should().Be(stored.Id);
		result.LastSyncedUtc.Should().BeNull();
		result.OwnerEmail.Should().Be("alice@example.test");
	}

	[Fact]
	public async Task Create_WithoutLocalPart_GeneratesWordWordNumber()
	{
		var result = await CreateService().CreateAsync(
			new CreateAliasRequest { Domain = Domain }, CancellationToken.None);

		result.LocalPart.Should().MatchRegex(@"^[a-z]+\.[a-z]+\.\d{3}$");
		result.Address.Should().Be($"{result.LocalPart}@{Domain}");
	}

	[Fact]
	public async Task Create_WithoutForwardTo_DefaultsToOwnEmailForUsers()
	{
		var result = await CreateService(defaultForwardTo: "admin@example.test").CreateAsync(
			new CreateAliasRequest { Domain = Domain, LocalPart = "abc" }, CancellationToken.None);

		result.ForwardTo.Should().Be("Alice@Example.test");
	}

	[Fact]
	public async Task Create_WithoutForwardTo_AdminUsesDefaultForwardTo()
	{
		ActAs(_admin, isAdmin: true);

		var result = await CreateService(defaultForwardTo: "bob@example.test").CreateAsync(
			new CreateAliasRequest { Domain = Domain, LocalPart = "abc" }, CancellationToken.None);

		result.ForwardTo.Should().Be("bob@example.test");
	}

	[Theory]
	[InlineData("ab")]
	[InlineData("has space")]
	[InlineData("bang!")]
	[InlineData(".leading")]
	[InlineData("trailing.")]
	[InlineData("dou..ble")]
	[InlineData("plus+tag")]
	[InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
	public async Task Create_InvalidLocalPart_IsValidationErrorAndProviderUntouched(string local)
	{
		var act = () => CreateService().CreateAsync(
			new CreateAliasRequest { Domain = Domain, LocalPart = local }, CancellationToken.None);

		(await act.Should().ThrowAsync<RequestValidationException>())
			.Which.Errors.Should().ContainKey("localPart");
		_provider.Verify(p => p.CreateRuleAsync(It.IsAny<CreateRoutingRule>(),
			It.IsAny<CancellationToken>()), Times.Never);
	}

	public static TheoryData<string> ReservedLocalParts =>
		new(AliasAddress.ReservedLocalParts.Order(StringComparer.Ordinal));

	[Theory]
	[MemberData(nameof(ReservedLocalParts))]
	public async Task Create_ReservedLocalPart_ByUser_IsValidationErrorAndProviderUntouched(
		string local)
	{
		var act = () => CreateService().CreateAsync(
			new CreateAliasRequest { Domain = Domain, LocalPart = $" {local.ToUpperInvariant()} " },
			CancellationToken.None);

		(await act.Should().ThrowAsync<RequestValidationException>())
			.Which.Errors["localPart"].Should().ContainSingle().Which.Should().Contain("reserved");
		_provider.Verify(p => p.CreateRuleAsync(It.IsAny<CreateRoutingRule>(),
			It.IsAny<CancellationToken>()), Times.Never);
	}

	[Theory]
	[MemberData(nameof(ReservedLocalParts))]
	public async Task Create_ReservedLocalPart_ByAdmin_IsAllowed(string local)
	{
		ActAs(_admin, isAdmin: true);

		var result = await CreateService().CreateAsync(
			new CreateAliasRequest { Domain = Domain, LocalPart = local }, CancellationToken.None);

		result.Address.Should().Be($"{local}@{Domain}");
	}

	[Theory]
	[InlineData("Existing@Example.TEST", "forward")]
	[InlineData("existing@example.test", "drop")]
	public async Task Create_AddressAlreadyRuledAtProvider_IsConflictAndProviderNotCreated(
		string remoteAddress, string action)
	{
		_remoteRules.Add(new RoutingRule("remote-1", Domain, null, true,
			[new RoutingMatcher("literal", "to", remoteAddress)],
			[new RoutingAction(action, action == "drop" ? [] : ["x@home.test"])]));

		var act = () => CreateService().CreateAsync(
			new CreateAliasRequest { Domain = Domain, LocalPart = "existing" },
			CancellationToken.None);

		(await act.Should().ThrowAsync<ConflictException>())
			.Which.Message.Should().Contain("at provider 'Test'")
			.And.EndWith("Ask an administrator to sync it, or choose another address.");
		_provider.Verify(p => p.CreateRuleAsync(It.IsAny<CreateRoutingRule>(),
			It.IsAny<CancellationToken>()), Times.Never);
		(await StoredAliasesAsync()).Should().BeEmpty();
	}

	[Fact]
	public async Task Create_AddressAlreadyRuledAtProvider_TellsAdminsToRunSync()
	{
		ActAs(_admin, isAdmin: true);
		_remoteRules.Add(RoutingRule.SimpleForward("remote-1", Domain, null, true,
			"existing@example.test", "x@home.test"));

		var act = () => CreateService().CreateAsync(
			new CreateAliasRequest { Domain = Domain, LocalPart = "existing" },
			CancellationToken.None);

		(await act.Should().ThrowAsync<ConflictException>())
			.Which.Message.Should().EndWith("Run Sync to import it.");
	}

	[Fact]
	public async Task Create_ProviderRuleForADifferentAddress_DoesNotBlock()
	{
		_remoteRules.Add(RoutingRule.SimpleForward("remote-1", Domain, null, true,
			"other@example.test", "x@home.test"));

		var result = await CreateService().CreateAsync(
			new CreateAliasRequest { Domain = Domain, LocalPart = "existing" },
			CancellationToken.None);

		result.Address.Should().Be("existing@example.test");
	}

	[Fact]
	public async Task Create_UnknownDomain_IsValidationError()
	{
		var act = () => CreateService().CreateAsync(
			new CreateAliasRequest { Domain = "elsewhere.test", LocalPart = "abc" },
			CancellationToken.None);

		(await act.Should().ThrowAsync<RequestValidationException>())
			.Which.Errors.Should().ContainKey("domain");
	}

	[Fact]
	public async Task Create_UnknownProvider_IsValidationError()
	{
		var act = () => CreateService().CreateAsync(
			new CreateAliasRequest { Provider = "Nope", Domain = Domain, LocalPart = "abc" },
			CancellationToken.None);

		(await act.Should().ThrowAsync<RequestValidationException>())
			.Which.Errors.Should().ContainKey("provider");
	}

	[Fact]
	public async Task Create_DuplicateAddress_IsConflictAndProviderUntouched()
	{
		await _database.AddAliasAsync(_bob.Id, "taken@example.test");

		var act = () => CreateService().CreateAsync(
			new CreateAliasRequest { Domain = Domain, LocalPart = "TAKEN" },
			CancellationToken.None);

		await act.Should().ThrowAsync<ConflictException>();
		_provider.Verify(p => p.CreateRuleAsync(It.IsAny<CreateRoutingRule>(),
			It.IsAny<CancellationToken>()), Times.Never);
	}

	[Fact]
	public async Task Create_ProviderFailure_PersistsNothing()
	{
		_provider.Setup(p => p.CreateRuleAsync(It.IsAny<CreateRoutingRule>(),
				It.IsAny<CancellationToken>()))
			.ThrowsAsync(new EmailRoutingProviderException("Test", "down",
				HttpStatusCode.ServiceUnavailable));

		var act = () => CreateService().CreateAsync(
			new CreateAliasRequest { Domain = Domain, LocalPart = "abc" }, CancellationToken.None);

		await act.Should().ThrowAsync<EmailRoutingProviderException>();
		(await StoredAliasesAsync()).Should().BeEmpty();
	}

	[Fact]
	public async Task Create_DbFailureAfterProviderCreate_DeletesRuleAtProvider()
	{
		_database.SaveInterceptor.Fail = true;

		var act = () => CreateService().CreateAsync(
			new CreateAliasRequest { Domain = Domain, LocalPart = "abc" }, CancellationToken.None);

		await act.Should().ThrowAsync<DbUpdateException>();
		_provider.Verify(p => p.DeleteRuleAsync(Domain, "rule-1", It.IsAny<CancellationToken>()),
			Times.Once);
		_database.SaveInterceptor.Fail = false;
		(await StoredAliasesAsync()).Should().BeEmpty();
	}

	[Fact]
	public async Task Create_CompensationFailure_StillSurfacesTheDbError()
	{
		_database.SaveInterceptor.Fail = true;
		_provider.Setup(p => p.DeleteRuleAsync(It.IsAny<string>(), It.IsAny<string>(),
				It.IsAny<CancellationToken>()))
			.ThrowsAsync(new EmailRoutingProviderException("Test", "also down"));

		var act = () => CreateService().CreateAsync(
			new CreateAliasRequest { Domain = Domain, LocalPart = "abc" }, CancellationToken.None);

		await act.Should().ThrowAsync<DbUpdateException>();
	}

	[Fact]
	public async Task Create_UserForwardingToSomeoneElse_IsForbidden()
	{
		var act = () => CreateService().CreateAsync(new CreateAliasRequest
		{
			Domain = Domain,
			LocalPart = "abc",
			ForwardTo = "bob@example.test",
		}, CancellationToken.None);

		await act.Should().ThrowAsync<ForbiddenException>();
		_provider.Verify(p => p.CreateRuleAsync(It.IsAny<CreateRoutingRule>(),
			It.IsAny<CancellationToken>()), Times.Never);
	}

	[Fact]
	public async Task Create_AdminMayForwardToAnyVerifiedDestination()
	{
		ActAs(_admin, isAdmin: true);

		var result = await CreateService().CreateAsync(new CreateAliasRequest
		{
			Domain = Domain,
			LocalPart = "abc",
			ForwardTo = "bob@example.test",
		}, CancellationToken.None);

		result.ForwardTo.Should().Be("bob@example.test");
	}

	[Fact]
	public async Task Create_UnverifiedDestination_IsValidationErrorEvenForAdmin()
	{
		ActAs(_admin, isAdmin: true);

		var act = () => CreateService().CreateAsync(new CreateAliasRequest
		{
			Domain = Domain,
			LocalPart = "abc",
			ForwardTo = "pending@example.test",
		}, CancellationToken.None);

		(await act.Should().ThrowAsync<RequestValidationException>())
			.Which.Errors.Should().ContainKey("forwardTo");
	}

	[Fact]
	public async Task Create_AdminCanCreateForAnotherOwner()
	{
		ActAs(_admin, isAdmin: true);

		var result = await CreateService().CreateAsync(new CreateAliasRequest
		{
			Domain = Domain,
			LocalPart = "abc",
			ForwardTo = "bob@example.test",
			OwnerId = _bob.Id,
		}, CancellationToken.None);

		result.OwnerId.Should().Be(_bob.Id);
		result.OwnerEmail.Should().Be("bob@example.test");
	}

	[Fact]
	public async Task Create_UserCannotCreateForAnotherOwner()
	{
		var act = () => CreateService().CreateAsync(
			new CreateAliasRequest { Domain = Domain, LocalPart = "abc", OwnerId = _bob.Id },
			CancellationToken.None);

		await act.Should().ThrowAsync<ForbiddenException>();
	}

	[Fact]
	public async Task Update_PushesNameEnabledAndForwardToButNoteStaysLocal()
	{
		ActAs(_admin, isAdmin: true);
		var alias = await _database.AddAliasAsync(_admin.Id, "abc@example.test", ruleId: "r-1",
			forwardTo: "admin@example.test", label: "Old");

		var result = await CreateService().UpdateAsync(alias.Id, new UpdateAliasRequest
		{
			Label = "New",
			IsEnabled = false,
			ForwardTo = "BOB@example.test",
			Note = "private note",
		}, CancellationToken.None);

		_provider.Verify(p => p.UpdateRuleAsync(Domain, "r-1",
			new UpdateRoutingRule("abc@example.test", "bob@example.test", "New", false),
			It.IsAny<CancellationToken>()), Times.Once);
		result.Label.Should().Be("New");
		result.IsEnabled.Should().BeFalse();
		result.ForwardTo.Should().Be("bob@example.test");
		result.Note.Should().Be("private note");
		result.UpdatedUtc.Should().Be(Now.UtcDateTime);
	}

	[Fact]
	public async Task Update_NoteOnly_DoesNotCallProvider()
	{
		var alias = await _database.AddAliasAsync(_alice.Id, "abc@example.test", label: "L");

		var result = await CreateService().UpdateAsync(alias.Id,
			new UpdateAliasRequest { Note = "just a note" }, CancellationToken.None);

		result.Note.Should().Be("just a note");
		_provider.Verify(p => p.UpdateRuleAsync(It.IsAny<string>(), It.IsAny<string>(),
			It.IsAny<UpdateRoutingRule>(), It.IsAny<CancellationToken>()), Times.Never);
		(await StoredAliasesAsync()).Single().Note.Should().Be("just a note");
	}

	[Fact]
	public async Task Update_ProviderFailure_LeavesLocalRowUnchanged()
	{
		var alias = await _database.AddAliasAsync(_alice.Id, "abc@example.test", label: "L");
		_provider.Setup(p => p.UpdateRuleAsync(It.IsAny<string>(), It.IsAny<string>(),
				It.IsAny<UpdateRoutingRule>(), It.IsAny<CancellationToken>()))
			.ThrowsAsync(new EmailRoutingProviderException("Test", "down"));

		var act = () => CreateService().UpdateAsync(alias.Id,
			new UpdateAliasRequest { IsEnabled = false, Note = "n" }, CancellationToken.None);

		await act.Should().ThrowAsync<EmailRoutingProviderException>();
		var stored = (await StoredAliasesAsync()).Single();
		stored.IsEnabled.Should().BeTrue();
		stored.Note.Should().BeNull();
	}

	[Fact]
	public async Task Update_UserChangingForwardToSomeoneElse_IsForbidden()
	{
		var alias = await _database.AddAliasAsync(_alice.Id, "abc@example.test");

		var act = () => CreateService().UpdateAsync(alias.Id,
			new UpdateAliasRequest { ForwardTo = "bob@example.test" }, CancellationToken.None);

		await act.Should().ThrowAsync<ForbiddenException>();
	}

	[Fact]
	public async Task Delete_CallsProviderThenRemovesRow()
	{
		var alias = await _database.AddAliasAsync(_alice.Id, "abc@example.test", ruleId: "r-7");

		await CreateService().DeleteAsync(alias.Id, CancellationToken.None);

		_provider.Verify(p => p.DeleteRuleAsync(Domain, "r-7", It.IsAny<CancellationToken>()),
			Times.Once);
		(await StoredAliasesAsync()).Should().BeEmpty();
	}

	[Fact]
	public async Task Delete_ProviderFailure_KeepsRow()
	{
		var alias = await _database.AddAliasAsync(_alice.Id, "abc@example.test");
		_provider.Setup(p => p.DeleteRuleAsync(It.IsAny<string>(), It.IsAny<string>(),
				It.IsAny<CancellationToken>()))
			.ThrowsAsync(new EmailRoutingProviderException("Test", "down"));

		var act = () => CreateService().DeleteAsync(alias.Id, CancellationToken.None);

		await act.Should().ThrowAsync<EmailRoutingProviderException>();
		(await StoredAliasesAsync()).Should().ContainSingle();
	}

	[Fact]
	public async Task OtherUsersAlias_IsNotFoundForGetUpdateAndDelete()
	{
		var alias = await _database.AddAliasAsync(_bob.Id, "bobs@example.test");
		var service = CreateService();

		await service.Invoking(s => s.GetAsync(alias.Id, CancellationToken.None))
			.Should().ThrowAsync<NotFoundException>();
		await service.Invoking(s => s.UpdateAsync(alias.Id, new UpdateAliasRequest { Note = "x" },
			CancellationToken.None)).Should().ThrowAsync<NotFoundException>();
		await service.Invoking(s => s.DeleteAsync(alias.Id, CancellationToken.None))
			.Should().ThrowAsync<NotFoundException>();

		_provider.Verify(p => p.DeleteRuleAsync(It.IsAny<string>(), It.IsAny<string>(),
			It.IsAny<CancellationToken>()), Times.Never);
		(await StoredAliasesAsync()).Single().Note.Should().BeNull();
	}

	[Fact]
	public async Task List_UserSeesOwnNewestFirst_AdminSeesAllAndCanFilterByOwner()
	{
		await _database.AddAliasAsync(_alice.Id, "old@example.test",
			createdUtc: new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
		await _database.AddAliasAsync(_alice.Id, "new@example.test",
			createdUtc: new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc));
		await _database.AddAliasAsync(_bob.Id, "bobs@example.test");

		var own = await CreateService().ListAsync(new AliasQuery { OwnerId = _bob.Id },
			CancellationToken.None);
		own.Select(a => a.Address).Should().Equal("new@example.test", "old@example.test");

		ActAs(_admin, isAdmin: true);
		(await CreateService().ListAsync(new AliasQuery(), CancellationToken.None))
			.Should().HaveCount(3);
		(await CreateService().ListAsync(new AliasQuery { OwnerId = _bob.Id },
			CancellationToken.None)).Select(a => a.Address).Should().Equal("bobs@example.test");
	}

	[Fact]
	public async Task List_FiltersBySearchDomainAndEnabled()
	{
		await _database.AddAliasAsync(_alice.Id, "shopping@example.test", label: "Groceries");
		await _database.AddAliasAsync(_alice.Id, "news@example.test", enabled: false);
		await _database.AddAliasAsync(_alice.Id, "misc@other.test");
		var service = CreateService();

		(await service.ListAsync(new AliasQuery { Search = "GROCER" }, CancellationToken.None))
			.Select(a => a.Address).Should().Equal("shopping@example.test");
		(await service.ListAsync(new AliasQuery { Domain = "other.test" }, CancellationToken.None))
			.Select(a => a.Address).Should().Equal("misc@other.test");
		(await service.ListAsync(new AliasQuery { Enabled = false }, CancellationToken.None))
			.Select(a => a.Address).Should().Equal("news@example.test");
	}

	[Fact]
	public async Task Suggest_ReturnsUnusedGeneratedAddress()
	{
		var suggestion = await CreateService().SuggestAsync(null, null, CancellationToken.None);

		suggestion.Address.Should().Be($"{suggestion.LocalPart}@{Domain}");
		AliasAddress.Validate(suggestion.LocalPart).Should().BeNull();
	}
}
