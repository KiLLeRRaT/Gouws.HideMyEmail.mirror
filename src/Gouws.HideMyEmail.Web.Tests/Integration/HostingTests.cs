using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Gouws.HideMyEmail.Web.Infrastructure;
using Gouws.HideMyEmail.Web.Tests.TestSupport;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Gouws.HideMyEmail.Web.Tests.Integration;

public sealed class HostingTests : IDisposable
{
	private readonly HideMyEmailFactory _factory = new();
	private readonly string _spaRoot =
		Path.Combine(Path.GetTempPath(), $"hme-spa-{Guid.NewGuid():N}");

	public void Dispose()
	{
		_factory.Dispose();
		if (Directory.Exists(_spaRoot))
		{
			Directory.Delete(_spaRoot, recursive: true);
		}
	}

	private void UseStubSpa()
	{
		Directory.CreateDirectory(Path.Combine(_spaRoot, "assets"));
		File.WriteAllText(Path.Combine(_spaRoot, "index.html"),
			"<!doctype html><html><body>stub-spa-shell</body></html>");
		File.WriteAllText(Path.Combine(_spaRoot, "assets", "app.1234.js"), "console.log(1);");
		File.WriteAllText(Path.Combine(_spaRoot, "favicon.svg"), "<svg/>");
		_factory.Settings["Spa:RootPath"] = _spaRoot;
	}

	[Fact]
	public async Task Healthz_IsAnonymousAnd200()
	{
		var response = await _factory.CreateApiClient().GetAsync("/healthz");

		response.StatusCode.Should().Be(HttpStatusCode.OK);
		(await response.Content.ReadAsStringAsync()).Should().Be("Healthy");
	}

	[Fact]
	public async Task UnknownApiPath_Is404ProblemNotTheSpaShell()
	{
		UseStubSpa();
		var client = await _factory.LoginAsync();

		var response = await client.GetAsync("/api/does-not-exist");

		response.StatusCode.Should().Be(HttpStatusCode.NotFound);
		response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
		(await response.Content.ReadAsStringAsync()).Should().NotContain("stub-spa-shell");
	}

	[Fact]
	public async Task UnknownApiPath_Anonymous_Is401NotTheSpaShell()
	{
		UseStubSpa();

		var response = await _factory.CreateApiClient().GetAsync("/api/does-not-exist");

		response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
		(await response.Content.ReadAsStringAsync()).Should().NotContain("stub-spa-shell");
	}

	[Theory]
	[InlineData("/")]
	[InlineData("/aliases/42")]
	[InlineData("/login")]
	public async Task NonApiPath_ServesSpaShellAnonymouslyWithNoStore(string path)
	{
		UseStubSpa();

		var response = await _factory.CreateApiClient().GetAsync(path);

		response.StatusCode.Should().Be(HttpStatusCode.OK);
		response.Content.Headers.ContentType!.MediaType.Should().Be("text/html");
		(await response.Content.ReadAsStringAsync()).Should().Contain("stub-spa-shell");
		response.Headers.CacheControl!.NoStore.Should().BeTrue();
	}

	[Fact]
	public async Task HashedAsset_IsServedWithLongCache()
	{
		UseStubSpa();

		var response = await _factory.CreateApiClient().GetAsync("/assets/app.1234.js");

		response.StatusCode.Should().Be(HttpStatusCode.OK);
		(await response.Content.ReadAsStringAsync()).Should().Be("console.log(1);");
		response.Headers.CacheControl!.Public.Should().BeTrue();
		response.Headers.CacheControl.MaxAge.Should().Be(TimeSpan.FromDays(365));
	}

	[Fact]
	public async Task UnhashedFaviconSvg_IsServedNoStore()
	{
		UseStubSpa();

		var response = await _factory.CreateApiClient().GetAsync("/favicon.svg");

		response.StatusCode.Should().Be(HttpStatusCode.OK);
		response.Headers.CacheControl!.NoStore.Should().BeTrue();
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task AuthCookie_IsSecureOnlyWhenTheProxyForwardsHttps(bool forwardedHttps)
	{
		var secure = await LoginViaProxyIsSecureAsync(forwardedHttps);

		secure.Should().Be(forwardedHttps);
	}

	[Fact]
	public async Task KnownNetworks_NotMatchingTheCaller_IgnoresForwardedProto()
	{
		_factory.Settings["ReverseProxy:KnownNetworks:0"] = "10.99.0.0/16";

		var secure = await LoginViaProxyIsSecureAsync(forwardedHttps: true);

		secure.Should().BeFalse("the caller is not in a trusted network");
	}

	[Fact]
	public async Task KnownNetworks_MatchingTheCaller_HonoursForwardedProto()
	{
		_factory.Settings["ReverseProxy:KnownNetworks:0"] = "192.0.2.0/24";

		var secure = await LoginViaProxyIsSecureAsync(forwardedHttps: true);

		secure.Should().BeTrue();
	}

	[Fact]
	public async Task KnownProxies_NotMatchingTheCaller_IgnoresForwardedProto()
	{
		_factory.Settings["ReverseProxy:KnownProxies:0"] = "10.99.0.1";

		var secure = await LoginViaProxyIsSecureAsync(forwardedHttps: true);

		secure.Should().BeFalse();
	}

	[Fact]
	public async Task NoTrustedProxyConfig_LogsStartupWarningAboutPort8088()
	{
		(await _factory.CreateApiClient().GetAsync("/healthz")).EnsureSuccessStatusCode();

		_factory.Logs.Entries.Should().Contain(e => e.Level == LogLevel.Warning
			&& e.Message.Contains("8088") && e.Message.Contains("ReverseProxy:KnownNetworks"));
	}

	[Fact]
	public async Task TrustedNetworkConfig_LogsNoProxyWarning()
	{
		_factory.Settings["ReverseProxy:KnownNetworks:0"] = "172.18.0.0/16";

		(await _factory.CreateApiClient().GetAsync("/healthz")).EnsureSuccessStatusCode();

		_factory.Logs.Entries.Should().NotContain(e => e.Message.Contains("8088"));
	}

	public static TheoryData<string> HeaderPaths => new()
	{
		"/api/auth/me",
		"/api/does-not-exist",
		"/healthz",
		"/",
		"/aliases/42",
		"/assets/app.1234.js",
	};

	[Theory]
	[MemberData(nameof(HeaderPaths))]
	public async Task SecurityHeaders_ArePresentOnApiAndSpaResponses(string path)
	{
		UseStubSpa();

		var response = await _factory.CreateApiClient().GetAsync(path);

		response.Headers.GetValues("X-Content-Type-Options").Should().Equal("nosniff");
		response.Headers.GetValues("Referrer-Policy").Should().Equal("no-referrer");
		response.Headers.GetValues("X-Frame-Options").Should().Equal("DENY");
		response.Headers.GetValues("Content-Security-Policy")
			.Should().Equal(SecurityHeaders.ContentSecurityPolicy);
		response.Headers.Contains("Strict-Transport-Security").Should().BeFalse();
	}

	[Fact]
	public async Task SecurityHeaders_ArePresentOnHandledErrorResponses()
	{
		BrokenProvider.Register(_factory);
		var client = await _factory.LoginAsync();

		var response = await client.PostAsJsonAsync("/api/sync",
			new { provider = BrokenProvider.ProviderKey });

		response.StatusCode.Should().Be(HttpStatusCode.BadGateway);
		response.Headers.GetValues("X-Content-Type-Options").Should().Equal("nosniff");
		response.Headers.Contains("Content-Security-Policy").Should().BeTrue();
	}

	[Fact]
	public async Task Development_OmitsCspButKeepsTheOtherHeaders()
	{
		_factory.EnvironmentName = "Development";

		var response = await _factory.CreateApiClient().GetAsync("/healthz");

		response.StatusCode.Should().Be(HttpStatusCode.OK);
		response.Headers.GetValues("X-Content-Type-Options").Should().Equal("nosniff");
		response.Headers.Contains("Content-Security-Policy").Should().BeFalse();
	}

	// Logs in from 192.0.2.10 with X-Forwarded-*; true when the auth cookie came back Secure.
	private async Task<bool> LoginViaProxyIsSecureAsync(bool forwardedHttps)
	{
		_factory.ConfigureServices += services => services.AddSingleton<IStartupFilter>(
			new FixedRemoteIpStartupFilter(IPAddress.Parse("192.0.2.10")));
		var client = _factory.CreateClient(new WebApplicationFactoryClientOptions
		{
			HandleCookies = false,
			AllowAutoRedirect = false,
		}).WithAntiForgeryHeader();
		var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
		{
			Content = JsonContent.Create(new
			{
				email = HideMyEmailFactory.AdminEmail,
				password = HideMyEmailFactory.AdminPassword,
			}),
		};
		request.Headers.Add("X-Forwarded-For", "203.0.113.7");
		if (forwardedHttps)
		{
			request.Headers.Add("X-Forwarded-Proto", "https");
		}

		var response = await client.SendAsync(request);

		response.StatusCode.Should().Be(HttpStatusCode.NoContent);
		var cookie = response.Headers.GetValues("Set-Cookie")
			.Single(c => c.StartsWith(HostingExtensions.AuthCookieName + "="));
		return cookie.Contains("secure", StringComparison.OrdinalIgnoreCase);
	}
}
