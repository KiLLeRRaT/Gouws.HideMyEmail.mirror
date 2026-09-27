using System.Security.Cryptography;
using Gouws.HideMyEmail.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace Gouws.HideMyEmail.Web.Services;

/// <summary>Generates unused random local parts.</summary>
public interface IAliasGenerator
{
	/// <summary>An unreserved <c>word.word.NNN</c> local part not yet used on the domain.</summary>
	/// <exception cref="InvalidOperationException">No free candidate after retries.</exception>
	Task<string> GenerateLocalPartAsync(string domain, CancellationToken ct);
}

public sealed class AliasGenerator : IAliasGenerator
{
	internal const int MaxAttempts = 10;

	private static readonly Lazy<IReadOnlyList<string>> Words = new(LoadWords);

	private readonly HideMyEmailDbContext _db;
	private readonly Func<int, int> _nextInt;

	public AliasGenerator(HideMyEmailDbContext db)
		: this(db, RandomNumberGenerator.GetInt32)
	{
	}

	/// <param name="nextInt">Returns a value in <c>[0, maxExclusive)</c>.</param>
	internal AliasGenerator(HideMyEmailDbContext db, Func<int, int> nextInt)
	{
		_db = db;
		_nextInt = nextInt;
	}

	internal static IReadOnlyList<string> WordList => Words.Value;

	public async Task<string> GenerateLocalPartAsync(string domain, CancellationToken ct)
	{
		var normalizedDomain = domain.Trim().ToLowerInvariant();
		for (var attempt = 0; attempt < MaxAttempts; attempt++)
		{
			var candidate = NextCandidate();
			if (AliasAddress.IsReserved(candidate))
			{
				continue;
			}

			var address = $"{candidate}@{normalizedDomain}";
			if (!await _db.EmailAliases.AnyAsync(a => a.Address == address, ct))
			{
				return candidate;
			}
		}

		throw new InvalidOperationException(
			$"Could not generate an unused alias after {MaxAttempts} attempts.");
	}

	private string NextCandidate()
	{
		var words = WordList;
		var first = words[_nextInt(words.Count)];
		var second = words[_nextInt(words.Count)];
		return $"{first}.{second}.{_nextInt(1000):D3}";
	}

	private static IReadOnlyList<string> LoadWords()
	{
		var assembly = typeof(AliasGenerator).Assembly;
		var name = assembly.GetManifestResourceNames()
			.Single(n => n.EndsWith("wordlist.txt", StringComparison.Ordinal));
		using var stream = assembly.GetManifestResourceStream(name)!;
		using var reader = new StreamReader(stream);
		return reader.ReadToEnd()
			.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
			.Where(w => !w.StartsWith('#'))
			.Select(w => w.ToLowerInvariant())
			.Distinct()
			.ToList();
	}
}
