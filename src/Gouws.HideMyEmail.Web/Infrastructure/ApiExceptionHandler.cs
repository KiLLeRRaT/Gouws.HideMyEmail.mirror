using Gouws.HideMyEmail.Web.EmailRouting;
using Gouws.HideMyEmail.Web.Entities;
using Gouws.HideMyEmail.Web.Services;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace Gouws.HideMyEmail.Web.Infrastructure;

/// <summary>
/// Maps service and provider exceptions to ProblemDetails. Provider error detail is shown to
/// admins only; everyone else gets a generic 502.
/// </summary>
internal sealed class ApiExceptionHandler(
	IProblemDetailsService problemDetails,
	ILogger<ApiExceptionHandler> logger) : IExceptionHandler
{
	internal const string GenericProviderDetail =
		"The email routing provider rejected the request.";

	public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception,
		CancellationToken cancellationToken)
	{
		ProblemDetails? problem = exception switch
		{
			RequestValidationException validation => new HttpValidationProblemDetails(
				validation.Errors)
			{
				Status = StatusCodes.Status400BadRequest,
				Title = "One or more validation errors occurred.",
			},
			NotFoundException => Problem(StatusCodes.Status404NotFound, "Not found", exception),
			ConflictException => Problem(StatusCodes.Status409Conflict, "Conflict", exception),
			ForbiddenException => Problem(StatusCodes.Status403Forbidden, "Forbidden", exception),
			EmailRoutingProviderException provider => ProviderProblem(provider,
				httpContext.User.IsInRole(AppRoles.Admin)),
			_ => null,
		};

		if (problem is null)
		{
			return false;
		}

		httpContext.Response.StatusCode = problem.Status!.Value;
		return await problemDetails.TryWriteAsync(new ProblemDetailsContext
		{
			HttpContext = httpContext,
			ProblemDetails = problem,
			Exception = exception,
		});
	}

	private static ProblemDetails Problem(int status, string title, Exception exception) => new()
	{
		Status = status,
		Title = title,
		Detail = exception.Message,
	};

	private ProblemDetails ProviderProblem(EmailRoutingProviderException exception, bool isAdmin)
	{
		logger.LogWarning(exception,
			"Provider {Provider} failed ({ProviderStatus}): {Message} {ProviderErrors}",
			exception.ProviderKey, (int?)exception.StatusCode, exception.Message,
			exception.ProviderErrors);

		var problem = Problem(StatusCodes.Status502BadGateway, "Email routing provider error",
			exception);
		problem.Extensions["provider"] = exception.ProviderKey;
		if (!isAdmin)
		{
			problem.Detail = GenericProviderDetail;
			return problem;
		}

		problem.Extensions["providerStatus"] = (int?)exception.StatusCode;
		problem.Extensions["providerErrors"] = exception.ProviderErrors;
		return problem;
	}
}
