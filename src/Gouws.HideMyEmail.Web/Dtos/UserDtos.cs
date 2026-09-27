using System.ComponentModel.DataAnnotations;

namespace Gouws.HideMyEmail.Web.Dtos;

public sealed record UserDto(
	string Id,
	string Email,
	string? DisplayName,
	IReadOnlyList<string> Roles,
	bool IsAdmin,
	DateTime CreatedUtc,
	int AliasCount);

public sealed class CreateUserRequest
{
	[Required, EmailAddress, MaxLength(256)]
	public string Email { get; init; } = string.Empty;

	[MaxLength(200)]
	public string? DisplayName { get; init; }

	[Required]
	public string Password { get; init; } = string.Empty;

	public bool IsAdmin { get; init; }
}

/// <summary>Null properties are left unchanged.</summary>
public sealed class UpdateUserRequest
{
	[MaxLength(200)]
	public string? DisplayName { get; init; }

	public bool? IsAdmin { get; init; }

	public string? Password { get; init; }
}
