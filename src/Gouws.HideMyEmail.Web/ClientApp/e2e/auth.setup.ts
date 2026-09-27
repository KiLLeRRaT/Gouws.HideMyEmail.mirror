import { expect, test as setup } from "@playwright/test";
import { ADMIN, CSRF_HEADERS, USER, adminState, userState } from "./support/env";

// Login is rate-limited to 10/min per IP, so sessions are created once here and reused through
// storageState. Only the login spec signs in through the UI.

setup("create admin session", async ({ playwright, baseURL }) => {
	const api = await playwright.request.newContext({ baseURL });
	const login = await api.post("/api/auth/login", { data: ADMIN, headers: CSRF_HEADERS });
	expect(login.status()).toBe(204);
	await api.storageState({ path: adminState() });
	await api.dispose();
});

setup("create non-admin user and session", async ({ playwright, baseURL }) => {
	const admin = await playwright.request.newContext({ baseURL, storageState: adminState() });
	const created = await admin.post("/api/users", {
		data: {
			email: USER.email,
			displayName: USER.displayName,
			password: USER.password,
			isAdmin: false
		},
		headers: CSRF_HEADERS
	});
	expect(created.status(), await created.text()).toBe(201);
	await admin.dispose();

	const user = await playwright.request.newContext({ baseURL });
	const login = await user.post("/api/auth/login", {
		data: { email: USER.email, password: USER.password },
		headers: CSRF_HEADERS
	});
	expect(login.status()).toBe(204);
	const me = await user.get("/api/auth/me");
	expect(await me.json()).toMatchObject({ email: USER.email, isAdmin: false });
	await user.storageState({ path: userState() });
	await user.dispose();
});
