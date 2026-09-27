namespace Gouws.HideMyEmail.Web.Services;

/// <summary>Invalid input; mapped to 400 ValidationProblemDetails.</summary>
public sealed class RequestValidationException(IDictionary<string, string[]> errors)
	: Exception("One or more validation errors occurred.")
{
	public RequestValidationException(string field, string message)
		: this(new Dictionary<string, string[]> { [field] = [message] })
	{
	}

	public IDictionary<string, string[]> Errors { get; } = errors;
}

/// <summary>The resource doesn't exist or isn't visible to the caller; mapped to 404.</summary>
public sealed class NotFoundException(string message) : Exception(message);

/// <summary>The request clashes with current state; mapped to 409.</summary>
public sealed class ConflictException(string message) : Exception(message);

/// <summary>The caller may not perform this action; mapped to 403.</summary>
public sealed class ForbiddenException(string message) : Exception(message);
