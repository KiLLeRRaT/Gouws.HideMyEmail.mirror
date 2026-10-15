using Microsoft.Data.Sqlite;

namespace Gouws.HideMyEmail.Web.Services.DatabaseBackup;

/// <summary>
/// SQLite's online backup API, never <c>File.Copy</c>: under WAL the committed tail lives in the
/// <c>-wal</c> file, so a byte copy can capture a torn page set and lose committed rows.
/// </summary>
public sealed class SqliteBackupWriter : IBackupWriter
{
	public string Backup(string sourceConnectionString, string destinationPath)
	{
		var fullDestination = Path.GetFullPath(destinationPath);
		var directory = Path.GetDirectoryName(fullDestination)
			?? throw new ArgumentException("Destination has no directory.",
				nameof(destinationPath));
		Directory.CreateDirectory(directory);

		var tempPath = Path.Combine(directory, BackupFileHelper.TempFileName);
		// A previous run may have been killed mid-write. The scratch name is fixed, so deleting it
		// here is the whole of the recovery.
		File.Delete(tempPath);

		try
		{
			using (var source = new SqliteConnection(sourceConnectionString))
			using (var destination = new SqliteConnection(
				new SqliteConnectionStringBuilder { DataSource = tempPath }.ToString()))
			{
				source.Open();
				destination.Open();
				source.BackupDatabase(destination);
			}

			// Only now does the file take a name that cleanup and the scheduler recognise.
			File.Move(tempPath, fullDestination, overwrite: true);
			return fullDestination;
		}
		catch
		{
			try
			{
				File.Delete(tempPath);
			}
			catch
			{
				// Best effort; the next run deletes it first.
			}

			throw;
		}
	}
}
