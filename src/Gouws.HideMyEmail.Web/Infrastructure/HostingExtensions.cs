using System.Net;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Gouws.HideMyEmail.Web.Data;
using Gouws.HideMyEmail.Web.EmailRouting;
using Gouws.HideMyEmail.Web.EmailRouting.Cloudflare;
using Gouws.HideMyEmail.Web.EmailRouting.Fake;
using Gouws.HideMyEmail.Web.Entities;
using Gouws.HideMyEmail.Web.Services;
using Gouws.HideMyEmail.Web.Services.DatabaseBackup;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.ModelBinding.Metadata;
using Microsoft.AspNetCore.SpaServices.StaticFiles;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using CacheControlHeaderValue = Microsoft.Net.Http.Headers.CacheControlHeaderValue;

namespace Gouws.HideMyEmail.Web.Infrastructure;

/// <summary>Service registration, startup initialisation and the request pipeline.</summary>
internal static class HostingExtensions
{
	public const string ConnectionStringName = "HideMyEmail";
	public const string AuthCookieName = "hme.auth";

	// Config is read lazily through options so test hosts can override it.
	public static IServiceCollection AddHideMyEmail(this IServiceCollection services)
	{
		services.AddControllers(o =>
			{
				o.ModelMetadataDetailsProviders.Add(new SystemTextJsonValidationMetadataProvider());
				o.Filters.Add<AntiForgeryHeaderFilter>();
			})
			.AddJsonOptions(o =>
				o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
		services.Configure<RouteOptions>(o => o.LowercaseUrls = true);
		services.ConfigureHttpJsonOptions(o =>
			o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
		services.AddProblemDetails();
		services.AddExceptionHandler<ApiExceptionHandler>();
		services.AddHttpContextAccessor();
		services.AddSingleton(TimeProvider.System);
		services.AddOptions<BackupOptions>().BindConfiguration(BackupOptions.SectionName);
		services.AddSingleton<BackupPaths>();
		services.AddSingleton<IBackupWriter, SqliteBackupWriter>();
		services.AddHostedService<DatabaseBackupService>();
		services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database");
		services.AddSpaStaticFiles(_ => { });
		services.AddOptions<SpaStaticFilesOptions>().Configure<IConfiguration>((o, config) =>
			o.RootPath = config["Spa:RootPath"] ?? "ClientApp/dist");

		services.AddDbContext<HideMyEmailDbContext>((sp, o) => o.UseSqlite(ResolveConnectionString(
			sp.GetRequiredService<IConfiguration>(), sp.GetRequiredService<IHostEnvironment>())));

		services.AddIdentityAndAuth();
		services.AddReverseProxySupport();

		services.AddOptions<EmailRoutingOptions>()
			.BindConfiguration(EmailRoutingOptions.SectionName);
		services.AddOptions<AdminSeedOptions>().BindConfiguration(AdminSeedOptions.SectionName);
		services.AddCloudflareEmailRouting();
		services.AddEmailRoutingProvider<FakeEmailRoutingProvider, FakeOptions>(
			FakeOptions.SectionName, ServiceLifetime.Singleton);

		services.AddScoped<ICurrentUser, HttpContextCurrentUser>();
		services.AddScoped<IAliasGenerator, AliasGenerator>();
		services.AddScoped<IAliasService, AliasService>();
		services.AddScoped<ISyncService, SyncService>();
		services.AddScoped<IProviderService, ProviderService>();
		services.AddScoped<IUserService, UserService>();
		services.AddScoped<IdentitySeeder>();
		return services;
	}

	/// <summary>Applies migrations, then seeds roles and (if no users exist) the admin.</summary>
	public static async Task InitialiseDatabaseAsync(this WebApplication app)
	{
		await using var scope = app.Services.CreateAsyncScope();
		var db = scope.ServiceProvider.GetRequiredService<HideMyEmailDbContext>();
		EnsureDatabaseDirectory(db.Database.GetConnectionString());
		await db.Database.MigrateAsync();
		await scope.ServiceProvider.GetRequiredService<IdentitySeeder>().SeedAsync(default);
	}

	public static WebApplication UseHideMyEmailPipeline(this WebApplication app)
	{
		var isDevelopment = app.Environment.IsDevelopment();

		// First, so the SPA branch, static files and error responses all carry the headers.
		app.UseSecurityHeaders(includeCsp: !isDevelopment);

		var forwarded = app.Services.GetRequiredService<IOptions<ForwardedHeadersOptions>>().Value;
		if (forwarded.KnownProxies.Count == 0 && forwarded.KnownIPNetworks.Count == 0)
		{
			app.Logger.LogWarning("ReverseProxy:KnownProxies and ReverseProxy:KnownNetworks are "
				+ "unset, so forwarded headers are trusted from any source. Port 8088 must only be "
				+ "reachable from the reverse proxy.");
		}

		app.UseForwardedHeaders();
		app.UseExceptionHandler();
		app.UseStatusCodePages();

		// In DEV the webpack dev server owns the assets; a stale dist must not shadow it.
		if (!isDevelopment)
		{
			app.UseSpaStaticFiles(new StaticFileOptions { OnPrepareResponse = SetSpaCacheHeaders });
		}

		// Terminal SPA branch for everything except /api and /healthz. It sits before
		// UseAuthorization because the fallback policy also covers endpoint-less requests.
		app.MapWhen(ctx => !IsServerPath(ctx.Request.Path), spaApp =>
		{
			if (isDevelopment)
			{
				spaApp.UseWebSockets();
			}

			spaApp.UseSpa(spa =>
			{
				spa.Options.SourcePath = "ClientApp";
				spa.Options.DefaultPageStaticFileOptions = new StaticFileOptions
				{
					OnPrepareResponse = ctx => SetNoStore(ctx.Context.Response),
				};

				if (isDevelopment)
				{
					spa.UseProxyToSpaDevelopmentServer(
						app.Configuration["Spa:DevServerUrl"] ?? DefaultSpaDevServerUrl);
				}
			});
		});

		app.UseRouting();
		app.UseRateLimiter();
		app.UseAuthentication();
		app.UseAuthorization();

		app.MapHealthChecks("/healthz").AllowAnonymous();
		app.MapControllers();
		return app;
	}

	private const string DefaultSpaDevServerUrl = "http://hidemyemail.gouws.devlocal:3180";

	private static readonly string[] NoStoreFiles =
		["index.html", "favicon.ico", "favicon.png", "favicon.svg", "manifest.json", "robots.txt"];

	private static bool IsServerPath(PathString path) =>
		path.StartsWithSegments("/api") || path.StartsWithSegments("/healthz");

	// Hashed bundles are immutable; the shell and well-known files must always revalidate.
	private static void SetSpaCacheHeaders(StaticFileResponseContext ctx)
	{
		if (NoStoreFiles.Contains(ctx.File.Name))
		{
			SetNoStore(ctx.Context.Response);
			return;
		}

		ctx.Context.Response.GetTypedHeaders().CacheControl = new CacheControlHeaderValue
		{
			Public = true,
			MaxAge = TimeSpan.FromDays(365),
		};
	}

	private static void SetNoStore(HttpResponse response) =>
		response.GetTypedHeaders().CacheControl = new CacheControlHeaderValue
		{
			NoStore = true,
			MaxAge = TimeSpan.Zero,
		};

	private static void AddIdentityAndAuth(this IServiceCollection services)
	{
		services.AddIdentityCore<AppUser>(o =>
			{
				o.Password.RequiredLength = 12;
				o.Lockout.AllowedForNewUsers = true;
				o.Lockout.MaxFailedAccessAttempts = 5;
				o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
				o.User.RequireUniqueEmail = true;
			})
			.AddRoles<IdentityRole>()
			.AddEntityFrameworkStores<HideMyEmailDbContext>()
			.AddSignInManager()
			.AddDefaultTokenProviders();

		services.AddAuthentication(IdentityConstants.ApplicationScheme).AddIdentityCookies();
		services.ConfigureApplicationCookie(o =>
		{
			o.Cookie.Name = AuthCookieName;
			o.Cookie.HttpOnly = true;
			o.Cookie.SameSite = SameSiteMode.Strict;
			o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
			o.ExpireTimeSpan = TimeSpan.FromHours(8);
			o.SlidingExpiration = true;
			o.Events.OnRedirectToLogin = ctx =>
			{
				ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
				return Task.CompletedTask;
			};
			o.Events.OnRedirectToAccessDenied = ctx =>
			{
				ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
				return Task.CompletedTask;
			};
		});
		// Role changes and deletions reach live sessions within a minute.
		services.Configure<SecurityStampValidatorOptions>(o =>
			o.ValidationInterval = TimeSpan.FromMinutes(1));

		services.AddAuthorizationBuilder().SetFallbackPolicy(
			new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

		services.AddRateLimiter(o =>
		{
			o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
			o.AddPolicy(RateLimitPolicies.Login, ctx => RateLimitPartition.GetFixedWindowLimiter(
				ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
				_ => new FixedWindowRateLimiterOptions
				{
					PermitLimit = RateLimitPolicies.LoginPermitsPerMinute,
					Window = TimeSpan.FromMinutes(1),
					QueueLimit = 0,
				}));
		});
	}

	private static void AddReverseProxySupport(this IServiceCollection services)
	{
		services.AddOptions<ForwardedHeadersOptions>().Configure<IConfiguration>((o, config) =>
		{
			o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
			// Empty lists trust any source; the proxy's Docker address is not predictable.
			o.KnownIPNetworks.Clear();
			o.KnownProxies.Clear();
			var proxies = config.GetSection("ReverseProxy:KnownProxies").Get<string[]>() ?? [];
			foreach (var proxy in proxies)
			{
				o.KnownProxies.Add(IPAddress.Parse(proxy));
			}

			var networks = config.GetSection("ReverseProxy:KnownNetworks").Get<string[]>() ?? [];
			foreach (var network in networks)
			{
				o.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
			}

			var allowedHosts = config["AllowedHosts"];
			if (!string.IsNullOrWhiteSpace(allowedHosts) && allowedHosts.Trim() != "*")
			{
				o.AllowedHosts = allowedHosts.Split(';',
					StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
			}
		});

		services.AddDataProtection().SetApplicationName("Gouws.HideMyEmail");
		services.AddOptions<KeyManagementOptions>()
			.Configure<IConfiguration, IHostEnvironment, ILoggerFactory>(
				(o, config, env, logging) =>
			{
				var path = config["DataProtection:KeysPath"];
				if (!string.IsNullOrWhiteSpace(path))
				{
					o.XmlRepository = new FileSystemXmlRepository(
						new DirectoryInfo(Path.Combine(env.ContentRootPath, path)), logging);
				}
			});
	}

	/// <summary>Relative SQLite file paths resolve against the content root, not the CWD.</summary>
	internal static string ResolveConnectionString(IConfiguration config, IHostEnvironment env)
	{
		var raw = config.GetConnectionString(ConnectionStringName);
		if (string.IsNullOrWhiteSpace(raw))
		{
			throw new InvalidOperationException(
				$"Connection string '{ConnectionStringName}' is not configured.");
		}

		var builder = new SqliteConnectionStringBuilder(raw);
		if (builder.Mode != SqliteOpenMode.Memory
			&& !string.IsNullOrEmpty(builder.DataSource)
			&& builder.DataSource != ":memory:"
			&& !Path.IsPathRooted(builder.DataSource))
		{
			builder.DataSource = Path.Combine(env.ContentRootPath, builder.DataSource);
		}

		return builder.ToString();
	}

	private static void EnsureDatabaseDirectory(string? connectionString)
	{
		if (string.IsNullOrEmpty(connectionString))
		{
			return;
		}

		var builder = new SqliteConnectionStringBuilder(connectionString);
		var directory = Path.IsPathRooted(builder.DataSource)
			? Path.GetDirectoryName(builder.DataSource)
			: null;
		if (!string.IsNullOrEmpty(directory))
		{
			Directory.CreateDirectory(directory);
		}
	}
}
