import { installMockApi, problem } from "../testUtils/mockApi";
import { ApiError, apiRequest, onUnauthorized, UnauthorizedError, withQuery } from "./client";
import { apiKeys, authApi, isAliasListKey } from "./endpoints";
import { errorMessage, splitValidationErrors } from "./problem";

describe("apiRequest", () => {
	it("sends JSON with same-origin credentials and parses the JSON reply", async () => {
		const api = installMockApi().on("POST", "/api/aliases", { status: 201, body: { id: 7 } });

		const result = await apiRequest<{ id: number }>("/api/aliases", {
			method: "POST",
			body: { domain: "example.test" }
		});

		expect(result).toEqual({ id: 7 });
		const [request] = api.requests;
		expect(request?.credentials).toBe("same-origin");
		expect(request?.headers["Content-Type"]).toBe("application/json");
		expect(request?.headers.Accept).toBe("application/json");
		expect(request?.body).toEqual({ domain: "example.test" });
	});

	it.each(["GET", "POST", "PATCH", "PUT", "DELETE"] as const)(
		"sends X-Requested-With: fetch on a %s (server CSRF guard)",
		async (method) => {
			const api = installMockApi().on(method, "/api/x", { status: 204 });
			await apiRequest("/api/x", { method, body: method === "GET" ? undefined : {} });
			expect(api.requests[0]?.headers["X-Requested-With"]).toBe("fetch");
		}
	);

	it("omits Content-Type and body for a GET", async () => {
		const api = installMockApi().on("GET", "/api/providers", { body: [] });
		await apiRequest("/api/providers");
		expect(api.requests[0]?.headers["Content-Type"]).toBeUndefined();
		expect(api.requests[0]?.body).toBeUndefined();
	});

	it("returns undefined for 204 No Content", async () => {
		installMockApi().on("DELETE", "/api/aliases/3", { status: 204 });
		await expect(apiRequest("/api/aliases/3", { method: "DELETE" })).resolves.toBeUndefined();
	});

	it("throws ApiError carrying the parsed ProblemDetails", async () => {
		installMockApi().on(
			"POST",
			"/api/aliases",
			problem(400, "One or more validation errors occurred.", undefined, {
				LocalPart: ["Local part is invalid."]
			})
		);

		const error = await apiRequest("/api/aliases", { method: "POST", body: {} }).catch(
			(e: unknown) => e
		);

		expect(error).toBeInstanceOf(ApiError);
		const apiError = error as ApiError;
		expect(apiError.status).toBe(400);
		expect(apiError.problem?.title).toBe("One or more validation errors occurred.");
		expect(splitValidationErrors(apiError, ["localPart"] as const).fields.localPart).toBe(
			"Local part is invalid."
		);
	});

	it("uses the ProblemDetails detail as the message", async () => {
		installMockApi().on("POST", "/api/sync", problem(502, "Provider error", "Cloudflare said no"));
		const error = await apiRequest("/api/sync", { method: "POST" }).catch((e: unknown) => e);
		expect((error as ApiError).message).toBe("Cloudflare said no");
		expect(errorMessage(error)).toBe("Provider error: Cloudflare said no");
	});

	it("tolerates an error with no body", async () => {
		installMockApi().on("GET", "/api/aliases/9", { status: 404 });
		const error = (await apiRequest("/api/aliases/9").catch((e: unknown) => e)) as ApiError;
		expect(error.status).toBe(404);
		expect(error.problem).toBeNull();
		expect(error.message).toMatch(/404/);
	});

	it("maps a network failure to a friendly ApiError with status 0", async () => {
		global.fetch = jest.fn().mockRejectedValue(new TypeError("Failed to fetch"));
		const error = (await apiRequest("/api/providers").catch((e: unknown) => e)) as ApiError;
		expect(error.status).toBe(0);
		expect(error.message).toMatch(/couldn't reach the server/i);
	});

	describe("401 handling", () => {
		it("throws UnauthorizedError and signals listeners", async () => {
			installMockApi().on("GET", "/api/aliases", problem(401, "Unauthorized"));
			const listener = jest.fn();
			const unsubscribe = onUnauthorized(listener);

			await expect(apiRequest("/api/aliases")).rejects.toBeInstanceOf(UnauthorizedError);
			expect(listener).toHaveBeenCalledTimes(1);

			unsubscribe();
			await expect(apiRequest("/api/aliases")).rejects.toBeInstanceOf(UnauthorizedError);
			expect(listener).toHaveBeenCalledTimes(1);
		});

		it("does not signal for a rejected login (bad credentials, not an expired session)", async () => {
			installMockApi().on("POST", "/api/auth/login", problem(401, "Unauthorized"));
			const listener = jest.fn();
			const unsubscribe = onUnauthorized(listener);

			await expect(authApi.login({ email: "a@b.test", password: "x" })).rejects.toBeInstanceOf(
				UnauthorizedError
			);
			expect(listener).not.toHaveBeenCalled();
			unsubscribe();
		});
	});
});

describe("query helpers", () => {
	it("withQuery drops empty values and encodes the rest", () => {
		expect(withQuery("/api/aliases", { search: "a b", domain: "", enabled: false })).toBe(
			"/api/aliases?search=a+b&enabled=false"
		);
		expect(withQuery("/api/aliases", {})).toBe("/api/aliases");
	});

	it("isAliasListKey matches list keys but not the suggestion key", () => {
		expect(isAliasListKey(apiKeys.aliases())).toBe(true);
		expect(isAliasListKey(apiKeys.aliases({ domain: "x.test", ownerId: "u1" }))).toBe(true);
		expect(isAliasListKey(apiKeys.suggestion("x.test"))).toBe(false);
		expect(isAliasListKey(apiKeys.me)).toBe(false);
	});
});
