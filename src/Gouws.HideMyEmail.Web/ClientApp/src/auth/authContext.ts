import { createContext } from "react";
import type { LoginRequest, UserDto } from "../models/api";

export type AuthState =
	| { status: "loading" }
	| { status: "error"; error: unknown; retry: () => void }
	| { status: "unauthenticated" }
	| { status: "authenticated"; user: UserDto };

export interface AuthContextValue {
	state: AuthState;
	login: (request: LoginRequest) => Promise<void>;
	logout: () => Promise<void>;
}

export const AuthContext = createContext<AuthContextValue | null>(null);
