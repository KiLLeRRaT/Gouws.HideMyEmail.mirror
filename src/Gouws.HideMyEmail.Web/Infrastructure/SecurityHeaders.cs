namespace Gouws.HideMyEmail.Web.Infrastructure;

/// <summary>Hardening headers on every response, API and SPA. No HSTS: NPM owns TLS.</summary>
internal static class SecurityHeaders
{
	public const string ContentSecurityPolicy = "default-src 'self'; script-src 'self'; "
		+ "style-src 'self' 'unsafe-inline'; img-src 'self' data:; font-src 'self' data:; "
		+ "connect-src 'self'; frame-ancestors 'none'; base-uri 'self'; form-action 'self'; "
		+ "object-src 'none'";

	/// <summary>Adds the headers as the response starts; CSP only if <c>includeCsp</c>.</summary>
	public static IApplicationBuilder UseSecurityHeaders(this IApplicationBuilder app,
		bool includeCsp) => app.Use((context, next) =>
		{
			// OnStarting, because the exception handler clears headers set before it ran.
			var headers = context.Response.Headers;
			context.Response.OnStarting(() =>
			{
				headers.XContentTypeOptions = "nosniff";
				headers.XFrameOptions = "DENY";
				headers["Referrer-Policy"] = "no-referrer";
				if (includeCsp)
				{
					headers.ContentSecurityPolicy = ContentSecurityPolicy;
				}

				return Task.CompletedTask;
			});
			return next(context);
		});
}
