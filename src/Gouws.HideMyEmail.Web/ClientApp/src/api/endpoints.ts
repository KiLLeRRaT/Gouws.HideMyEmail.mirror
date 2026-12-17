import type {
	AliasDto,
	AliasQuery,
	ChangePasswordRequest,
	CreateAliasRequest,
	CreateUserRequest,
	LoginRequest,
	SuggestionDto,
	SyncRequest,
	SyncResultDto,
	UpdateAliasRequest,
	UpdateUserRequest,
	UserDto
} from "../models/api";
import { apiRequest, withQuery } from "./client";

/** SWR cache keys. They are also the GET URLs, so the default fetcher can use them directly. */
export const apiKeys = {
	me: "/api/auth/me",
	providers: "/api/providers",
	users: "/api/users",
	version: "/api/version",
	userDestinations: (id: string) => `/api/users/${encodeURIComponent(id)}/destinations`,
	destinations: (provider: string) => withQuery("/api/destinations", { provider }),
	aliases: (query: AliasQuery = {}) =>
		withQuery("/api/aliases", {
			search: query.search?.trim(),
			domain: query.domain,
			enabled: query.enabled,
			ownerId: query.ownerId
		}),
	suggestion: (domain: string) => withQuery("/api/aliases/suggestion", { domain })
};

/** True for every alias-list key (any filter combination), but not the suggestion key. */
export function isAliasListKey(key: unknown): boolean {
	return typeof key === "string" && (key === "/api/aliases" || key.startsWith("/api/aliases?"));
}

export const authApi = {
	login: (request: LoginRequest) =>
		apiRequest<void>("/api/auth/login", {
			method: "POST",
			body: request,
			suppressUnauthorizedSignal: true
		}),
	logout: () => apiRequest<void>("/api/auth/logout", { method: "POST" }),
	me: () => apiRequest<UserDto>(apiKeys.me, { suppressUnauthorizedSignal: true }),
	changePassword: (request: ChangePasswordRequest) =>
		apiRequest<void>("/api/auth/change-password", { method: "POST", body: request })
};

export const aliasApi = {
	create: (request: CreateAliasRequest) =>
		apiRequest<AliasDto>("/api/aliases", { method: "POST", body: request }),
	update: (id: number, request: UpdateAliasRequest) =>
		apiRequest<AliasDto>(`/api/aliases/${id}`, { method: "PATCH", body: request }),
	remove: (id: number) => apiRequest<void>(`/api/aliases/${id}`, { method: "DELETE" }),
	suggestion: (domain: string) => apiRequest<SuggestionDto>(apiKeys.suggestion(domain))
};

export const userApi = {
	create: (request: CreateUserRequest) =>
		apiRequest<UserDto>("/api/users", { method: "POST", body: request }),
	update: (id: string, request: UpdateUserRequest) =>
		apiRequest<UserDto>(`/api/users/${encodeURIComponent(id)}`, {
			method: "PATCH",
			body: request
		}),
	remove: (id: string) =>
		apiRequest<void>(`/api/users/${encodeURIComponent(id)}`, { method: "DELETE" })
};

export const syncApi = {
	run: (request: SyncRequest = {}) =>
		apiRequest<SyncResultDto>("/api/sync", { method: "POST", body: request })
};
