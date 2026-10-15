namespace Gouws.HideMyEmail.Web.Services.DatabaseBackup;

/// <summary>Writes one consistent backup of a SQLite database.</summary>
public interface IBackupWriter
{
	/// <summary>
	/// Backs up <paramref name="sourceConnectionString"/> to <paramref name="destinationPath"/>,
	/// which only appears once the backup is complete. Returns the absolute path written.
	/// </summary>
	string Backup(string sourceConnectionString, string destinationPath);
}
