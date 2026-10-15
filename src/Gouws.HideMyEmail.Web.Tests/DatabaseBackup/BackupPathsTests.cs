using FluentAssertions;
using Gouws.HideMyEmail.Web.Infrastructure;
using Gouws.HideMyEmail.Web.Services.DatabaseBackup;
using Gouws.HideMyEmail.Web.Tests.TestSupport;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Gouws.HideMyEmail.Web.Tests.DatabaseBackup;

/// <summary>
/// The other half of the cleanup guard: the pure helper can only refuse what it is shown, so what
/// the directory listing shows it matters just as much. Plain files in a temp folder; no database.
/// </summary>
public sealed class BackupPathsTests : IDisposable
{
	private readonly string _root = Path.Combine(
		Path.GetTempPath(), "hme-backup-paths-" + Guid.NewGuid().ToString("N"));

	public BackupPathsTests() => Directory.CreateDirectory(_root);

	public void Dispose()
	{
		try
		{
			Directory.Delete(_root, recursive: true);
		}
		catch
		{
			// Best effort.
		}
	}

	private BackupPaths Build(string? directory,
		string connectionString = "Data Source=hidemyemail.db") => new(
		new TestOptionsMonitor<BackupOptions>(new BackupOptions { Directory = directory! }),
		Configuration(connectionString), new TestHostEnvironment { ContentRootPath = _root });

	internal static IConfiguration Configuration(string connectionString) =>
		new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
		{
			["ConnectionStrings:" + HostingExtensions.ConnectionStringName] = connectionString,
		}).Build();

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("  ")]
	public void Directory_DefaultsToBackupsUnderTheContentRoot(string? configured)
	{
		Build(configured).Directory.Should().Be(Path.Combine(_root, "backups"));
	}

	[Fact]
	public void Directory_ResolvesARelativePathAgainstTheContentRoot()
	{
		Build("nightly/db").Directory.Should().Be(Path.Combine(_root, "nightly", "db"));
	}

	[Fact]
	public void Directory_HonoursAnAbsoluteConfiguredPath()
	{
		Build("/data/backups").Directory.Should().Be("/data/backups");
	}

	[Fact]
	public void Directory_FollowsAConfigurationChange()
	{
		var monitor = new TestOptionsMonitor<BackupOptions>(new BackupOptions());
		var paths = new BackupPaths(monitor, Configuration("Data Source=hidemyemail.db"),
			new TestHostEnvironment { ContentRootPath = _root });

		monitor.CurrentValue = new BackupOptions { Directory = "/elsewhere" };

		paths.Directory.Should().Be("/elsewhere");
	}

	[Theory]
	[InlineData("Data Source=hidemyemail.db")]
	[InlineData("Data Source=/data/hidemyemail.db")]
	public void Source_IsTheDatabaseTheAppUses(string connectionString)
	{
		var paths = Build(null, connectionString);
		var app = new SqliteConnectionStringBuilder(HostingExtensions.ResolveConnectionString(
			Configuration(connectionString), new TestHostEnvironment { ContentRootPath = _root }));

		new SqliteConnectionStringBuilder(paths.SourceConnectionString).DataSource.Should()
			.Be(app.DataSource);
		paths.SourcePath.Should().Be(Path.GetFullPath(app.DataSource));
		paths.SourceIsInMemory.Should().BeFalse();
	}

	[Fact]
	public void Source_NeverCreatesAMissingDatabase()
	{
		Build(null).SourceConnectionString.Should().Contain("Mode=ReadWrite")
			.And.NotContain("ReadWriteCreate");
	}

	[Theory]
	[InlineData("Data Source=:memory:")]
	[InlineData("Data Source=shared;Mode=Memory;Cache=Shared")]
	[InlineData("Data Source=")]
	public void SourceIsInMemory_IsTrueForANonFileDatabase(string connectionString)
	{
		Build(null, connectionString).SourceIsInMemory.Should().BeTrue();
	}

	[Fact]
	public void SourceExists_IsFalseForAMissingFile()
	{
		Build(null, "Data Source=not-there.db").SourceExists().Should().BeFalse();
	}

	[Fact]
	public void ListBackupFileNames_IsEmptyWhenTheDirectoryDoesNotExist()
	{
		Build(Path.Combine(_root, "not-created-yet")).ListBackupFileNames().Should().BeEmpty();
	}

	[Fact]
	public void ListBackupFileNames_IgnoresNonBackupFilesDirectoriesAndSubdirectories()
	{
		var paths = Build(_root);
		File.WriteAllText(Path.Combine(_root, "hidemyemail-backup-20260901T000000Z.db"), "x");
		File.WriteAllText(Path.Combine(_root, "hidemyemail.db"), "x");
		File.WriteAllText(Path.Combine(_root, BackupFileHelper.TempFileName), "x");
		File.WriteAllText(Path.Combine(_root, "irreplaceable.zip"), "x");
		// A directory whose *name* is a valid backup filename must never be listed: the delete
		// path must not be handed something it would try to File.Delete.
		Directory.CreateDirectory(Path.Combine(_root, "hidemyemail-backup-20260902T000000Z.db"));
		Directory.CreateDirectory(Path.Combine(_root, "nested"));
		File.WriteAllText(Path.Combine(_root, "nested", "hidemyemail-backup-20260903T000000Z.db"),
			"x");

		paths.ListBackupFileNames().Should().Equal("hidemyemail-backup-20260901T000000Z.db");
	}

	[Fact]
	public void DeleteBackup_DeletesABackupFile()
	{
		var name = "hidemyemail-backup-20260901T000000Z.db";
		File.WriteAllText(Path.Combine(_root, name), "x");

		Build(_root).DeleteBackup(name);

		File.Exists(Path.Combine(_root, name)).Should().BeFalse();
	}

	[Theory]
	[InlineData("hidemyemail.db")]
	[InlineData("hidemyemail-backup.tmp")]
	[InlineData("../hidemyemail-backup-20260901T000000Z.db")]
	public void DeleteBackup_RefusesAnythingButABackupName(string name)
	{
		var victim = Path.Combine(_root, "hidemyemail.db");
		File.WriteAllText(victim, "x");

		var delete = () => Build(_root).DeleteBackup(name);

		delete.Should().Throw<ArgumentException>();
		File.Exists(victim).Should().BeTrue();
	}

	internal sealed class TestHostEnvironment : IHostEnvironment
	{
		public string EnvironmentName { get; set; } = "Testing";
		public string ApplicationName { get; set; } = "Gouws.HideMyEmail.Web.Tests";
		public string ContentRootPath { get; set; } = Path.GetTempPath();
		public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
	}
}

/// <summary>The registration in <c>AddHideMyEmail()</c>, read through the test host.</summary>
public sealed class BackupRegistrationTests : IDisposable
{
	private readonly HideMyEmailFactory _factory = new();

	public void Dispose() => _factory.Dispose();

	[Fact]
	public void BackupSection_BindsEverySetting()
	{
		_factory.Settings["Backup:Directory"] = "/somewhere/backups";
		_factory.Settings["Backup:BackupEnabled"] = "false";
		_factory.Settings["Backup:BackupIntervalSeconds"] = "3600";
		_factory.Settings["Backup:BackupRetentionDays"] = "30";

		var options = _factory.Services.GetRequiredService<IOptionsMonitor<BackupOptions>>()
			.CurrentValue;

		options.Should().BeEquivalentTo(new BackupOptions
		{
			Directory = "/somewhere/backups",
			BackupEnabled = false,
			BackupIntervalSeconds = 3600,
			BackupRetentionDays = 30,
		});
	}

	[Fact]
	public void Defaults_AreBackupsDailyAndAWeek()
	{
		new BackupOptions().Should().BeEquivalentTo(new
		{
			Directory = "backups",
			BackupEnabled = true,
			BackupIntervalSeconds = 86400,
			BackupRetentionDays = 7,
		});
	}

	[Fact]
	public void BackupPaths_TargetsTheDatabaseTheAppIsConfiguredFor()
	{
		var paths = _factory.Services.GetRequiredService<BackupPaths>();

		paths.SourcePath.Should().Be(Path.GetFullPath(_factory.DatabasePath));
	}

	[Fact]
	public void Writer_IsTheSqliteOnlineBackup()
	{
		_factory.Services.GetRequiredService<IBackupWriter>().Should()
			.BeOfType<SqliteBackupWriter>();
	}

	/// <summary>The real host runs the service, so the factory must keep it from writing.</summary>
	[Fact]
	public async Task TestHost_RunsTheServiceButWritesNoBackup()
	{
		var directory = _factory.Settings["Backup:Directory"]!;

		var response = await _factory.CreateApiClient().GetAsync("/healthz");
		response.EnsureSuccessStatusCode();
		var service = _factory.Services.GetServices<IHostedService>()
			.OfType<DatabaseBackupService>().Should().ContainSingle().Subject;

		// ExecuteAsync runs off the startup thread, so poll explicitly rather than race it.
		service.Tick();

		Path.IsPathRooted(directory).Should().BeTrue();
		directory.Should().StartWith(Path.GetTempPath());
		Directory.Exists(directory).Should().BeFalse();
	}
}
