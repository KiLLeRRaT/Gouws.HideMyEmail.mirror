using System.Diagnostics.CodeAnalysis;

namespace Gouws.HideMyEmail.Web.EmailRouting;

/// <summary>Resolves the providers whose config section is enabled.</summary>
public interface IEmailRoutingProviderRegistry
{
	/// <summary>Enabled providers in registration order.</summary>
	IReadOnlyList<IEmailRoutingProvider> GetEnabled();

	/// <summary>Enabled provider by key (case-insensitive).</summary>
	/// <exception cref="UnknownEmailRoutingProviderException">Unknown or disabled key.</exception>
	IEmailRoutingProvider Get(string key);

	bool TryGet(string key, [NotNullWhen(true)] out IEmailRoutingProvider? provider);
}

/// <summary>One <c>AddEmailRoutingProvider</c> call.</summary>
public sealed record EmailRoutingProviderRegistration(
	string Key,
	Type ProviderType,
	Func<IServiceProvider, bool> IsEnabled);

internal sealed class EmailRoutingProviderRegistry(
	IEnumerable<EmailRoutingProviderRegistration> registrations,
	IServiceProvider services) : IEmailRoutingProviderRegistry
{
	private readonly Dictionary<string, IEmailRoutingProvider> _resolved =
		new(StringComparer.OrdinalIgnoreCase);

	public IReadOnlyList<IEmailRoutingProvider> GetEnabled() => registrations
		.Where(r => r.IsEnabled(services))
		.Select(Resolve)
		.ToList();

	public IEmailRoutingProvider Get(string key) => TryGet(key, out var provider)
		? provider
		: throw new UnknownEmailRoutingProviderException(key, EnabledKeys());

	public bool TryGet(string key, [NotNullWhen(true)] out IEmailRoutingProvider? provider)
	{
		var registration = registrations.FirstOrDefault(r =>
			string.Equals(r.Key, key, StringComparison.OrdinalIgnoreCase));
		provider = registration is not null && registration.IsEnabled(services)
			? Resolve(registration)
			: null;
		return provider is not null;
	}

	private IEnumerable<string> EnabledKeys() =>
		registrations.Where(r => r.IsEnabled(services)).Select(r => r.Key);

	private IEmailRoutingProvider Resolve(EmailRoutingProviderRegistration registration)
	{
		if (!_resolved.TryGetValue(registration.Key, out var provider))
		{
			provider = (IEmailRoutingProvider)services.GetRequiredService(
				registration.ProviderType);
			_resolved[registration.Key] = provider;
		}

		return provider;
	}
}
