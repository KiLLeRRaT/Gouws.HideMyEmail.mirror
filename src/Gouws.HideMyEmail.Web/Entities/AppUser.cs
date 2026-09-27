using Microsoft.AspNetCore.Identity;

namespace Gouws.HideMyEmail.Web.Entities;

/// <summary>An Identity user that owns aliases.</summary>
public class AppUser : IdentityUser
{
	public string? DisplayName { get; set; }

	public DateTime CreatedUtc { get; set; }

	public ICollection<EmailAlias> Aliases { get; set; } = [];
}
