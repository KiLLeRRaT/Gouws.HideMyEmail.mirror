namespace Gouws.HideMyEmail.Web.Dtos;

public sealed record ProviderDto(string Key, IReadOnlyList<ProviderDomainDto> Domains);

public sealed record ProviderDomainDto(string Domain);

public sealed record DestinationDto(string Email, bool Verified);

public sealed class SyncRequest
{
	public string? Provider { get; init; }

	public string? Domain { get; init; }
}

public sealed record SyncResultDto(
	int Imported,
	int Updated,
	int Unchanged,
	int Skipped,
	int MissingAtProvider,
	IReadOnlyList<string> Errors);
