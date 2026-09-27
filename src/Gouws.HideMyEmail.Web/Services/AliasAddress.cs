using System.Text.RegularExpressions;

namespace Gouws.HideMyEmail.Web.Services;

/// <summary>Normalisation and validation rules for alias local parts.</summary>
public static partial class AliasAddress
{
	public const int MinLength = 3;
	public const int MaxLength = 64;

	/// <summary>Role and mailbox names only admins may claim.</summary>
	public static readonly IReadOnlySet<string> ReservedLocalParts = new HashSet<string>(
		[
			"admin", "administrator", "webmaster", "hostmaster", "postmaster", "abuse", "security",
			"root", "noreply", "no-reply", "mailer-daemon", "ssl-admin", "info", "support",
			"billing",
		], StringComparer.OrdinalIgnoreCase);

	/// <summary>True when the local part is one of <see cref="ReservedLocalParts"/>.</summary>
	public static bool IsReserved(string localPart) => ReservedLocalParts.Contains(localPart);

	/// <summary>Trimmed, lower-cased local part.</summary>
	public static string Normalize(string localPart) => localPart.Trim().ToLowerInvariant();

	/// <summary>
	/// Null when valid, otherwise why not: <c>[a-z0-9._-]</c>, 3–64 chars, no leading, trailing
	/// or consecutive dots.
	/// </summary>
	public static string? Validate(string localPart)
	{
		if (localPart.Length is < MinLength or > MaxLength)
		{
			return $"Must be {MinLength}-{MaxLength} characters.";
		}

		if (!AllowedChars().IsMatch(localPart))
		{
			return "Only lower-case letters, digits, '.', '_' and '-' are allowed.";
		}

		if (localPart.StartsWith('.') || localPart.EndsWith('.') || localPart.Contains(".."))
		{
			return "Must not start or end with '.' or contain '..'.";
		}

		return null;
	}

	/// <summary>Splits <c>local@domain</c>; false when there is not exactly one '@'.</summary>
	public static bool TrySplit(string address, out string localPart, out string domain)
	{
		var at = address.IndexOf('@');
		if (at <= 0 || at != address.LastIndexOf('@') || at == address.Length - 1)
		{
			localPart = domain = string.Empty;
			return false;
		}

		localPart = address[..at];
		domain = address[(at + 1)..];
		return true;
	}

	[GeneratedRegex("^[a-z0-9._-]+$", RegexOptions.CultureInvariant)]
	private static partial Regex AllowedChars();
}
