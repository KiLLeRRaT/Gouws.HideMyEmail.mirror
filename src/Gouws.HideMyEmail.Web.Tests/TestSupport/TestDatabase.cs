using Gouws.HideMyEmail.Web.Data;
using Gouws.HideMyEmail.Web.Entities;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Gouws.HideMyEmail.Web.Tests.TestSupport;

/// <summary>A migrated in-memory SQLite database that lives as long as this object.</summary>
public sealed class TestDatabase : IDisposable
{
	private readonly SqliteConnection _connection = new("Data Source=:memory:");

	public TestDatabase()
	{
		_connection.Open();
		using var db = CreateContext();
		db.Database.Migrate();
	}

	public FailingSaveInterceptor SaveInterceptor { get; } = new();

	public HideMyEmailDbContext CreateContext() => new(
		new DbContextOptionsBuilder<HideMyEmailDbContext>()
			.UseSqlite(_connection)
			.AddInterceptors(SaveInterceptor)
			.Options);

	public async Task<AppUser> AddUserAsync(string email)
	{
		await using var db = CreateContext();
		var user = new AppUser
		{
			UserName = email,
			NormalizedUserName = email.ToUpperInvariant(),
			Email = email,
			NormalizedEmail = email.ToUpperInvariant(),
			CreatedUtc = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
		};
		db.Users.Add(user);
		await db.SaveChangesAsync();
		return user;
	}

	public async Task<EmailAlias> AddAliasAsync(string ownerId, string address,
		string provider = "Test", string? ruleId = null, DateTime? createdUtc = null,
		string forwardTo = "alice@example.test", string? label = null, bool enabled = true)
	{
		await using var db = CreateContext();
		var at = address.IndexOf('@');
		var created = createdUtc ?? new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
		var alias = new EmailAlias
		{
			OwnerId = ownerId,
			Address = address,
			LocalPart = address[..at],
			Domain = address[(at + 1)..],
			ForwardTo = forwardTo,
			Label = label,
			IsEnabled = enabled,
			Provider = provider,
			ProviderRuleId = ruleId ?? Guid.NewGuid().ToString("N"),
			CreatedUtc = created,
			UpdatedUtc = created,
		};
		db.EmailAliases.Add(alias);
		await db.SaveChangesAsync();
		return alias;
	}

	public void Dispose() => _connection.Dispose();
}

/// <summary>Makes <c>SaveChanges</c> throw on demand, simulating a local DB failure.</summary>
public sealed class FailingSaveInterceptor : SaveChangesInterceptor
{
	public bool Fail { get; set; }

	public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
		DbContextEventData eventData, InterceptionResult<int> result,
		CancellationToken cancellationToken = default) => Fail
			? throw new DbUpdateException("Simulated database failure.")
			: base.SavingChangesAsync(eventData, result, cancellationToken);
}
