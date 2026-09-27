namespace Gouws.HideMyEmail.Web.EmailRouting.Cloudflare;

public static class CloudflareServiceCollectionExtensions
{
	/// <summary>Registers the Cloudflare provider and its typed HttpClient.</summary>
	public static IServiceCollection AddCloudflareEmailRouting(this IServiceCollection services)
	{
		services.AddHttpClient<CloudflareEmailRoutingProvider>(client =>
			client.Timeout = TimeSpan.FromSeconds(30));
		return services.AddEmailRoutingProvider<CloudflareEmailRoutingProvider, CloudflareOptions>(
			CloudflareOptions.SectionName);
	}
}
