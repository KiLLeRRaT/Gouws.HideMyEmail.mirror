using System.Collections.Concurrent;
using System.Net;
using Gouws.HideMyEmail.Web.Entities;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;

namespace Gouws.HideMyEmail.Web.Tests.TestSupport;

public sealed record CapturedLog(string Category, LogLevel Level, string Message,
	Exception? Exception);

/// <summary>Keeps every log entry the host writes, for assertions.</summary>
public sealed class CapturingLoggerProvider : ILoggerProvider
{
	public ConcurrentQueue<CapturedLog> Entries { get; } = new();

	public ILogger CreateLogger(string categoryName) => new Logger(this, categoryName);

	// The host disposes its providers; entries must stay readable afterwards.
	public void Dispose()
	{
	}

	private sealed class Logger(CapturingLoggerProvider owner, string category) : ILogger
	{
		public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state,
			Exception? exception, Func<TState, Exception?, string> formatter) =>
			owner.Entries.Enqueue(new CapturedLog(category, logLevel, formatter(state, exception),
				exception));
	}
}

/// <summary>The real hasher, recording every password it is asked to verify.</summary>
public sealed class RecordingPasswordHasher : IPasswordHasher<AppUser>
{
	private readonly PasswordHasher<AppUser> _inner = new();

	public ConcurrentQueue<string> VerifiedPasswords { get; } = new();

	public string HashPassword(AppUser user, string password) =>
		_inner.HashPassword(user, password);

	public PasswordVerificationResult VerifyHashedPassword(AppUser user, string hashedPassword,
		string providedPassword)
	{
		VerifiedPasswords.Enqueue(providedPassword);
		return _inner.VerifyHashedPassword(user, hashedPassword, providedPassword);
	}
}

/// <summary>Sets the client IP; TestServer leaves it null, which ForwardedHeaders trusts.</summary>
public sealed class FixedRemoteIpStartupFilter(IPAddress address) : IStartupFilter
{
	public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
	{
		app.Use((context, nextMiddleware) =>
		{
			context.Connection.RemoteIpAddress = address;
			return nextMiddleware(context);
		});
		next(app);
	};
}
