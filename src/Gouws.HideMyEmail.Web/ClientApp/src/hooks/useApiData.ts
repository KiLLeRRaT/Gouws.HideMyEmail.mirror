import useSWR, { useSWRConfig } from "swr";
import { useCallback, useState } from "react";
import { apiRequest } from "../api/client";
import { apiKeys, isAliasListKey } from "../api/endpoints";
import type {
	AliasDto,
	AliasQuery,
	DestinationDto,
	ProviderDto,
	SuggestionDto,
	UserDto,
	VersionDto
} from "../models/api";

/**
 * Authenticated, so mount it only inside the signed-in shell. Fetched once: the build can't change
 * under a running tab, so focus/reconnect refetches would be wasted requests.
 */
export function useVersion() {
	return useSWR<VersionDto>(apiKeys.version, {
		revalidateOnFocus: false,
		revalidateOnReconnect: false,
		revalidateIfStale: false
	});
}

export function useProviders() {
	return useSWR<ProviderDto[]>(apiKeys.providers);
}

/** Pass `null` to skip fetching (e.g. before a provider is chosen). */
export function useDestinations(provider: string | null) {
	return useSWR<DestinationDto[]>(provider ? apiKeys.destinations(provider) : null);
}

export function useAliases(query: AliasQuery) {
	return useSWR<AliasDto[]>(apiKeys.aliases(query), { keepPreviousData: true });
}

/** Admin-only endpoint: pass `enabled: false` for non-admins so it is never requested. */
export function useUsers(enabled: boolean) {
	return useSWR<UserDto[]>(enabled ? apiKeys.users : null);
}

/** Admin-only: the addresses that user may forward to, so may have as their default. */
export function useUserDestinations(userId: string) {
	return useSWR<DestinationDto[]>(apiKeys.userDestinations(userId));
}

let suggestionSessions = 0;
const fetchSuggestion = ([url]: readonly [string, number]) => apiRequest<SuggestionDto>(url);

/**
 * The server's suggested local part for a domain. Never revalidated automatically: the value
 * is random, so a focus refetch would silently replace what the user is looking at. Call
 * `mutate()` to regenerate.
 *
 * The cache key carries a per-mount session, so every mount fetches a new suggestion. A shared
 * key would hand a reopened create dialog the suggestion it just used, which then fails with a
 * 409. Within one mount the value stays cached, e.g. when switching domains back and forth.
 */
export function useSuggestion(domain: string | null) {
	const [session] = useState(() => ++suggestionSessions);
	return useSWR<SuggestionDto, unknown, readonly [string, number] | null>(
		domain ? [apiKeys.suggestion(domain), session] : null,
		fetchSuggestion,
		{
			revalidateOnFocus: false,
			revalidateOnReconnect: false,
			revalidateIfStale: false
		}
	);
}

/** Revalidate every mounted alias list, whatever its filters. */
export function useRefreshAliases() {
	const { mutate } = useSWRConfig();
	return useCallback(() => mutate(isAliasListKey), [mutate]);
}

export function useRefreshUsers() {
	const { mutate } = useSWRConfig();
	return useCallback(() => mutate(apiKeys.users), [mutate]);
}

/**
 * The signed-in user is cached separately from the users list and isn't refetched after an edit,
 * so an admin who edits themselves must write the saved result back. A no-op for anyone else.
 */
export function useUpdateCurrentUser() {
	const { mutate } = useSWRConfig();
	return useCallback(
		(updated: UserDto) =>
			mutate<UserDto | null>(
				apiKeys.me,
				(current) => (current?.id === updated.id ? updated : current),
				{ revalidate: false }
			),
		[mutate]
	);
}
