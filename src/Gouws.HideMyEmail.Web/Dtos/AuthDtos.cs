using System.ComponentModel.DataAnnotations;

namespace Gouws.HideMyEmail.Web.Dtos;

public sealed class LoginRequest
{
	[Required]
	public string Email { get; init; } = string.Empty;

	[Required]
	public string Password { get; init; } = string.Empty;
}

public sealed class ChangePasswordRequest
{
	[Required]
	public string CurrentPassword { get; init; } = string.Empty;

	[Required]
	public string NewPassword { get; init; } = string.Empty;
}
