using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentAssertions;
using Gouws.HideMyEmail.Web.Dtos;
using Gouws.HideMyEmail.Web.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Gouws.HideMyEmail.Web.Tests.TestSupport;

/// <summary>
/// The real app in the <c>Testing</c> environment, on its own temp SQLite file, with the Fake
/// provider enabled and a seeded admin.
/// </summary>
public sealed class HideMyEmailFactory : WebApplicationFactory<Program>
{
	public const string AdminEmail = "admin@example.test";
	public const string AdminPassword = "Admin-Passw0rd!";
	public const string UserPassword = "User-Passw0rd!!";
	public const string FakeDomain = "example.test";

	public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
	{
		Converters = { new JsonStringEnumConverter() },
	};

	public HideMyEmailFactory(string? databasePath = null)
	{
		DatabasePath = databasePath
			?? Path.Combine(Path.GetTempPath(), $"hme-tests-{Guid.NewGuid():N}.db");
		Settings = new()
		{
			["ConnectionStrings:HideMyEmail"] = $"Data Source={DatabasePath}",
			["Admin:Email"] = AdminEmail,
			["Admin:Password"] = AdminPassword,
			["DataProtection:KeysPath"] = "",
			["Spa:RootPath"] = Path.Combine(Path.GetTempPath(), $"hme-no-spa-{Guid.NewGuid():N}"),
			// The real host runs the backup service; it must never write into the source tree.
			["Backup:BackupEnabled"] = "false",
			["Backup:Directory"] =
				Path.Combine(Path.GetTempPath(), $"hme-backups-{Guid.NewGuid():N}"),
			["EmailRouting:DefaultForwardTo"] = "",
			["EmailRouting:Providers:Cloudflare:Enabled"] = "false",
			["EmailRouting:Providers:Fake:Enabled"] = "true",
			["EmailRouting:Providers:Fake:Domains:0"] = FakeDomain,
			["EmailRouting:Providers:Fake:Destinations:0"] = AdminEmail,
			["EmailRouting:Providers:Fake:Destinations:1"] = "alice@example.test",
			["EmailRouting:Providers:Fake:Destinations:2"] = "bob@example.test",
		};
	}

	public string DatabasePath { get; }

	public Dictionary<string, string?> Settings { get; }

	public string EnvironmentName { get; set; } = "Testing";

	public bool KeepDatabase { get; set; }

	public Action<IServiceCollection>? ConfigureServices { get; set; }

	public CapturingLoggerProvider Logs { get; } = new();

	protected override void ConfigureWebHost(IWebHostBuilder builder)
	{
		builder.UseEnvironment(EnvironmentName);
		builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(Settings));
		builder.ConfigureLogging(logging => logging.AddProvider(Logs));
		builder.ConfigureTestServices(services => ConfigureServices?.Invoke(services));
	}

	/// <summary>A client that sends the anti-forgery header unless told not to.</summary>
	public HttpClient CreateApiClient(bool antiForgeryHeader = true)
	{
		var client = CreateClient(
			new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
		return antiForgeryHeader ? client.WithAntiForgeryHeader() : client;
	}

	public async Task<HttpClient> LoginAsync(string email = AdminEmail,
		string password = AdminPassword)
	{
		var client = CreateApiClient();
		var response = await client.PostAsJsonAsync("/api/auth/login", new { email, password });
		response.StatusCode.Should().Be(HttpStatusCode.NoContent,
			await response.Content.ReadAsStringAsync());
		return client;
	}

	/// <summary>Creates a user via the admin API; returns a client signed in as them.</summary>
	public async Task<(UserDto User, HttpClient Client)> CreateUserAndLoginAsync(
		HttpClient admin, string email, bool isAdmin = false)
	{
		var response = await admin.PostAsJsonAsync("/api/users",
			new { email, password = UserPassword, isAdmin });
		response.StatusCode.Should().Be(HttpStatusCode.Created,
			await response.Content.ReadAsStringAsync());
		var user = (await response.Content.ReadFromJsonAsync<UserDto>(Json))!;
		return (user, await LoginAsync(email, UserPassword));
	}

	protected override void Dispose(bool disposing)
	{
		base.Dispose(disposing);
		if (disposing && !KeepDatabase)
		{
			DeleteDatabase(DatabasePath);
		}

		if (disposing && Settings["Backup:Directory"] is { } backups && Directory.Exists(backups))
		{
			Directory.Delete(backups, recursive: true);
		}
	}

	public static void DeleteDatabase(string path)
	{
		SqliteConnection.ClearAllPools();
		foreach (var file in new[] { path, $"{path}-shm", $"{path}-wal" })
		{
			if (File.Exists(file))
			{
				File.Delete(file);
			}
		}
	}
}

public static class HttpClientExtensions
{
	public static HttpClient WithAntiForgeryHeader(this HttpClient client)
	{
		client.DefaultRequestHeaders.Add(AntiForgeryHeaderFilter.HeaderName,
			AntiForgeryHeaderFilter.HeaderValue);
		return client;
	}

	public static HttpClient WithoutAntiForgeryHeader(this HttpClient client)
	{
		client.DefaultRequestHeaders.Remove(AntiForgeryHeaderFilter.HeaderName);
		return client;
	}
}

public static class HttpResponseExtensions
{
	public static async Task<T> ReadAsync<T>(this HttpResponseMessage response)
	{
		var body = await response.Content.ReadAsStringAsync();
		return JsonSerializer.Deserialize<T>(body, HideMyEmailFactory.Json)
			?? throw new InvalidOperationException($"Empty body: {body}");
	}

	public static async Task<JsonElement> ReadJsonAsync(this HttpResponseMessage response)
	{
		using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
		return document.RootElement.Clone();
	}
}
