import { useCallback, useEffect, useMemo, type ReactNode } from "react";
import useSWR, { useSWRConfig } from "swr";
import { isApiError, onUnauthorized } from "../api/client";
import { apiKeys, authApi } from "../api/endpoints";
import type { LoginRequest, UserDto } from "../models/api";
import { AuthContext, type AuthContextValue, type AuthState } from "./authContext";

/** `null` = the server said 401 (signed out). Any other failure is a real error. */
async function fetchMe(): Promise<UserDto | null> {
	try {
		return await authApi.me();
	} catch (error) {
		if (isApiError(error, 401)) {
			return null;
		}
		throw error;
	}
}

export function AuthProvider({ children }: { children: ReactNode }) {
	const { mutate: globalMutate } = useSWRConfig();
	const me = useSWR<UserDto | null>(apiKeys.me, fetchMe, {
		revalidateOnFocus: false,
		shouldRetryOnError: false
	});
	const { mutate: mutateMe } = me;

	/** Drop every cached API response except `me`, so one user never sees another's data. */
	const clearDataCache = useCallback(
		() => globalMutate((key) => key !== apiKeys.me, undefined, { revalidate: false }),
		[globalMutate]
	);

	// Any 401 from any call means the session is gone: flip to signed-out, which routes to login.
	useEffect(
		() =>
			onUnauthorized(() => {
				void mutateMe(null, { revalidate: false });
			}),
		[mutateMe]
	);

	const login = useCallback(
		async (request: LoginRequest) => {
			await authApi.login(request);
			await clearDataCache();
			await mutateMe();
		},
		[clearDataCache, mutateMe]
	);

	const logout = useCallback(async () => {
		try {
			await authApi.logout();
		} catch {
			// Signing out locally is still right even if the server call failed.
		}
		await clearDataCache();
		await mutateMe(null, { revalidate: false });
	}, [clearDataCache, mutateMe]);

	const state: AuthState = useMemo(() => {
		if (me.data) {
			return { status: "authenticated", user: me.data };
		}
		if (me.data === null) {
			return { status: "unauthenticated" };
		}
		if (me.error) {
			return { status: "error", error: me.error, retry: () => void mutateMe() };
		}
		return { status: "loading" };
	}, [me.data, me.error, mutateMe]);

	const value = useMemo<AuthContextValue>(() => ({ state, login, logout }), [state, login, logout]);

	return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
}
