import path from "node:path";
import { expect, type APIRequestContext, type Locator, type Page } from "@playwright/test";

/** Per-run temp dir created by playwright.config.ts (holds the DB, keys and auth states). */
function runDir(): string {
	const dir = process.env.HME_E2E_DIR;
	if (!dir) {
		throw new Error("HME_E2E_DIR is not set; run the suite through playwright.config.ts.");
	}
	return dir;
}

export const adminState = () => path.join(runDir(), "admin.storage.json");
export const userState = () => path.join(runDir(), "user.storage.json");

/** Seeded by appsettings.Development.json. */
export const ADMIN = { email: "admin@example.test", password: "Dev-Admin-Passw0rd!" };

/**
 * The non-admin. It must be a Fake-provider destination (me@example.test) because non-admins
 * can only forward to their own account email or a plus address of it.
 */
export const USER = {
	email: "me@example.test",
	password: "Regular-User-Passw0rd!",
	displayName: "Regular Me"
};

/** A plus address of the non-admin's, also a verified Fake-provider destination. */
export const USER_PLUS_EMAIL = "me+cfrouting@example.test";

/** The Fake provider pre-seeds these two importable rules (plus one skipped drop rule). */
export const SEEDED_ALIASES = [
	"newsletter.otter.417@example.test",
	"shopping.maple.082@example.test"
];

/**
 * The server rejects POST/PUT/PATCH/DELETE to /api without this header (400; a CSRF guard). The
 * SPA's API client always sends it, so direct API probes must too.
 */
export const CSRF_HEADERS = { "X-Requested-With": "fetch" } as const;

/** Password inputs have no ARIA role, so match the label (case-sensitive: not "Show password"). */
export const passwordField = (scope: Page | Locator) => scope.getByLabel(/^Password/);

export async function fillLogin(page: Page, email: string, password: string) {
	await page.getByRole("textbox", { name: "Email" }).fill(email);
	await passwordField(page).fill(password);
	await page.getByRole("button", { name: "Sign in" }).click();
}

export async function uiLogin(page: Page, email: string, password: string) {
	await page.goto("/login");
	await fillLogin(page, email, password);
}

export interface AliasSummary {
	id: number;
	address: string;
	ownerEmail: string;
}

export async function listAliases(request: APIRequestContext): Promise<AliasSummary[]> {
	const response = await request.get("/api/aliases");
	expect(response.status()).toBe(200);
	return (await response.json()) as AliasSummary[];
}

/** A unique, valid local part so specs never collide with each other or with suggestions. */
export function uniqueLocalPart(prefix: string): string {
	return `${prefix}.${Date.now().toString(36)}${Math.floor(Math.random() * 1000)}`;
}
