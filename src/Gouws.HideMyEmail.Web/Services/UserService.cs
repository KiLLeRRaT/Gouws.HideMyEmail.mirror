using Gouws.HideMyEmail.Web.Data;
using Gouws.HideMyEmail.Web.Dtos;
using Gouws.HideMyEmail.Web.EmailRouting;
using Gouws.HideMyEmail.Web.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Gouws.HideMyEmail.Web.Services;

/// <summary>User administration and self-service on top of Identity.</summary>
public interface IUserService
{
	Task<UserDto> GetCurrentAsync(CancellationToken ct);

	Task<IReadOnlyList<UserDto>> ListAsync(CancellationToken ct);

	/// <exception cref="ConflictException">The email is already registered.</exception>
	Task<UserDto> CreateAsync(CreateUserRequest request, CancellationToken ct);

	/// <exception cref="ConflictException">Would demote the last admin.</exception>
	/// <exception cref="RequestValidationException">Default forward-to not usable.</exception>
	Task<UserDto> UpdateAsync(string id, UpdateUserRequest request, CancellationToken ct);

	/// <summary>Destinations that user may forward to, across all enabled providers.</summary>
	Task<IReadOnlyList<DestinationDto>> GetDestinationsAsync(string id, CancellationToken ct);

	/// <exception cref="ConflictException">Self, last admin, or still owns aliases.</exception>
	Task DeleteAsync(string id, CancellationToken ct);

	/// <summary>A wrong current password counts towards lockout; locked out gets 400.</summary>
	Task ChangePasswordAsync(ChangePasswordRequest request, CancellationToken ct);
}

public sealed class UserService(
	HideMyEmailDbContext db,
	UserManager<AppUser> userManager,
	IEmailRoutingProviderRegistry registry,
	ICurrentUser currentUser,
	TimeProvider timeProvider) : IUserService
{
	public async Task<UserDto> GetCurrentAsync(CancellationToken ct) =>
		await ToDtoAsync(await FindAsync(currentUser.Id), ct);

	public async Task<IReadOnlyList<UserDto>> ListAsync(CancellationToken ct)
	{
		var users = await db.Users.OrderBy(u => u.Email).ToListAsync(ct);
		var roles = await RolesByUserAsync(null, ct);
		var counts = await AliasCountsAsync(null, ct);
		return users.Select(u => ToDto(u, roles, counts)).ToList();
	}

	public async Task<UserDto> CreateAsync(CreateUserRequest request, CancellationToken ct)
	{
		var email = request.Email.Trim();
		if (await userManager.FindByEmailAsync(email) is not null)
		{
			throw new ConflictException($"A user with email '{email}' already exists.");
		}

		var user = new AppUser
		{
			UserName = email,
			Email = email,
			EmailConfirmed = true,
			DisplayName = EmptyToNull(request.DisplayName),
			CreatedUtc = timeProvider.GetUtcNow().UtcDateTime,
		};

		Check(await userManager.CreateAsync(user, request.Password));
		var role = request.IsAdmin ? AppRoles.Admin : AppRoles.User;
		Check(await userManager.AddToRoleAsync(user, role));
		return await ToDtoAsync(user, ct);
	}

	public async Task<UserDto> UpdateAsync(string id, UpdateUserRequest request,
		CancellationToken ct)
	{
		var user = await FindAsync(id);
		var isAdmin = await userManager.IsInRoleAsync(user, AppRoles.Admin);
		var demote = isAdmin && request.IsAdmin == false;
		var promote = !isAdmin && request.IsAdmin == true;

		// Guard before any mutation so a 409 or 400 leaves the user untouched.
		if (demote)
		{
			await EnsureNotLastAdminAsync("demote");
		}

		var defaultForwardTo = await ResolveDefaultForwardToAsync(user, request.DefaultForwardTo,
			willBeAdmin: promote || (isAdmin && !demote), demote, ct);

		if (!string.IsNullOrEmpty(request.Password))
		{
			var token = await userManager.GeneratePasswordResetTokenAsync(user);
			Check(await userManager.ResetPasswordAsync(user, token, request.Password));
			Check(await userManager.SetLockoutEndDateAsync(user, null));
			Check(await userManager.ResetAccessFailedCountAsync(user));
		}

		// Set before the role change so a demotion saves both together.
		var defaultChanged = user.DefaultForwardTo != defaultForwardTo;
		user.DefaultForwardTo = defaultForwardTo;

		if (demote || promote)
		{
			var (from, to) = demote
				? (AppRoles.Admin, AppRoles.User)
				: (AppRoles.User, AppRoles.Admin);
			if (await userManager.IsInRoleAsync(user, from))
			{
				Check(await userManager.RemoveFromRoleAsync(user, from));
			}

			Check(await userManager.AddToRoleAsync(user, to));
			Check(await userManager.UpdateSecurityStampAsync(user));
		}

		if (request.DisplayName is not null)
		{
			user.DisplayName = EmptyToNull(request.DisplayName);
		}

		if (request.DisplayName is not null || defaultChanged)
		{
			Check(await userManager.UpdateAsync(user));
		}

		return await ToDtoAsync(user, ct);
	}

	public async Task<IReadOnlyList<DestinationDto>> GetDestinationsAsync(string id,
		CancellationToken ct)
	{
		var user = await FindAsync(id);
		var isAdmin = await userManager.IsInRoleAsync(user, AppRoles.Admin);
		return (await registry.GetAllDestinationsAsync(ct))
			.Where(d => ForwardToPolicy.IsPermitted(isAdmin, user.Email, d.Email))
			.Select(d => new DestinationDto(d.Email, d.Verified))
			.ToList();
	}

	public async Task DeleteAsync(string id, CancellationToken ct)
	{
		var user = await FindAsync(id);
		if (user.Id == currentUser.Id)
		{
			throw new ConflictException("You cannot delete your own account.");
		}

		var aliasCount = await db.EmailAliases.CountAsync(a => a.OwnerId == user.Id, ct);
		if (aliasCount > 0)
		{
			throw new ConflictException(
				$"User owns {aliasCount} alias(es); reassign or delete them first.");
		}

		if (await userManager.IsInRoleAsync(user, AppRoles.Admin))
		{
			await EnsureNotLastAdminAsync("delete");
		}

		Check(await userManager.DeleteAsync(user));
	}

	public async Task ChangePasswordAsync(ChangePasswordRequest request, CancellationToken ct)
	{
		var user = await FindAsync(currentUser.Id);
		if (await userManager.IsLockedOutAsync(user))
		{
			throw new RequestValidationException("currentPassword",
				"Too many failed attempts. Try again later.");
		}

		var result = await userManager.ChangePasswordAsync(user, request.CurrentPassword,
			request.NewPassword);
		if (result.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.PasswordMismatch)))
		{
			Check(await userManager.AccessFailedAsync(user));
		}
		else if (result.Succeeded)
		{
			Check(await userManager.ResetAccessFailedCountAsync(user));
		}

		Check(result, passwordField: "newPassword");
	}

	private async Task<AppUser> FindAsync(string id) =>
		await userManager.FindByIdAsync(id)
			?? throw new NotFoundException($"User '{id}' was not found.");

	/// <summary>The default to store: the validated request, or the current one if usable.</summary>
	private async Task<string?> ResolveDefaultForwardToAsync(AppUser user, string? requested,
		bool willBeAdmin, bool demote, CancellationToken ct)
	{
		if (requested is null)
		{
			var lost = demote && user.DefaultForwardTo is { } current
				&& !ForwardToPolicy.IsPermitted(willBeAdmin, user.Email, current);
			return lost ? null : user.DefaultForwardTo;
		}

		if (EmptyToNull(requested) is not { } candidate)
		{
			return null;
		}

		if (!ForwardToPolicy.IsPermitted(willBeAdmin, user.Email, candidate))
		{
			throw new RequestValidationException("defaultForwardTo",
				"Must be the user's own account email or a plus address of it.");
		}

		var match = (await registry.GetAllDestinationsAsync(ct)).FirstOrDefault(d =>
			string.Equals(d.Email, candidate, StringComparison.OrdinalIgnoreCase));
		return match is { Verified: true }
			? match.Email
			: throw new RequestValidationException("defaultForwardTo",
				$"'{candidate}' is not a verified destination at any enabled provider.");
	}

	private async Task EnsureNotLastAdminAsync(string action)
	{
		if ((await userManager.GetUsersInRoleAsync(AppRoles.Admin)).Count <= 1)
		{
			throw new ConflictException($"Cannot {action} the last admin.");
		}
	}

	private async Task<UserDto> ToDtoAsync(AppUser user, CancellationToken ct) => ToDto(user,
		await RolesByUserAsync(user.Id, ct), await AliasCountsAsync(user.Id, ct));

	private static UserDto ToDto(AppUser user, ILookup<string, string> roles,
		Dictionary<string, int> counts)
	{
		var userRoles = roles[user.Id].Order(StringComparer.Ordinal).ToList();
		return new UserDto(user.Id, user.Email ?? string.Empty, user.DisplayName, userRoles,
			userRoles.Contains(AppRoles.Admin), user.CreatedUtc, counts.GetValueOrDefault(user.Id),
			user.DefaultForwardTo);
	}

	private async Task<ILookup<string, string>> RolesByUserAsync(string? userId,
		CancellationToken ct)
	{
		var rows = await (
			from userRole in db.UserRoles
			join role in db.Roles on userRole.RoleId equals role.Id
			where userId == null || userRole.UserId == userId
			select new { userRole.UserId, role.Name }).ToListAsync(ct);
		return rows.ToLookup(r => r.UserId, r => r.Name ?? string.Empty);
	}

	private Task<Dictionary<string, int>> AliasCountsAsync(string? userId, CancellationToken ct) =>
		db.EmailAliases
			.Where(a => userId == null || a.OwnerId == userId)
			.GroupBy(a => a.OwnerId)
			.Select(g => new { g.Key, Count = g.Count() })
			.ToDictionaryAsync(g => g.Key, g => g.Count, ct);

	/// <summary>Throws the matching 409/400 for a failed Identity operation.</summary>
	private static void Check(IdentityResult result, string passwordField = "password")
	{
		if (result.Succeeded)
		{
			return;
		}

		if (result.Errors.Any(e => e.Code is "DuplicateUserName" or "DuplicateEmail"))
		{
			throw new ConflictException("A user with that email already exists.");
		}

		var errors = result.Errors
			.GroupBy(e => FieldFor(e.Code, passwordField))
			.ToDictionary(g => g.Key, g => g.Select(e => e.Description).ToArray());
		throw new RequestValidationException(errors);
	}

	private static string FieldFor(string code, string passwordField) => code switch
	{
		"PasswordMismatch" => "currentPassword",
		_ when code.StartsWith("Password", StringComparison.Ordinal) => passwordField,
		"InvalidEmail" or "InvalidUserName" => "email",
		_ => string.Empty,
	};

	private static string? EmptyToNull(string? value) =>
		string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
