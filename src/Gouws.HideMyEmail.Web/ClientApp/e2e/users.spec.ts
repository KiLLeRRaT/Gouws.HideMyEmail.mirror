import { expect, test } from "@playwright/test";
import {
	ADMIN,
	CSRF_HEADERS,
	USER,
	USER_PLUS_EMAIL,
	adminState,
	passwordField
} from "./support/env";

test.use({ storageState: adminState() });

test("deep-link refresh on /users renders the Users page", async ({ page }) => {
	await page.goto("/users");
	await expect(page.getByRole("heading", { name: "Users", level: 1 })).toBeVisible();
	await page.reload();
	await expect(page.getByRole("heading", { name: "Users", level: 1 })).toBeVisible();
	const table = page.getByRole("table", { name: "Users" });
	await expect(table.getByRole("row").filter({ hasText: ADMIN.email })).toContainText("(you)");
	await expect(table.getByRole("row").filter({ hasText: USER.email })).toContainText("User");
});

test.describe("default forward to", () => {
	// Through the API, so the shared non-admin is restored even when the test fails half-way.
	test.afterEach(async ({ request }) => {
		const users = (await (await request.get("/api/users")).json()) as {
			id: string;
			email: string;
		}[];
		const target = users.find((u) => u.email === USER.email);
		expect(target).toBeDefined();
		const response = await request.patch(`/api/users/${target?.id}`, {
			data: { defaultForwardTo: "" },
			headers: CSRF_HEADERS
		});
		expect(response.status()).toBe(200);
	});

	test("the default an admin sets is preselected when creating for that owner", async ({
		page
	}) => {
		await page.goto("/users");
		await page.getByRole("button", { name: `Edit user ${USER.email}` }).click();
		const edit = page.getByRole("dialog", { name: `Edit ${USER.email}` });
		const defaultForwardTo = edit.getByRole("combobox", { name: "Default forward to" });
		await expect(defaultForwardTo).toHaveText("None");
		await defaultForwardTo.click();
		const options = page.getByRole("listbox").getByRole("option");
		await expect(options.filter({ hasText: ADMIN.email })).toHaveCount(0);
		await options.filter({ hasText: USER_PLUS_EMAIL }).click();
		await edit.getByRole("button", { name: "Save" }).click();
		await expect(edit).toBeHidden();

		await page.getByRole("link", { name: "Aliases" }).click();
		await page.getByRole("button", { name: "Create new address" }).click();
		const create = page.getByRole("dialog", { name: "Create new address" });
		const forwardTo = create.getByRole("combobox", { name: /Forward to/ });
		await expect(forwardTo).toHaveText(ADMIN.email);
		await create.getByRole("combobox", { name: "Owner" }).click();
		await page.getByRole("option").filter({ hasText: USER.email }).click();
		await expect(forwardTo).toHaveText(USER_PLUS_EMAIL);
	});
});

test.describe.serial("user administration", () => {
	const email = `ui.user.${Date.now().toString(36)}@example.test`;

	test("admin adds a non-admin user through the dialog", async ({ page }) => {
		await page.goto("/users");
		await page.getByRole("button", { name: "Add user" }).click();
		const dialog = page.getByRole("dialog", { name: "Add user" });
		await dialog.getByRole("textbox", { name: "Email" }).fill(email);
		await dialog.getByRole("textbox", { name: "Display name" }).fill("UI Person");
		await passwordField(dialog).fill("Ui-User-Passw0rd!");
		await expect(dialog.getByRole("switch", { name: "Administrator" })).not.toBeChecked();
		await dialog.getByRole("button", { name: "Add user" }).click();

		await expect(dialog).toBeHidden();
		await expect(page.getByRole("alert").filter({ hasText: `Added ${email}.` })).toBeVisible();
		const row = page.getByRole("table", { name: "Users" }).getByRole("row").filter({
			hasText: email
		});
		await expect(row).toContainText("UI Person");
		await expect(row.getByText("User", { exact: true })).toBeVisible();
	});

	test("a too-short password is rejected client-side", async ({ page }) => {
		await page.goto("/users");
		await page.getByRole("button", { name: "Add user" }).click();
		const dialog = page.getByRole("dialog", { name: "Add user" });
		await dialog.getByRole("textbox", { name: "Email" }).fill("short.pw@example.test");
		await passwordField(dialog).fill("short");
		await dialog.getByRole("button", { name: "Add user" }).click();
		await expect(passwordField(dialog)).toHaveAttribute("aria-invalid", "true");
		await expect(dialog).toBeVisible();
	});

	test("admin edits the display name", async ({ page }) => {
		await page.goto("/users");
		await page.getByRole("button", { name: `Edit user ${email}` }).click();
		const dialog = page.getByRole("dialog", { name: `Edit ${email}` });
		await dialog.getByRole("textbox", { name: "Display name" }).fill("Renamed Person");
		await dialog.getByRole("button", { name: "Save" }).click();
		await expect(dialog).toBeHidden();
		await expect(
			page.getByRole("row").filter({ hasText: email }).getByText("Renamed Person")
		).toBeVisible();
	});

	test("admin deletes a user who owns no aliases", async ({ page }) => {
		await page.goto("/users");
		await page.getByRole("button", { name: `Delete user ${email}` }).click();
		const confirm = page.getByRole("dialog", { name: `Delete ${email}?` });
		await confirm.getByRole("button", { name: "Delete" }).click();
		await expect(page.getByRole("alert").filter({ hasText: `Deleted ${email}.` })).toBeVisible();
		await expect(page.getByRole("row").filter({ hasText: email })).toHaveCount(0);
	});

	test("deleting yourself is refused with an explanation", async ({ page }) => {
		await page.goto("/users");
		await page.getByRole("button", { name: `Delete user ${ADMIN.email}` }).click();
		const confirm = page.getByRole("dialog", { name: `Delete ${ADMIN.email}?` });
		await confirm.getByRole("button", { name: "Delete" }).click();
		await expect(confirm.getByRole("alert")).toBeVisible();
		await confirm.getByRole("button", { name: "Cancel" }).click();
		await expect(page.getByRole("row").filter({ hasText: ADMIN.email })).toHaveCount(1);
	});
});
