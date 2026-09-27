namespace Gouws.HideMyEmail.Web.Infrastructure;

/// <summary>
/// <c>--healthcheck</c> mode for the Docker HEALTHCHECK: GETs the local <c>/healthz</c> and exits
/// 0 on 200, else 1 (the runtime image has no curl/wget).
/// </summary>
internal static class HealthCheckProbe
{
	public const string Argument = "--healthcheck";

	public static async Task<int> RunAsync()
	{
		var ports = Environment.GetEnvironmentVariable("ASPNETCORE_HTTP_PORTS");
		var port = ports?.Split([';', ','], StringSplitOptions.RemoveEmptyEntries
			| StringSplitOptions.TrimEntries).FirstOrDefault() ?? "8088";
		try
		{
			using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
			using var response = await client.GetAsync($"http://localhost:{port}/healthz");
			return response.IsSuccessStatusCode ? 0 : 1;
		}
		catch (Exception)
		{
			return 1;
		}
	}
}
