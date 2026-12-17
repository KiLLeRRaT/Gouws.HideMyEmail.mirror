import { expect, test, type APIResponse } from "@playwright/test";
import {
	ADMIN,
	CSRF_HEADERS,
	SEEDED_ALIASES,
	USER,
	USER_PLUS_EMAIL,
	adminState,
	listAliases,
	userState
} from "./support/env";

// Direct API probes (no UI) with each role's real session cookie.

async function expectProblem(response: APIResponse, status: number) {
	expect(response.status()).toBe(status);
	expect(response.headers()["content-type"]).toMatch(/^application\/problem\+json/);
	const body = await response.text();
	expect(body).not.toMatch(/<html|<!doctype/i);
	expect(JSON.parse(body)).toMatchObject({ status });
}

test.describe("as the non-admin", () => {
	test.use({ storageState: userState() });

	let adminAliasId: number;

	test.beforeAll(async ({ playwright, baseURL }) => {
		const admin = await playwright.request.newContext({ baseURL, storageState: adminState() });
		const seeded = (await listAliases(admin)).find((a) => a.address === SEEDED_ALIASES[0]);
		await admin.dispose();
		expect(seeded, "sync project should have imported the seeded aliases").toBeDefined();
		adminAliasId = (seeded as { id: number }).id;
	});

	test("session really is the non-admin", async ({ request }) => {
		const me = await request.get("/api/auth/me");
		expect(await me.json()).toMatchObject({ email: USER.email, isAdmin: false });
	});

	test("GET another user's alias is 404, not 403", async ({ request }) => {
		await expectProblem(await request.get(`/api/aliases/${adminAliasId}`), 404);
	});

	test("PATCH another user's alias is 404 and changes nothing", async ({
		request,
		playwright,
		baseURL
	}) => {
		const response = await request.patch(`/api/aliases/${adminAliasId}`, {
			data: { label: "pwned", isEnabled: false },
			headers: CSRF_HEADERS
		});
		await expectProblem(response, 404);

		const admin = await playwright.request.newContext({ baseURL, storageState: adminState() });
		const alias = await (await admin.get(`/api/aliases/${adminAliasId}`)).json();
		await admin.dispose();
		expect(alias.label).not.toBe("pwned");
		expect(alias.isEnabled).toBe(true);
	});

	test("DELETE another user's alias is 404 and the alias survives", async ({
		request,
		playwright,
		baseURL
	}) => {
		await expectProblem(
			await request.delete(`/api/aliases/${adminAliasId}`, { headers: CSRF_HEADERS }),
			404
		);

		const admin = await playwright.request.newContext({ baseURL, storageState: adminState() });
		expect((await admin.get(`/api/aliases/${adminAliasId}`)).status()).toBe(200);
		await admin.dispose();
	});

	test("list never includes another user's alias, even with ?ownerId", async ({ request }) => {
		const response = await request.get("/api/aliases?ownerId=anyone");
		expect(response.status()).toBe(200);
		const list = (await response.json()) as { id: number; ownerEmail: string }[];
		expect(list.some((a) => a.id === adminAliasId)).toBe(false);
		expect(list.every((a) => a.ownerEmail === USER.email)).toBe(true);
	});

	test("admin endpoints are 403", async ({ request }) => {
		await expectProblem(await request.get("/api/users"), 403);
		const me = (await (await request.get("/api/auth/me")).json()) as { id: string };
		await expectProblem(await request.get(`/api/users/${me.id}/destinations`), 403);
		await expectProblem(await request.post("/api/sync", { data: {}, headers: CSRF_HEADERS }), 403);
	});

	test("forwarding to someone else's address is 403", async ({ request }) => {
		const response = await request.post("/api/aliases", {
			data: { provider: "Fake", domain: "example.test", forwardTo: "admin@example.test" },
			headers: CSRF_HEADERS
		});
		await expectProblem(response, 403);
	});

	test("destinations only offer the user's own email and its plus addresses", async ({
		request
	}) => {
		const response = await request.get("/api/destinations?provider=Fake");
		const list = (await response.json()) as { email: string; verified: boolean }[];
		expect(list).toHaveLength(2);
		expect(list).toEqual(
			expect.arrayContaining([
				{ email: USER.email, verified: true },
				{ email: USER_PLUS_EMAIL, verified: true }
			])
		);
		// The provider does have the admin's address, so its absence is the filter at work.
		expect(list.map((d) => d.email)).not.toContain(ADMIN.email);
	});

	test("unknown /api path is a 404 problem, never the SPA shell", async ({ request }) => {
		await expectProblem(await request.get("/api/nope"), 404);
	});
});

test.describe("as the admin", () => {
	test.use({ storageState: adminState() });

	test("a state-changing call without X-Requested-With is 400 (CSRF guard)", async ({
		request
	}) => {
		// Admin, so authorization passes and the header check is what rejects it (and the 400
		// means no sync actually ran).
		await expectProblem(await request.post("/api/sync", { data: {} }), 400);
	});
});

test.describe("anonymous", () => {
	test("unknown /api path is a 401 problem, never the SPA shell", async ({
		playwright,
		baseURL
	}) => {
		const anon = await playwright.request.newContext({ baseURL });
		await expectProblem(await anon.get("/api/nope"), 401);
		await expectProblem(await anon.get("/api/aliases"), 401);
		await anon.dispose();
	});

	test("/healthz is anonymous and SPA routes are served index.html", async ({
		playwright,
		baseURL
	}) => {
		const anon = await playwright.request.newContext({ baseURL });
		const health = await anon.get("/healthz");
		expect(health.status()).toBe(200);
		const spa = await anon.get("/users");
		expect(spa.status()).toBe(200);
		expect(spa.headers()["content-type"]).toMatch(/text\/html/);
		await anon.dispose();
	});
});
