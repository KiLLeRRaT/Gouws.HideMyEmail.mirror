using Gouws.HideMyEmail.Web.Dtos;
using Gouws.HideMyEmail.Web.Entities;
using Gouws.HideMyEmail.Web.Infrastructure;
using Gouws.HideMyEmail.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Gouws.HideMyEmail.Web.Controllers;

[ApiController]
[Route("api/[controller]")]
public sealed class AuthController(
	SignInManager<AppUser> signInManager,
	UserManager<AppUser> userManager,
	IUserService users) : ControllerBase
{
	// Verified against on unknown emails so they cost the same hash work as a wrong password.
	private static readonly string DummyPasswordHash =
		new PasswordHasher<AppUser>().HashPassword(new AppUser(), Guid.NewGuid().ToString("N"));

	/// <summary>Signs in with email + password; 401 for bad credentials or lockout.</summary>
	[HttpPost("login")]
	[AllowAnonymous]
	[EnableRateLimiting(RateLimitPolicies.Login)]
	public async Task<IActionResult> Login(LoginRequest request)
	{
		var user = await userManager.FindByEmailAsync(request.Email.Trim());
		if (user is null)
		{
			userManager.PasswordHasher.VerifyHashedPassword(new AppUser(), DummyPasswordHash,
				request.Password);
			return InvalidLogin();
		}

		var result = await signInManager.PasswordSignInAsync(user, request.Password,
			isPersistent: true, lockoutOnFailure: true);
		return result.Succeeded ? NoContent() : InvalidLogin();
	}

	[HttpPost("logout")]
	public async Task<IActionResult> Logout()
	{
		await signInManager.SignOutAsync();
		return NoContent();
	}

	[HttpGet("me")]
	public Task<UserDto> Me(CancellationToken ct) => users.GetCurrentAsync(ct);

	[HttpPost("change-password")]
	[EnableRateLimiting(RateLimitPolicies.Login)]
	public async Task<IActionResult> ChangePassword(ChangePasswordRequest request,
		CancellationToken ct)
	{
		await users.ChangePasswordAsync(request, ct);
		var user = await userManager.GetUserAsync(User);
		if (user is not null)
		{
			await signInManager.RefreshSignInAsync(user);
		}

		return NoContent();
	}

	// Same response for unknown user, wrong password and lockout: no account enumeration.
	private ObjectResult InvalidLogin() => Problem(statusCode: StatusCodes.Status401Unauthorized,
		title: "Invalid email or password.");
}
