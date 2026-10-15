using System.Globalization;
using System.Text.RegularExpressions;

namespace Gouws.HideMyEmail.Web.Services.DatabaseBackup;

/// <summary>
/// The single home of the backup filename contract and of every decision made from it: which files
/// in a backup directory are backups at all, how old each one is, and which may be deleted. Pure
/// (no I/O, no clock), so the delete decision can be unit-tested exhaustively.
/// </summary>
public static partial class BackupFileHelper
{
	/// <summary>Fixed prefix every backup file carries.</summary>
	public const string Prefix = "hidemyemail-backup-";

	/// <summary>Fixed extension every backup file carries.</summary>
	public const string Extension = ".db";

	/// <summary>
	/// The one scratch name a backup is written to before being moved into place, so a partial
	/// write never looks like a completed backup. It never matches the backup pattern, so cleanup
	/// never sees it, and every run overwrites it.
	/// </summary>
	public const string TempFileName = "hidemyemail-backup.tmp";

	/// <summary>Always UTC.</summary>
	private const string TimestampFormat = "yyyyMMdd'T'HHmmss'Z'";

	/// <summary>Smallest interval the service honours, however the setting is mangled.</summary>
	public const int MinIntervalSeconds = 60;

	/// <summary>Smallest retention honoured; zero never means "delete everything".</summary>
	public const int MinRetentionDays = 1;

	// Anchored and exact: hidemyemail-backup-20260917T101530Z.db and nothing else.
	[GeneratedRegex(@"^hidemyemail-backup-(\d{8}T\d{6}Z)\.db$", RegexOptions.CultureInvariant)]
	private static partial Regex BackupNamePattern();

	/// <summary>Builds the backup filename for a point in time. The argument must be UTC.</summary>
	public static string BackupFileName(DateTime timestampUtc) =>
		Prefix + timestampUtc.ToString(TimestampFormat, CultureInfo.InvariantCulture) + Extension;

	/// <summary>
	/// Reads the UTC timestamp out of a bare backup filename (not a path); false for anything that
	/// is not exactly a backup filename.
	/// </summary>
	public static bool TryParseTimestamp(string fileName, out DateTime timestampUtc)
	{
		timestampUtc = default;
		if (string.IsNullOrEmpty(fileName))
		{
			return false;
		}

		var match = BackupNamePattern().Match(fileName);
		if (!match.Success)
		{
			return false;
		}

		if (!DateTime.TryParseExact(match.Groups[1].Value, TimestampFormat,
			CultureInfo.InvariantCulture,
			DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var parsed))
		{
			return false;
		}

		timestampUtc = DateTime.SpecifyKind(parsed, DateTimeKind.Utc);
		return true;
	}

	/// <summary>Timestamp of the newest backup among the names, or null if none.</summary>
	public static DateTime? NewestBackupTimestamp(IEnumerable<string> fileNames)
	{
		DateTime? newest = null;
		foreach (var name in fileNames)
		{
			if (TryParseTimestamp(name, out var ts) && (newest is null || ts > newest))
			{
				newest = ts;
			}
		}

		return newest;
	}

	/// <summary>
	/// Only names matching the backup pattern exactly whose <em>filename</em> timestamp is strictly
	/// older than <paramref name="cutoffUtc"/>. Never the mtime, which an rsync or a restore
	/// rewrites. Anything unrecognised is left alone however old it looks.
	/// </summary>
	public static IReadOnlyList<string> SelectForDeletion(IEnumerable<string> fileNames,
		DateTime cutoffUtc)
	{
		var doomed = new List<string>();
		foreach (var name in fileNames)
		{
			if (!TryParseTimestamp(name, out var ts))
			{
				continue;
			}

			if (ts < cutoffUtc)
			{
				doomed.Add(name);
			}
		}

		return doomed;
	}

	/// <summary>A zero or negative interval can never produce a tight loop.</summary>
	public static int ClampIntervalSeconds(int seconds) => Math.Max(MinIntervalSeconds, seconds);

	/// <summary>A zero or negative retention can never mean "delete everything".</summary>
	public static int ClampRetentionDays(int days) => Math.Max(MinRetentionDays, days);
}
