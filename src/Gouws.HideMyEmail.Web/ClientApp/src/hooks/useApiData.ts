import useSWR, { useSWRConfig } from "swr";
import { useCallback } from "react";
import { apiKeys, isAliasListKey } from "../api/endpoints";
import type {
	AliasDto,
	AliasQuery,
	DestinationDto,
	ProviderDto,
	SuggestionDto,
	UserDto
} from "../models/api";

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

/**
 * The server's suggested local part for a domain. Never revalidated automatically: the value
 * is random, so a focus refetch would silently replace what the user is looking at. Call
 * `mutate()` to regenerate.
 */
export function useSuggestion(domain: string | null) {
	return useSWR<SuggestionDto>(domain ? apiKeys.suggestion(domain) : null, {
		revalidateOnFocus: false,
		revalidateOnReconnect: false,
		revalidateIfStale: false
	});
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
