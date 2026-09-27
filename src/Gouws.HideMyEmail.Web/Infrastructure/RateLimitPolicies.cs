namespace Gouws.HideMyEmail.Web.Infrastructure;

public static class RateLimitPolicies
{
	/// <summary>Fixed window per client IP, shared by login and change-password.</summary>
	public const string Login = "login";

	public const int LoginPermitsPerMinute = 10;
}
