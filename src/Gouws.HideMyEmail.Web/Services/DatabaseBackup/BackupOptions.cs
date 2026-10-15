namespace Gouws.HideMyEmail.Web.Services.DatabaseBackup;

/// <summary>
/// The <c>Backup</c> section. Read through <c>IOptionsMonitor</c> every tick, so a change applies
/// without a restart. The service clamps the numbers; they are not trusted.
/// </summary>
public sealed class BackupOptions
{
	public const string SectionName = "Backup";
	public const string DefaultDirectory = "backups";

	/// <summary>Relative paths resolve against the content root.</summary>
	public string Directory { get; set; } = DefaultDirectory;

	public bool BackupEnabled { get; set; } = true;

	public int BackupIntervalSeconds { get; set; } = 86400;

	public int BackupRetentionDays { get; set; } = 7;
}
