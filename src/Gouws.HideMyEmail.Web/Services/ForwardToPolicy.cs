namespace Gouws.HideMyEmail.Web.Services;

/// <summary>Which destinations a user may forward to.</summary>
public static class ForwardToPolicy
{
	/// <summary>Admins may use any address; everyone else only their own.</summary>
	public static bool IsPermitted(bool isAdmin, string? loginEmail, string candidate) =>
		isAdmin || IsOwnAddress(loginEmail, candidate);

	/// <summary>
	/// True for the login email itself or a plus address of it (<c>me+tag@host</c> for
	/// <c>me@host</c>), ignoring case. Never the reverse: the tag must be added, not removed.
	/// </summary>
	public static bool IsOwnAddress(string? loginEmail, string candidate)
	{
		if (string.IsNullOrEmpty(loginEmail))
		{
			return false;
		}

		if (string.Equals(candidate, loginEmail, StringComparison.OrdinalIgnoreCase))
		{
			return true;
		}

		var loginAt = loginEmail.LastIndexOf('@');
		var candidateAt = candidate.LastIndexOf('@');
		if (loginAt <= 0 || candidateAt <= 0)
		{
			return false;
		}

		var prefix = $"{loginEmail[..loginAt]}+";
		return candidateAt > prefix.Length
			&& candidate.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
			&& string.Equals(candidate[candidateAt..], loginEmail[loginAt..],
				StringComparison.OrdinalIgnoreCase);
	}
}
