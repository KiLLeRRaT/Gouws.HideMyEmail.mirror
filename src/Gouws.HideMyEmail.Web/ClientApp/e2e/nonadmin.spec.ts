import { expect, test } from "@playwright/test";
import { SEEDED_ALIASES, USER, USER_PLUS_EMAIL, uniqueLocalPart, userState } from "./support/env";

test.use({ storageState: userState() });

test("non-admin sees only their own aliases and no admin controls", async ({ page }) => {
	await page.goto("/");
	await expect(page.getByRole("heading", { name: "Aliases", level: 1 })).toBeVisible();
	await expect(
		page.getByRole("button", { name: `Account menu for ${USER.displayName}` })
	).toBeVisible();

	await expect(page.getByRole("button", { name: "Create new address" })).toBeVisible();
	await expect(page.getByRole("button", { name: "Sync from provider" })).toHaveCount(0);
	const nav = page.getByRole("navigation", { name: "Main" });
	await expect(nav.getByRole("link", { name: "Aliases" })).toBeVisible();
	await expect(nav.getByRole("link", { name: "Users" })).toHaveCount(0);
	await expect(page.getByRole("combobox", { name: "Owner" })).toHaveCount(0);

	// The admin owns the imported aliases; none of them may be visible here.
	await expect(page.getByRole("status").filter({ hasText: /alias/ })).toBeVisible();
	for (const address of SEEDED_ALIASES) {
		await expect(page.getByText(address)).toHaveCount(0);
	}
});

test("non-admin can only forward to their own addresses, and can create an alias", async ({
	page
}) => {
	const localPart = uniqueLocalPart("e2e.user");
	await page.goto("/");
	await page.getByRole("button", { name: "Create new address" }).click();
	const dialog = page.getByRole("dialog", { name: "Create new address" });
	await expect(dialog.getByRole("combobox", { name: "Owner" })).toHaveCount(0);

	const forwardTo = dialog.getByRole("combobox", { name: /Forward to/ });
	await expect(forwardTo).toContainText(USER.email);
	await forwardTo.click();
	const options = page.getByRole("listbox").getByRole("option");
	await expect(options).toHaveCount(2);
	await expect(options.filter({ hasText: USER_PLUS_EMAIL })).toHaveCount(1);
	await options.filter({ hasText: USER.email }).click();

	await dialog.getByRole("textbox", { name: "Address" }).fill(localPart);
	await dialog.getByRole("button", { name: "Create address" }).click();
	await expect(dialog).toBeHidden();
	const row = page.getByRole("row").filter({ hasText: `${localPart}@example.test` });
	await expect(row).toContainText(USER.email);
});

test("navigating to /users as a non-admin redirects to the aliases page", async ({ page }) => {
	await page.goto("/users");
	await expect(page).toHaveURL(/\/$/);
	await expect(page.getByRole("heading", { name: "Aliases", level: 1 })).toBeVisible();
	await expect(page.getByRole("heading", { name: "Users" })).toHaveCount(0);
});
