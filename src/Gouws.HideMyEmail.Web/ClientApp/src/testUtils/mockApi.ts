/**
 * A tiny in-test HTTP backend: replaces global `fetch`, routes by method + pathname, and records
 * every request. Tests mock the network, never the hooks, so the real API client, SWR config and
 * error parsing all run.
 */

export interface RecordedRequest {
	method: string;
	url: URL;
	path: string;
	body: unknown;
	headers: Record<string, string>;
	credentials: RequestCredentials | undefined;
}

export interface MockReply {
	status?: number;
	body?: unknown;
	/** Defaults to application/json (or application/problem+json for >= 400). */
	contentType?: string;
}

type Handler = (request: RecordedRequest) => MockReply | Promise<MockReply>;

interface Route {
	method: string;
	path: string | RegExp;
	handler: Handler;
}

export function problem(status: number, title: string, detail?: string, errors?: object) {
	return { status, body: { type: "about:blank", title, status, detail, errors } };
}

function makeResponse(reply: MockReply): Response {
	const status = reply.status ?? 200;
	const text =
		reply.body === undefined
			? ""
			: typeof reply.body === "string"
				? reply.body
				: JSON.stringify(reply.body);
	const contentType =
		reply.contentType ?? (status >= 400 ? "application/problem+json" : "application/json");
	const response = {
		ok: status >= 200 && status < 300,
		status,
		statusText: "",
		headers: {
			get: (name: string) => (name.toLowerCase() === "content-type" && text ? contentType : null)
		},
		text: async () => text,
		json: async () => JSON.parse(text)
	};
	return response as unknown as Response;
}

export interface MockApi {
	/** Register (or override: newest wins) a handler. `path` is matched against the pathname. */
	on: (method: string, path: string | RegExp, reply: MockReply | Handler) => MockApi;
	requests: RecordedRequest[];
	/** Requests matching method + pathname. */
	calls: (method: string, path: string | RegExp) => RecordedRequest[];
}

export function installMockApi(): MockApi {
	const routes: Route[] = [];
	const requests: RecordedRequest[] = [];

	const matches = (
		route: { method: string; path: string | RegExp },
		method: string,
		path: string
	) =>
		route.method === method &&
		(typeof route.path === "string" ? route.path === path : route.path.test(path));

	const fetchMock = jest.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
		const url = new URL(String(input), "http://hidemyemail.test");
		const method = (init?.method ?? "GET").toUpperCase();
		const rawBody = init?.body;
		const request: RecordedRequest = {
			method,
			url,
			path: url.pathname,
			body: typeof rawBody === "string" ? JSON.parse(rawBody) : undefined,
			headers: (init?.headers ?? {}) as Record<string, string>,
			credentials: init?.credentials
		};
		requests.push(request);
		const route = [...routes].reverse().find((r) => matches(r, method, url.pathname));
		if (!route) {
			const message = `mockApi: no handler for ${method} ${url.pathname}${url.search}`;
			// Surface loudly: an unexpected request is a test bug, not a server error.
			console.error(message);
			return makeResponse({ status: 599, body: { title: message } });
		}
		return makeResponse(await route.handler(request));
	});

	global.fetch = fetchMock as unknown as typeof fetch;

	const api: MockApi = {
		on(method, path, reply) {
			const handler: Handler = typeof reply === "function" ? reply : () => reply;
			routes.push({ method: method.toUpperCase(), path, handler });
			return api;
		},
		requests,
		calls: (method, path) =>
			requests.filter((r) => matches({ method: method.toUpperCase(), path }, r.method, r.path))
	};
	return api;
}
