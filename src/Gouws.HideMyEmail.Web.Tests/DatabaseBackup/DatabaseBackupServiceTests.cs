using FluentAssertions;
using Gouws.HideMyEmail.Web.Services.DatabaseBackup;
using Gouws.HideMyEmail.Web.Tests.TestSupport;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Gouws.HideMyEmail.Web.Tests.DatabaseBackup;

/// <summary>The schedule, prune and failure handling, over a fake directory and writer.</summary>
public sealed class DatabaseBackupServiceTests : IDisposable
{
	private readonly FixedTimeProvider _clock =
		new(new DateTimeOffset(2026, 9, 27, 20, 0, 0, TimeSpan.Zero));
	private readonly TestOptionsMonitor<BackupOptions> _options = new(new BackupOptions());
	private readonly CapturingLoggerProvider _logs = new();
	private readonly LoggerFactory _loggerFactory;
	private readonly FakeBackupPaths _paths;
	private readonly FakeBackupWriter _writer;

	public DatabaseBackupServiceTests()
	{
		_loggerFactory = new LoggerFactory([_logs]);
		_paths = new FakeBackupPaths(_options);
		_writer = new FakeBackupWriter(_paths);
	}

	public void Dispose() => _loggerFactory.Dispose();

	private DateTime Now => _clock.GetUtcNow().UtcDateTime;

	private string BackupAgo(TimeSpan age) => BackupFileHelper.BackupFileName(Now - age);

	private DatabaseBackupService CreateService(FakeBackupPaths? paths = null) => new(
		paths ?? _paths, _writer, _options, _clock,
		_loggerFactory.CreateLogger<DatabaseBackupService>());

	private void Configure(bool enabled = true, int intervalSeconds = 86400,
		int retentionDays = 7) => _options.CurrentValue = new BackupOptions
		{
			BackupEnabled = enabled,
			BackupIntervalSeconds = intervalSeconds,
			BackupRetentionDays = retentionDays,
		};

	[Fact]
	public void Disabled_WritesNothing()
	{
		Configure(enabled: false);

		CreateService().Tick();

		_writer.Destinations.Should().BeEmpty();
	}

	[Fact]
	public void NoBackups_WritesOneNamedForNowFromTheAppsDatabase()
	{
		CreateService().Tick();

		_writer.Sources.Should().Equal(_paths.SourceConnectionString);
		_writer.Destinations.Should().Equal(
			Path.Combine(_paths.Directory, BackupFileHelper.BackupFileName(Now)));
		_logs.Entries.Should().Contain(e => e.Level == LogLevel.Information
			&& e.Message.StartsWith("Wrote database backup"));
	}

	[Fact]
	public void NewestYoungerThanTheInterval_Skips()
	{
		_paths.Files.Add(BackupAgo(TimeSpan.FromHours(23)));

		CreateService().Tick();

		_writer.Destinations.Should().BeEmpty();
	}

	[Fact]
	public void NewestOlderThanTheInterval_WritesAndPrunesOnlyPastRetention()
	{
		var eightDays = BackupAgo(TimeSpan.FromDays(8));
		var sixDays = BackupAgo(TimeSpan.FromDays(6));
		var yesterday = BackupAgo(TimeSpan.FromHours(25));
		_paths.Files.AddRange([eightDays, sixDays, yesterday]);

		CreateService().Tick();

		_writer.Destinations.Should().HaveCount(1);
		_paths.Deleted.Should().Equal(eightDays);
		_paths.Files.Should().BeEquivalentTo(
			[sixDays, yesterday, BackupFileHelper.BackupFileName(Now)]);
	}

	[Theory]
	[InlineData(0)]
	[InlineData(-10)]
	public void ZeroOrNegativeInterval_ClampsToAMinute(int intervalSeconds)
	{
		Configure(intervalSeconds: intervalSeconds);
		_paths.Files.Add(BackupAgo(TimeSpan.FromSeconds(30)));
		var service = CreateService();

		service.Tick();
		_writer.Destinations.Should().BeEmpty("a 30 s old backup is inside the 60 s floor");

		_clock.Now += TimeSpan.FromSeconds(31);
		service.Tick();
		_writer.Destinations.Should().HaveCount(1);
	}

	[Theory]
	[InlineData(0)]
	[InlineData(-5)]
	public void ZeroOrNegativeRetention_ClampsToADay(int retentionDays)
	{
		Configure(intervalSeconds: 60, retentionDays: retentionDays);
		var twelveHours = BackupAgo(TimeSpan.FromHours(12));
		var twoDays = BackupAgo(TimeSpan.FromDays(2));
		_paths.Files.AddRange([twelveHours, twoDays]);

		CreateService().Tick();

		_writer.Destinations.Should().HaveCount(1);
		_paths.Deleted.Should().Equal([twoDays], "retention never drops below one day");
	}

	[Theory]
	[InlineData("Data Source=:memory:")]
	[InlineData("Data Source=shared;Mode=Memory;Cache=Shared")]
	public async Task InMemoryDatabase_LogsOnceAndExits(string connectionString)
	{
		var service = CreateService(new FakeBackupPaths(_options, connectionString));

		await service.StartAsync(CancellationToken.None);
		await service.ExecuteTask!.WaitAsync(TimeSpan.FromSeconds(10));

		_writer.Destinations.Should().BeEmpty();
		_logs.Entries.Where(e => e.Category.EndsWith(nameof(DatabaseBackupService))).Should()
			.ContainSingle().Which.Should().Match<CapturedLog>(e => e.Level == LogLevel.Information
				&& e.Message.Contains("not started") && e.Message.Contains("in-memory"));
	}

	[Fact]
	public void WriterThrows_IsLoggedAndTheNextTickStillRuns()
	{
		_writer.ThrowNext = new IOException("disk full");
		var service = CreateService();

		service.Tick();

		_logs.Entries.Should().Contain(e => e.Level == LogLevel.Error
			&& e.Message.Contains("DatabaseBackupService loop"));
		_paths.Files.Should().BeEmpty();

		service.Tick();

		_writer.Destinations.Should().HaveCount(2);
		_paths.Files.Should().ContainSingle();
	}

	[Fact]
	public void DeleteThrows_IsLoggedAndTheOtherExpiredBackupsStillGo()
	{
		var tenDays = BackupAgo(TimeSpan.FromDays(10));
		var nineDays = BackupAgo(TimeSpan.FromDays(9));
		_paths.Files.AddRange([tenDays, nineDays]);
		_paths.RefuseToDelete = tenDays;

		CreateService().Tick();

		_paths.Deleted.Should().Equal(nineDays);
		_logs.Entries.Should().Contain(e => e.Level == LogLevel.Warning
			&& e.Message.Contains("Could not delete expired backup"));
	}

	[Fact]
	public void MissingSourceFile_WarnsAndSkips()
	{
		_paths.Exists = false;

		CreateService().Tick();

		_writer.Destinations.Should().BeEmpty();
		_logs.Entries.Should().Contain(e => e.Level == LogLevel.Warning
			&& e.Message.Contains("not found"));
	}

	[Fact]
	public void ConfigurationChange_AppliesWithoutARestart()
	{
		Configure(enabled: false);
		var service = CreateService();
		service.Tick();

		Configure(enabled: true);
		service.Tick();

		_writer.Destinations.Should().HaveCount(1);
	}

	[Fact]
	public async Task Loop_TakesTheFirstBackupOnStartAndStopsCleanly()
	{
		var service = CreateService();

		await service.StartAsync(CancellationToken.None);
		await _writer.FirstWrite.Task.WaitAsync(TimeSpan.FromSeconds(10));
		await service.StopAsync(CancellationToken.None);

		_writer.Destinations.Should().HaveCount(1);
		service.ExecuteTask!.IsCompleted.Should().BeTrue();
	}

	private sealed class FakeBackupPaths(IOptionsMonitor<BackupOptions> backup,
		string connectionString = "Data Source=never-opened.db") : BackupPaths(backup,
		BackupPathsTests.Configuration(connectionString),
		new BackupPathsTests.TestHostEnvironment())
	{
		public List<string> Files { get; } = [];

		public List<string> Deleted { get; } = [];

		public bool Exists { get; set; } = true;

		public string? RefuseToDelete { get; set; }

		public override bool SourceExists() => Exists;

		public override IReadOnlyList<string> ListBackupFileNames() => [.. Files];

		public override void DeleteBackup(string fileName)
		{
			if (fileName == RefuseToDelete)
			{
				throw new IOException("locked");
			}

			Files.Remove(fileName);
			Deleted.Add(fileName);
		}
	}

	private sealed class FakeBackupWriter(FakeBackupPaths paths) : IBackupWriter
	{
		public List<string> Sources { get; } = [];

		public List<string> Destinations { get; } = [];

		public Exception? ThrowNext { get; set; }

		public TaskCompletionSource FirstWrite { get; } =
			new(TaskCreationOptions.RunContinuationsAsynchronously);

		public string Backup(string sourceConnectionString, string destinationPath)
		{
			Sources.Add(sourceConnectionString);
			Destinations.Add(destinationPath);
			if (ThrowNext is { } exception)
			{
				ThrowNext = null;
				throw exception;
			}

			paths.Files.Add(Path.GetFileName(destinationPath));
			FirstWrite.TrySetResult();
			return destinationPath;
		}
	}
}
