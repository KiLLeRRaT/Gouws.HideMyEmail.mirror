namespace Gouws.HideMyEmail.Web.Dtos;

public sealed record VersionDto(
	string Version,
	string InformationalVersion,
	string Environment,
	bool IsProduction);
