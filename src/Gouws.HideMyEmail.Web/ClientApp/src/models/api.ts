// Wire types for the HideMyEmail HTTP API (docs/architecture/overview.md, "HTTP API").
// Property names are exactly the camelCase JSON the server emits.

export type AliasSource = "Created" | "Imported";

export interface AliasDto {
	id: number;
	address: string;
	localPart: string;
	domain: string;
	forwardTo: string;
	label: string | null;
	note: string | null;
	isEnabled: boolean;
	provider: string;
	providerRuleId: string;
	source: AliasSource;
	isMissingAtProvider: boolean;
	ownerId: string;
	ownerEmail: string;
	createdUtc: string;
	updatedUtc: string;
	lastSyncedUtc: string | null;
}

export interface UserDto {
	id: string;
	email: string;
	displayName: string | null;
	roles: string[];
	isAdmin: boolean;
	createdUtc: string;
	aliasCount: number;
	/** Preselected "Forward to" for new aliases this user owns. `null` = no preference. */
	defaultForwardTo: string | null;
}

export interface ProviderDomainDto {
	domain: string;
}

export interface ProviderDto {
	key: string;
	domains: ProviderDomainDto[];
}

export interface DestinationDto {
	email: string;
	verified: boolean;
}

export interface SuggestionDto {
	localPart: string;
	address: string;
}

export interface SyncResultDto {
	imported: number;
	updated: number;
	unchanged: number;
	skipped: number;
	missingAtProvider: number;
	errors: string[];
}

/** `GET /api/version`. `version` is SemVer ("1.0.0"); `informationalVersion` adds build metadata. */
export interface VersionDto {
	version: string;
	informationalVersion: string;
	/** ASP.NET Core environment name, e.g. "Development". */
	environment: string;
	isProduction: boolean;
}

export interface LoginRequest {
	email: string;
	password: string;
}

export interface ChangePasswordRequest {
	currentPassword: string;
	newPassword: string;
}

export interface CreateAliasRequest {
	provider: string;
	domain: string;
	localPart?: string;
	forwardTo: string;
	label?: string;
	note?: string;
	ownerId?: string;
}

export interface UpdateAliasRequest {
	label?: string;
	note?: string;
	isEnabled?: boolean;
	forwardTo?: string;
}

export interface CreateUserRequest {
	email: string;
	displayName?: string;
	password: string;
	isAdmin: boolean;
}

export interface UpdateUserRequest {
	displayName?: string;
	isAdmin?: boolean;
	password?: string;
	/** Omitted = unchanged, "" = cleared. */
	defaultForwardTo?: string;
}

export interface SyncRequest {
	provider?: string;
	domain?: string;
}

export interface AliasQuery {
	search?: string;
	domain?: string;
	enabled?: boolean;
	ownerId?: string;
}

/** RFC 7807 ProblemDetails, plus ASP.NET's ValidationProblemDetails `errors` map. */
export interface ProblemDetails {
	type?: string;
	title?: string;
	status?: number;
	detail?: string;
	instance?: string;
	errors?: Record<string, string[]>;
}
