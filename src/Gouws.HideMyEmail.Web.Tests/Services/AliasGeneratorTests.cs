using FluentAssertions;
using Gouws.HideMyEmail.Web.Services;
using Gouws.HideMyEmail.Web.Tests.TestSupport;

namespace Gouws.HideMyEmail.Web.Tests.Services;

public sealed class AliasGeneratorTests : IDisposable
{
	private readonly TestDatabase _database = new();

	public void Dispose() => _database.Dispose();

	[Fact]
	public void WordList_HasAboutTwoHundredPlainLowerCaseWords()
	{
		AliasGenerator.WordList.Count.Should().BeGreaterThanOrEqualTo(200);
		AliasGenerator.WordList.Should().OnlyContain(w => w.All(c => c >= 'a' && c <= 'z'));
		AliasGenerator.WordList.Should().OnlyHaveUniqueItems();
	}

	[Fact]
	public async Task Generate_ProducesValidWordWordNumberLocalParts()
	{
		await using var db = _database.CreateContext();
		var generator = new AliasGenerator(db);

		for (var i = 0; i < 200; i++)
		{
			var local = await generator.GenerateLocalPartAsync("example.test",
				CancellationToken.None);

			local.Should().MatchRegex(@"^[a-z]+\.[a-z]+\.\d{3}$");
			local.Length.Should().BeInRange(AliasAddress.MinLength, AliasAddress.MaxLength);
			AliasAddress.Validate(local).Should().BeNull();
			AliasAddress.IsReserved(local).Should().BeFalse();
		}
	}

	[Fact]
	public async Task Generate_RetriesWhenCandidateAlreadyExists()
	{
		var owner = await _database.AddUserAsync("owner@example.test");
		var words = AliasGenerator.WordList;
		await _database.AddAliasAsync(owner.Id, $"{words[0]}.{words[0]}.000@example.test");
		var values = new Queue<int>([0, 0, 0, 1, 2, 7]);
		await using var db = _database.CreateContext();
		var generator = new AliasGenerator(db, _ => values.Dequeue());

		var local = await generator.GenerateLocalPartAsync("Example.Test", CancellationToken.None);

		local.Should().Be($"{words[1]}.{words[2]}.007");
		values.Should().BeEmpty();
	}

	[Fact]
	public async Task Generate_GivesUpAfterMaxAttempts()
	{
		var owner = await _database.AddUserAsync("owner@example.test");
		var word = AliasGenerator.WordList[0];
		await _database.AddAliasAsync(owner.Id, $"{word}.{word}.000@example.test");
		var calls = 0;
		await using var db = _database.CreateContext();
		var generator = new AliasGenerator(db, _ => { calls++; return 0; });

		var act = () => generator.GenerateLocalPartAsync("example.test", CancellationToken.None);

		await act.Should().ThrowAsync<InvalidOperationException>();
		calls.Should().Be(AliasGenerator.MaxAttempts * 3);
	}
}

public class AliasAddressTests
{
	[Theory]
	[InlineData("abc")]
	[InlineData("a.b-c_d")]
	[InlineData("otter.maple.042")]
	[InlineData("0123456789012345678901234567890123456789012345678901234567890123")]
	public void Validate_AcceptsAllowedLocalParts(string local) =>
		AliasAddress.Validate(local).Should().BeNull();

	[Theory]
	[InlineData("ab")]
	[InlineData("ABC")]
	[InlineData("a b")]
	[InlineData("a+b")]
	[InlineData(".abc")]
	[InlineData("abc.")]
	[InlineData("a..b")]
	[InlineData("ünï")]
	[InlineData("01234567890123456789012345678901234567890123456789012345678901234")]
	public void Validate_RejectsDisallowedLocalParts(string local) =>
		AliasAddress.Validate(local).Should().NotBeNull();

	[Theory]
	[InlineData("admin", true)]
	[InlineData("Mailer-Daemon", true)]
	[InlineData("no-reply", true)]
	[InlineData("ssl-admin", true)]
	[InlineData("admin.otter.042", false)]
	[InlineData("admins", false)]
	public void IsReserved_MatchesWholeLocalPartsCaseInsensitively(string local, bool reserved) =>
		AliasAddress.IsReserved(local).Should().Be(reserved);

	[Fact]
	public void ReservedLocalParts_CanNeverMatchTheGeneratedWordWordNumberShape() =>
		AliasAddress.ReservedLocalParts.Should().HaveCount(15)
			.And.NotContain(r => System.Text.RegularExpressions.Regex.IsMatch(r,
				@"^[a-z]+\.[a-z]+\.\d{3}$"));

	[Fact]
	public void Normalize_TrimsAndLowerCases() =>
		AliasAddress.Normalize("  Mixed.Case ").Should().Be("mixed.case");
}
