using FluentAssertions;
using Gouws.HideMyEmail.Web.Services.DatabaseBackup;
using Gouws.HideMyEmail.Web.Tests.TestSupport;
using Microsoft.Data.Sqlite;

namespace Gouws.HideMyEmail.Web.Tests.DatabaseBackup;

/// <summary>The online backup against a real WAL-mode SQLite file in a temp folder.</summary>
public sealed class SqliteBackupWriterTests : IDisposable
{
	private readonly string _root = Path.Combine(
		Path.GetTempPath(), "hme-backup-writer-" + Guid.NewGuid().ToString("N"));

	public SqliteBackupWriterTests() => Directory.CreateDirectory(_root);

	public void Dispose()
	{
		SqliteConnection.ClearAllPools();
		try
		{
			Directory.Delete(_root, recursive: true);
		}
		catch
		{
			// Best effort.
		}
	}

	private BackupPaths Paths(string sourceFile) => new(
		new TestOptionsMonitor<BackupOptions>(new BackupOptions { Directory = "backups" }),
		BackupPathsTests.Configuration($"Data Source={sourceFile}"),
		new BackupPathsTests.TestHostEnvironment { ContentRootPath = _root });

	[Fact]
	public void Backup_CapturesRowsStillInTheWalAndLeavesNoTempFile()
	{
		var paths = Paths("live.db");
		using var live = new SqliteConnection($"Data Source={paths.SourcePath};Pooling=False");
		live.Open();
		Execute(live, "PRAGMA journal_mode=WAL;");
		Execute(live, "PRAGMA wal_autocheckpoint=0;");
		Execute(live, "CREATE TABLE Notes (Text TEXT NOT NULL);");
		Execute(live, "INSERT INTO Notes (Text) VALUES ('committed-in-wal');");
		File.Exists(paths.SourcePath + "-wal").Should().BeTrue("the row must still be in the WAL");

		var destination = Path.Combine(paths.Directory,
			BackupFileHelper.BackupFileName(new DateTime(2026, 9, 17, 0, 0, 0, DateTimeKind.Utc)));
		var written = new SqliteBackupWriter().Backup(paths.SourceConnectionString, destination);

		written.Should().Be(destination);
		using (var copy = new SqliteConnection(
			$"Data Source={written};Mode=ReadOnly;Pooling=False"))
		{
			copy.Open();
			using var select = copy.CreateCommand();
			select.CommandText = "SELECT Text FROM Notes;";
			select.ExecuteScalar().Should().Be("committed-in-wal");
		}

		File.Exists(TempFile(paths)).Should().BeFalse();
	}

	[Fact]
	public void Backup_OfAMissingSource_ThrowsAndCreatesNothing()
	{
		var paths = Paths("missing.db");
		var destination = Path.Combine(paths.Directory,
			BackupFileHelper.BackupFileName(new DateTime(2026, 9, 17, 0, 0, 0, DateTimeKind.Utc)));

		var backup = () => new SqliteBackupWriter().Backup(paths.SourceConnectionString,
			destination);

		backup.Should().Throw<SqliteException>();
		File.Exists(paths.SourcePath).Should().BeFalse("ReadWrite mode never creates the source");
		File.Exists(destination).Should().BeFalse();
		File.Exists(TempFile(paths)).Should().BeFalse();
	}

	private static string TempFile(BackupPaths paths) =>
		Path.Combine(paths.Directory, BackupFileHelper.TempFileName);

	private static void Execute(SqliteConnection connection, string sql)
	{
		using var command = connection.CreateCommand();
		command.CommandText = sql;
		command.ExecuteNonQuery();
	}
}
