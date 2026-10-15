using FluentAssertions;
using Gouws.HideMyEmail.Web.Services.DatabaseBackup;

namespace Gouws.HideMyEmail.Web.Tests.DatabaseBackup;

/// <summary>
/// The delete decision is the most dangerous code in the backup feature, so it is tested from
/// filenames alone: no filesystem, no clock.
/// </summary>
public sealed class BackupFileHelperTests
{
	private static DateTime Utc(int y, int mo, int d, int h = 0, int mi = 0, int s = 0) =>
		new(y, mo, d, h, mi, s, DateTimeKind.Utc);

	[Fact]
	public void BackupFileName_UsesStrictUtcPattern()
	{
		BackupFileHelper.BackupFileName(Utc(2026, 9, 17, 10, 15, 30)).Should()
			.Be("hidemyemail-backup-20260917T101530Z.db");
	}

	[Fact]
	public void BackupFileName_RoundTripsThroughTryParseTimestamp()
	{
		var when = Utc(2026, 1, 2, 3, 4, 5);

		BackupFileHelper.TryParseTimestamp(BackupFileHelper.BackupFileName(when), out var parsed)
			.Should().BeTrue();
		parsed.Should().Be(when);
		parsed.Kind.Should().Be(DateTimeKind.Utc);
	}

	[Theory]
	[InlineData("hidemyemail.db")]                                // the live database itself
	[InlineData("hidemyemail.db-wal")]
	[InlineData("hidemyemail-backup.tmp")]                        // an in-flight backup
	[InlineData("hidemyemail-backup-20260917T101530Z.db.bak")]    // trailing extra extension
	[InlineData("x-hidemyemail-backup-20260917T101530Z.db")]      // leading noise
	[InlineData("hidemyemail-backup-20260917T101530Z.sqlite")]    // wrong extension
	[InlineData("hidemyemail-backup-20260917.db")]                // date only
	[InlineData("hidemyemail-backup-20260917T101530.db")]         // missing the Z
	[InlineData("HIDEMYEMAIL-BACKUP-20260917T101530Z.DB")]        // wrong case
	[InlineData("hidemyemail-backup-20261317T101530Z.db")]        // month 13: not a date
	[InlineData("inventory-backup-20260917T101530Z.db")]          // another app's backup
	[InlineData("family-photos.zip")]
	[InlineData("")]
	public void TryParseTimestamp_RejectsAnythingButTheExactPattern(string fileName)
	{
		BackupFileHelper.TryParseTimestamp(fileName, out _).Should().BeFalse();
	}

	[Fact]
	public void SelectForDeletion_SelectsABackupOlderThanTheCutoff()
	{
		var files = new[] { "hidemyemail-backup-20260901T000000Z.db" };

		BackupFileHelper.SelectForDeletion(files, Utc(2026, 9, 10)).Should()
			.Equal("hidemyemail-backup-20260901T000000Z.db");
	}

	[Fact]
	public void SelectForDeletion_LeavesABackupNewerThanTheCutoff()
	{
		var files = new[] { "hidemyemail-backup-20260917T000000Z.db" };

		BackupFileHelper.SelectForDeletion(files, Utc(2026, 9, 10)).Should().BeEmpty();
	}

	[Fact]
	public void SelectForDeletion_LeavesABackupExactlyAtTheCutoff()
	{
		var files = new[] { "hidemyemail-backup-20260910T000000Z.db" };

		BackupFileHelper.SelectForDeletion(files, Utc(2026, 9, 10)).Should().BeEmpty();
	}

	/// <summary>
	/// The guard that matters. If the path is ever misconfigured to point at something real, no
	/// amount of age may make a non-backup file a candidate.
	/// </summary>
	[Theory]
	[InlineData("hidemyemail.db")]
	[InlineData("wedding-photos.zip")]
	[InlineData("passwords.kdbx")]
	[InlineData("hidemyemail-backup.tmp")]
	[InlineData("hidemyemail-backup-20200101T000000Z.db.bak")]
	[InlineData("backup-20200101T000000Z.db")]
	public void SelectForDeletion_NeverSelectsANonMatchingFileHoweverOld(string fileName)
	{
		// A cutoff far in the future: everything recognisable would be deleted.
		BackupFileHelper.SelectForDeletion([fileName], Utc(2099, 1, 1)).Should().BeEmpty();
	}

	[Fact]
	public void SelectForDeletion_KeepsNonBackupsWhileDeletingExpiredBackups()
	{
		string[] files =
		[
			"hidemyemail.db",
			"hidemyemail.db-wal",
			"hidemyemail-backup.tmp",
			"notes.txt",
			"hidemyemail-backup-20260901T000000Z.db",
			"hidemyemail-backup-20260916T000000Z.db",
		];

		BackupFileHelper.SelectForDeletion(files, Utc(2026, 9, 10)).Should()
			.Equal("hidemyemail-backup-20260901T000000Z.db");
	}

	[Fact]
	public void SelectForDeletion_HandlesAnEmptyDirectory()
	{
		BackupFileHelper.SelectForDeletion([], Utc(2026, 9, 10)).Should().BeEmpty();
	}

	[Fact]
	public void NewestBackupTimestamp_IgnoresNonBackupFiles()
	{
		string[] files =
		[
			"hidemyemail-backup-20260901T000000Z.db",
			"hidemyemail-backup-20260916T123000Z.db",
			"hidemyemail-backup-20991231T235959Z.db.bak",
		];

		BackupFileHelper.NewestBackupTimestamp(files).Should().Be(Utc(2026, 9, 16, 12, 30, 0));
	}

	[Fact]
	public void NewestBackupTimestamp_IsNullWhenThereAreNoBackups()
	{
		BackupFileHelper.NewestBackupTimestamp(["hidemyemail.db", "readme.md"]).Should().BeNull();
	}

	[Theory]
	[InlineData(0, 60)]
	[InlineData(-1, 60)]
	[InlineData(-86400, 60)]
	[InlineData(59, 60)]
	[InlineData(60, 60)]
	[InlineData(86400, 86400)]
	public void ClampIntervalSeconds_NeverAllowsATightLoop(int stored, int expected)
	{
		BackupFileHelper.ClampIntervalSeconds(stored).Should().Be(expected);
	}

	[Theory]
	[InlineData(0, 1)]
	[InlineData(-1, 1)]
	[InlineData(-3650, 1)]
	[InlineData(1, 1)]
	[InlineData(7, 7)]
	public void ClampRetentionDays_NeverMeansDeleteEverything(int stored, int expected)
	{
		BackupFileHelper.ClampRetentionDays(stored).Should().Be(expected);
	}

	/// <summary>A clamped retention of zero must not select the backup just taken.</summary>
	[Fact]
	public void ClampedRetention_StillSparesTodaysBackup()
	{
		var now = Utc(2026, 9, 17, 2, 0, 0);
		var justTaken = BackupFileHelper.BackupFileName(now);
		var cutoff = now.AddDays(-BackupFileHelper.ClampRetentionDays(0));

		BackupFileHelper.SelectForDeletion([justTaken], cutoff).Should().BeEmpty();
	}
}
