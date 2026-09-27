import { expect, test } from "@playwright/test";
import { ADMIN, fillLogin, uiLogin } from "./support/env";

// Fresh, anonymous context: these tests exercise the real sign-in form. Keep the number of
// logins low; POST /api/auth/login allows 10 per minute per IP.

test("wrong password shows a generic error and stays on /login", async ({ page }) => {
	await uiLogin(page, ADMIN.email, "definitely-not-the-password");

	const alert = page.getByRole("alert");
	await expect(alert).toHaveText(
		"Incorrect email or password. After several failed attempts the account is locked for 15 minutes."
	);
	await expect(page).toHaveURL(/\/login$/);
});

test("unknown email gets the same generic error (no account enumeration)", async ({ page }) => {
	await uiLogin(page, "nobody@example.test", "definitely-not-the-password");
	await expect(page.getByRole("alert")).toContainText("Incorrect email or password.");
});

test("correct password lands on the aliases page and sign out returns to login", async ({
	page
}) => {
	await uiLogin(page, ADMIN.email, ADMIN.password);

	await expect(page).toHaveURL(/\/$/);
	await expect(page.getByRole("heading", { name: "Aliases", level: 1 })).toBeVisible();
	await expect(page.getByRole("navigation", { name: "Main" })).toContainText("Users");

	await page.getByRole("button", { name: "Account menu for Administrator" }).click();
	await page.getByRole("menuitem", { name: "Sign out" }).click();
	await expect(page).toHaveURL(/\/login$/);
	const me = await page.request.get("/api/auth/me");
	expect(me.status()).toBe(401);
});

test("deep link while signed out returns to it after sign-in", async ({ page }) => {
	await page.goto("/users");
	await expect(page).toHaveURL(/\/login$/);
	await fillLogin(page, ADMIN.email, ADMIN.password);
	await expect(page).toHaveURL(/\/users$/);
	await expect(page.getByRole("heading", { name: "Users", level: 1 })).toBeVisible();
});
