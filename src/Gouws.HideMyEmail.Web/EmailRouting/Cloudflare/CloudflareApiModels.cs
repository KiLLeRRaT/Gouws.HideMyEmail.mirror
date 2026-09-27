using System.Text.Json;
using System.Text.Json.Serialization;

namespace Gouws.HideMyEmail.Web.EmailRouting.Cloudflare;

internal static class CloudflareJson
{
	public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
	{
		PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
		DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
	};
}

internal sealed class CloudflareEnvelope<T>
{
	public bool Success { get; set; }

	public List<CloudflareMessage>? Errors { get; set; }

	public T? Result { get; set; }

	public CloudflareResultInfo? ResultInfo { get; set; }
}

internal sealed class CloudflareMessage
{
	public int Code { get; set; }

	public string? Message { get; set; }
}

internal sealed class CloudflareResultInfo
{
	public int Page { get; set; }

	public int PerPage { get; set; }

	public int TotalPages { get; set; }

	public int Count { get; set; }

	public int TotalCount { get; set; }
}

internal sealed class CloudflareRule
{
	public string? Id { get; set; }

	/// <summary>Older API responses carry the id as <c>tag</c>.</summary>
	public string? Tag { get; set; }

	public string? Name { get; set; }

	public bool Enabled { get; set; }

	public int? Priority { get; set; }

	public List<CloudflareMatcher> Matchers { get; set; } = [];

	public List<CloudflareAction> Actions { get; set; } = [];
}

internal sealed class CloudflareMatcher
{
	public string Type { get; set; } = string.Empty;

	public string? Field { get; set; }

	public string? Value { get; set; }
}

internal sealed class CloudflareAction
{
	public string Type { get; set; } = string.Empty;

	public List<string>? Value { get; set; }
}

internal sealed class CloudflareAddress
{
	public string? Id { get; set; }

	public string Email { get; set; } = string.Empty;

	public DateTimeOffset? Verified { get; set; }
}
