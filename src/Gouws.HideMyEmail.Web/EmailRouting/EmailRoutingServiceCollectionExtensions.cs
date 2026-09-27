using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Gouws.HideMyEmail.Web.EmailRouting;

public static class EmailRoutingServiceCollectionExtensions
{
	/// <summary>
	/// Registers a provider whose options bind from <paramref name="sectionName"/>; its key is the
	/// section's last segment and it is only active when the section has <c>Enabled: true</c>.
	/// </summary>
	public static IServiceCollection AddEmailRoutingProvider<TProvider, TOptions>(
		this IServiceCollection services, string sectionName,
		ServiceLifetime lifetime = ServiceLifetime.Scoped)
		where TProvider : class, IEmailRoutingProvider
		where TOptions : EmailRoutingProviderOptions
	{
		var key = ConfigurationPath.GetSectionKey(sectionName);

		services.AddOptions<TOptions>().BindConfiguration(sectionName).ValidateOnStart();
		services.AddSingleton<IValidateOptions<TOptions>>(
			new ProviderOptionsValidator<TOptions>(key));

		// A prior registration (e.g. a typed HttpClient) wins.
		services.TryAdd(new ServiceDescriptor(typeof(TProvider), typeof(TProvider), lifetime));
		services.AddSingleton(new EmailRoutingProviderRegistration(
			key,
			typeof(TProvider),
			sp => sp.GetRequiredService<IOptionsMonitor<TOptions>>().CurrentValue.Enabled));
		services.TryAddScoped<IEmailRoutingProviderRegistry, EmailRoutingProviderRegistry>();

		return services;
	}

	private sealed class ProviderOptionsValidator<TOptions>(string key) : IValidateOptions<TOptions>
		where TOptions : EmailRoutingProviderOptions
	{
		public ValidateOptionsResult Validate(string? name, TOptions options)
		{
			if (!options.Enabled)
			{
				return ValidateOptionsResult.Success;
			}

			var errors = options.Validate().Select(e => $"EmailRouting provider '{key}': {e}")
				.ToList();
			return errors.Count == 0
				? ValidateOptionsResult.Success
				: ValidateOptionsResult.Fail(errors);
		}
	}
}
