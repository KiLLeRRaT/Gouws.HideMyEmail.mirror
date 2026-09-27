using System.Reflection;

namespace Gouws.HideMyEmail.Web.Infrastructure;

/// <summary>The app's version, read once from the web assembly's attributes.</summary>
public static class AppVersion
{
	private static readonly Assembly Assembly = typeof(AppVersion).Assembly;

	/// <summary>Major.minor.patch, or <c>0.0.0</c> when the assembly has no version.</summary>
	public static string Version { get; } = Assembly.GetName().Version?.ToString(3) ?? "0.0.0";

	/// <summary>The GitVersion informational version, falling back to <see cref="Version"/>.</summary>
	public static string InformationalVersion { get; } = Assembly
		.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
		?? Version;
}
