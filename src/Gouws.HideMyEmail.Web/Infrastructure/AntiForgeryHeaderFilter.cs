using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Infrastructure;

namespace Gouws.HideMyEmail.Web.Infrastructure;

/// <summary>
/// Rejects unsafe <c>/api</c> requests lacking <c>X-Requested-With: fetch</c> with a 400. Runs as a
/// resource filter, i.e. after authentication and authorization have had their say.
/// </summary>
internal sealed class AntiForgeryHeaderFilter(ProblemDetailsFactory problemDetailsFactory)
	: IResourceFilter
{
	public const string HeaderName = "X-Requested-With";
	public const string HeaderValue = "fetch";

	public void OnResourceExecuting(ResourceExecutingContext context)
	{
		var request = context.HttpContext.Request;
		if (!request.Path.StartsWithSegments("/api") || !IsUnsafe(request.Method)
			|| string.Equals(request.Headers[HeaderName], HeaderValue,
				StringComparison.OrdinalIgnoreCase))
		{
			return;
		}

		var problem = problemDetailsFactory.CreateProblemDetails(context.HttpContext,
			StatusCodes.Status400BadRequest, "Missing anti-forgery header",
			detail: $"Send the '{HeaderName}: {HeaderValue}' header on unsafe requests.");
		context.Result = new ObjectResult(problem)
		{
			StatusCode = StatusCodes.Status400BadRequest,
			ContentTypes = { "application/problem+json" },
		};
	}

	public void OnResourceExecuted(ResourceExecutedContext context)
	{
	}

	private static bool IsUnsafe(string method) => HttpMethods.IsPost(method)
		|| HttpMethods.IsPut(method) || HttpMethods.IsPatch(method) || HttpMethods.IsDelete(method);
}
