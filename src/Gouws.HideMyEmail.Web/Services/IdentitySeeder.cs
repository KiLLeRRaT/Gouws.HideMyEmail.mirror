using Gouws.HideMyEmail.Web.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace Gouws.HideMyEmail.Web.Services;

/// <summary><c>Admin</c> section: the first admin, used only while no users exist.</summary>
public sealed class AdminSeedOptions
{
	public const string SectionName = "Admin";

	public string? Email { get; set; }

	public string? Password { get; set; }
}

/// <summary>Ensures the roles exist and bootstraps the first admin.</summary>
public sealed class IdentitySeeder(
	UserManager<AppUser> userManager,
	RoleManager<IdentityRole> roleManager,
	IOptions<AdminSeedOptions> options,
	TimeProvider timeProvider,
	ILogger<IdentitySeeder> logger)
{
	/// <exception cref="InvalidOperationException">No users and no Admin settings.</exception>
	public async Task SeedAsync(CancellationToken ct)
	{
		foreach (var role in AppRoles.All)
		{
			if (!await roleManager.RoleExistsAsync(role))
			{
				ThrowIfFailed(await roleManager.CreateAsync(new IdentityRole(role)), "create role");
			}
		}

		if (userManager.Users.Any())
		{
			return;
		}

		var email = options.Value.Email?.Trim();
		var password = options.Value.Password;
		if (string.IsNullOrEmpty(email) || string.IsNullOrEmpty(password))
		{
			throw new InvalidOperationException(
				"No users exist and Admin:Email / Admin:Password are not configured. Set them via "
				+ "user-secrets or the Admin__Email / Admin__Password environment variables.");
		}

		var admin = new AppUser
		{
			UserName = email,
			Email = email,
			EmailConfirmed = true,
			DisplayName = "Administrator",
			CreatedUtc = timeProvider.GetUtcNow().UtcDateTime,
		};
		ThrowIfFailed(await userManager.CreateAsync(admin, password), "create the seed admin");
		ThrowIfFailed(await userManager.AddToRoleAsync(admin, AppRoles.Admin), "assign Admin");
		logger.LogInformation("Seeded initial admin {Email}", email);
	}

	private static void ThrowIfFailed(IdentityResult result, string action)
	{
		if (!result.Succeeded)
		{
			throw new InvalidOperationException($"Could not {action}: "
				+ string.Join(" ", result.Errors.Select(e => e.Description)));
		}
	}
}
