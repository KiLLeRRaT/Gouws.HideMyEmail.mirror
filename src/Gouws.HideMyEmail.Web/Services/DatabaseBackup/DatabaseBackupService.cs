using Microsoft.Extensions.Options;

namespace Gouws.HideMyEmail.Web.Services.DatabaseBackup;

/// <summary>
/// Takes scheduled SQLite backups and prunes old ones. Its own <see cref="BackgroundService"/>, so
/// a failing backup is logged and retried next poll, and never breaks anything else.
/// </summary>
internal sealed class DatabaseBackupService(BackupPaths paths, IBackupWriter writer,
	IOptionsMonitor<BackupOptions> backup, TimeProvider clock,
	ILogger<DatabaseBackupService> logger) : BackgroundService
{
	public static readonly TimeSpan PollInterval = TimeSpan.FromMinutes(1);

	protected override async Task ExecuteAsync(CancellationToken stoppingToken)
	{
		if (paths.SourceIsInMemory)
		{
			logger.LogInformation("DatabaseBackupService not started: the SQLite database is "
				+ "in-memory, so there is no file to back up.");
			return;
		}

		logger.LogInformation("DatabaseBackupService started; backups in {Directory}",
			paths.Directory);

		while (!stoppingToken.IsCancellationRequested)
		{
			Tick();
			await Task.Delay(PollInterval, clock, stoppingToken);
		}
	}

	/// <summary>One poll. Never throws, so a failed backup cannot end the loop.</summary>
	internal void Tick()
	{
		try
		{
			RunOnce();
		}
		catch (Exception ex)
		{
			logger.LogError(ex, "Error in DatabaseBackupService loop");
		}
	}

	private void RunOnce()
	{
		var settings = backup.CurrentValue;
		if (!settings.BackupEnabled)
		{
			return;
		}

		// Clamped here: a bad config value reaches this service directly, and an interval of zero
		// would be a hot loop.
		var interval = TimeSpan.FromSeconds(
			BackupFileHelper.ClampIntervalSeconds(settings.BackupIntervalSeconds));
		var retentionDays = BackupFileHelper.ClampRetentionDays(settings.BackupRetentionDays);

		var now = clock.GetUtcNow().UtcDateTime;

		// "When was the last backup" comes from the newest file on disk: it survives restarts and
		// cannot disagree with reality.
		var newest = BackupFileHelper.NewestBackupTimestamp(paths.ListBackupFileNames());
		if (newest is not null && now - newest.Value < interval)
		{
			return;
		}

		if (!paths.SourceExists())
		{
			logger.LogWarning("Database backup skipped: SQLite database {Path} not found.",
				paths.SourcePath);
			return;
		}

		var destination = Path.Combine(paths.Directory, BackupFileHelper.BackupFileName(now));
		writer.Backup(paths.SourceConnectionString, destination);
		logger.LogInformation("Wrote database backup {Path}", destination);

		Prune(now.AddDays(-retentionDays));
	}

	// The selection is made by the pure helper from filenames alone; nothing here may widen it.
	private void Prune(DateTime cutoffUtc)
	{
		var doomed = BackupFileHelper.SelectForDeletion(paths.ListBackupFileNames(), cutoffUtc);
		foreach (var name in doomed)
		{
			var path = Path.Combine(paths.Directory, name);
			try
			{
				paths.DeleteBackup(name);
				logger.LogInformation("Deleted expired backup {Path}", path);
			}
			catch (Exception ex)
			{
				logger.LogWarning(ex, "Could not delete expired backup {Path}", path);
			}
		}
	}
}
