namespace Gouws.HideMyEmail.Web.Entities;

/// <summary>Identity role names.</summary>
public static class AppRoles
{
	public const string Admin = "Admin";
	public const string User = "User";

	public static readonly IReadOnlyList<string> All = [Admin, User];
}
