using Microsoft.AspNetCore.Identity;

namespace Gouws.HideMyEmail.Web.Entities;

/// <summary>An Identity user that owns aliases.</summary>
public class AppUser : IdentityUser
{
	public string? DisplayName { get; set; }

	/// <summary>Forward-to for this user's new aliases when none is given.</summary>
	public string? DefaultForwardTo { get; set; }

	public DateTime CreatedUtc { get; set; }

	public ICollection<EmailAlias> Aliases { get; set; } = [];
}
