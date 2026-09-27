import { useContext } from "react";
import { AuthContext, type AuthContextValue } from "../auth/authContext";
import type { UserDto } from "../models/api";

export function useAuth(): AuthContextValue {
	const value = useContext(AuthContext);
	if (!value) {
		throw new Error("useAuth must be used inside <AuthProvider>.");
	}
	return value;
}

/** The signed-in user. Only valid below the protected layout, which guarantees one exists. */
export function useCurrentUser(): UserDto {
	const { state } = useAuth();
	if (state.status !== "authenticated") {
		throw new Error("useCurrentUser must be used inside an authenticated route.");
	}
	return state.user;
}
