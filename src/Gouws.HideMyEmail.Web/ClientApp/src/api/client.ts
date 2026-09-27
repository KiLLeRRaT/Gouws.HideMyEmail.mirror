import type { ProblemDetails } from "../models/api";

/** Thrown for any non-2xx response. `problem` is the parsed ProblemDetails body, when there is one. */
export class ApiError extends Error {
	readonly status: number;
	readonly problem: ProblemDetails | null;

	constructor(status: number, problem: ProblemDetails | null, fallbackMessage: string) {
		super(problem?.detail || problem?.title || fallbackMessage);
		this.name = "ApiError";
		this.status = status;
		this.problem = problem;
	}
}

/** A 401: the session is missing or expired (or, on login, the credentials were rejected). */
export class UnauthorizedError extends ApiError {
	constructor(problem: ProblemDetails | null) {
		super(401, problem, "You need to sign in.");
		this.name = "UnauthorizedError";
	}
}

export function isApiError(error: unknown, status?: number): error is ApiError {
	return error instanceof ApiError && (status === undefined || error.status === status);
}

type UnauthorizedListener = () => void;
const unauthorizedListeners = new Set<UnauthorizedListener>();

/**
 * Subscribe to "a request came back 401". The auth provider uses this to drop to the login page
 * whenever the session expires mid-use. Returns an unsubscribe function.
 */
export function onUnauthorized(listener: UnauthorizedListener): () => void {
	unauthorizedListeners.add(listener);
	return () => {
		unauthorizedListeners.delete(listener);
	};
}

export interface RequestOptions {
	method?: "GET" | "POST" | "PATCH" | "PUT" | "DELETE";
	body?: unknown;
	/**
	 * Don't broadcast a 401 to `onUnauthorized` listeners. For login (a 401 there means bad
	 * credentials, not an expired session) and the boot-time `me` probe.
	 */
	suppressUnauthorizedSignal?: boolean;
	signal?: AbortSignal;
}

async function readBody(response: Response): Promise<unknown> {
	if (response.status === 204) {
		return undefined;
	}
	const text = await response.text();
	if (!text) {
		return undefined;
	}
	const contentType = response.headers.get("content-type") ?? "";
	if (contentType.includes("json")) {
		try {
			return JSON.parse(text);
		} catch {
			return undefined;
		}
	}
	return text;
}

function asProblem(body: unknown): ProblemDetails | null {
	if (body && typeof body === "object" && !Array.isArray(body)) {
		return body as ProblemDetails;
	}
	if (typeof body === "string" && body.trim()) {
		return { detail: body.trim() };
	}
	return null;
}

export async function apiRequest<T>(path: string, options: RequestOptions = {}): Promise<T> {
	const { method = "GET", body, suppressUnauthorizedSignal = false, signal } = options;
	// The server rejects state-changing /api calls without X-Requested-With (a CSRF guard: a
	// cross-site form post can't set custom headers). Sent on every request for simplicity.
	const headers: Record<string, string> = {
		Accept: "application/json",
		"X-Requested-With": "fetch"
	};
	const init: RequestInit = { method, headers, credentials: "same-origin", signal };
	if (body !== undefined) {
		headers["Content-Type"] = "application/json";
		init.body = JSON.stringify(body);
	}

	let response: Response;
	try {
		response = await fetch(path, init);
	} catch (error) {
		if (error instanceof DOMException && error.name === "AbortError") {
			throw error;
		}
		throw new ApiError(0, null, "Couldn't reach the server. Check your connection and try again.");
	}

	const parsed = await readBody(response);

	if (response.ok) {
		return parsed as T;
	}

	const problem = asProblem(parsed);
	if (response.status === 401) {
		if (!suppressUnauthorizedSignal) {
			unauthorizedListeners.forEach((listener) => listener());
		}
		throw new UnauthorizedError(problem);
	}
	throw new ApiError(
		response.status,
		problem,
		`Request failed (${response.status} ${response.statusText || "error"}).`
	);
}

/** Build `path?a=b` from defined, non-empty params (in insertion order). */
export function withQuery(
	path: string,
	params: Record<string, string | number | boolean | undefined | null>
): string {
	const search = new URLSearchParams();
	Object.entries(params).forEach(([key, value]) => {
		if (value !== undefined && value !== null && value !== "") {
			search.append(key, String(value));
		}
	});
	const query = search.toString();
	return query ? `${path}?${query}` : path;
}
