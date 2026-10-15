using Gouws.HideMyEmail.Web.Infrastructure;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Options;

namespace Gouws.HideMyEmail.Web.Services.DatabaseBackup;

/// <summary>
/// Where backups are written (<c>Backup:Directory</c>) and which database they are taken from: the
/// exact SQLite file the app runs on. The file-system members are virtual so tests can fake them.
/// </summary>
public class BackupPaths(IOptionsMonitor<BackupOptions> backup, IConfiguration configuration,
	IHostEnvironment environment)
{
	/// <summary>Absolute backup directory, re-read from configuration on every access.</summary>
	public string Directory => ResolveDirectory(backup.CurrentValue.Directory,
		environment.ContentRootPath);

	/// <summary>True when the app's database is not a file, so there is nothing to copy.</summary>
	public bool SourceIsInMemory
	{
		get
		{
			var builder = AppConnection();
			return builder.Mode == SqliteOpenMode.Memory
				|| string.IsNullOrEmpty(builder.DataSource)
				|| builder.DataSource == ":memory:";
		}
	}

	/// <summary>Absolute path of the SQLite file the app runs on.</summary>
	public string SourcePath => Path.GetFullPath(AppConnection().DataSource);

	/// <summary>The app's connection string, forced ReadWrite: never creates a file.</summary>
	public string SourceConnectionString
	{
		get
		{
			var builder = AppConnection();
			builder.Mode = SqliteOpenMode.ReadWrite;
			return builder.ToString();
		}
	}

	public virtual bool SourceExists() => File.Exists(SourcePath);

	/// <summary>
	/// Bare filenames of the completed backups in <see cref="Directory"/>: top level and files
	/// only, so a directory or symlinked directory is never a candidate. Empty if it does not
	/// exist yet.
	/// </summary>
	public virtual IReadOnlyList<string> ListBackupFileNames()
	{
		var directory = Directory;
		if (!System.IO.Directory.Exists(directory))
		{
			return [];
		}

		var names = new List<string>();
		foreach (var path in System.IO.Directory.EnumerateFiles(directory, "*",
			SearchOption.TopDirectoryOnly))
		{
			var name = Path.GetFileName(path);
			if (BackupFileHelper.TryParseTimestamp(name, out _))
			{
				names.Add(name);
			}
		}

		return names;
	}

	/// <summary>Deletes one completed backup by bare filename; refuses any other name.</summary>
	/// <exception cref="ArgumentException">Not exactly a backup filename.</exception>
	public virtual void DeleteBackup(string fileName)
	{
		if (!BackupFileHelper.TryParseTimestamp(fileName, out _))
		{
			throw new ArgumentException($"'{fileName}' is not a backup filename.",
				nameof(fileName));
		}

		File.Delete(Path.Combine(Directory, fileName));
	}

	/// <summary>Blank means the default; relative paths resolve against the content root.</summary>
	public static string ResolveDirectory(string? configured, string contentRoot)
	{
		if (string.IsNullOrWhiteSpace(configured))
		{
			configured = BackupOptions.DefaultDirectory;
		}

		return Path.IsPathRooted(configured)
			? Path.GetFullPath(configured)
			: Path.GetFullPath(Path.Combine(contentRoot, configured));
	}

	private SqliteConnectionStringBuilder AppConnection() => new(
		HostingExtensions.ResolveConnectionString(configuration, environment));
}
