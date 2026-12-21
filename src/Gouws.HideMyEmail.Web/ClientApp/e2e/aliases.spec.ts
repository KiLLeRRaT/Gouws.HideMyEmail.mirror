import { expect, test, type Page } from "@playwright/test";
import {
	CSRF_HEADERS,
	SEEDED_ALIASES,
	USER,
	adminState,
	listAliases,
	uniqueLocalPart
} from "./support/env";

test.use({ storageState: adminState() });

// DEV is plain http on a non-localhost host, which is not a secure context, so the real
// navigator.clipboard is undefined there. Stub it so the copy button's success path is testable
// and the copied text can be asserted.
async function stubClipboard(page: Page) {
	await page.addInitScript(() => {
		const w = window as unknown as { __copied?: string };
		Object.defineProperty(navigator, "clipboard", {
			configurable: true,
			value: {
				writeText: async (text: string) => {
					w.__copied = text;
				}
			}
		});
	});
}

async function openCreateDialog(page: Page) {
	await page.goto("/");
	await page.getByRole("button", { name: "Create new address" }).click();
	const dialog = page.getByRole("dialog", { name: "Create new address" });
	const address = dialog.getByRole("textbox", { name: "Address" });
	// The server suggestion is prefilled once it arrives.
	await expect(address).toHaveValue(/^[a-z0-9._-]{3,64}$/);
	return { dialog, address };
}

function snackbar(page: Page, text: string) {
	return page.getByRole("alert").filter({ hasText: text });
}

test.describe("create address dialog", () => {
	test("prefills a suggestion and regenerate replaces it", async ({ page }) => {
		const { dialog, address } = await openCreateDialog(page);
		const first = await address.inputValue();

		await dialog.getByRole("button", { name: "Suggest another address" }).click();
		await expect(address).not.toHaveValue(first);
		await expect(address).toHaveValue(/^[a-z0-9._-]{3,64}$/);
		await expect(dialog.getByRole("combobox", { name: /Forward to/ })).toContainText("@");
	});

	test("an invalid local part is rejected client-side without calling the API", async ({
		page
	}) => {
		const { dialog, address } = await openCreateDialog(page);
		let posted = 0;
		page.on("request", (r) => {
			if (r.method() === "POST" && r.url().endsWith("/api/aliases")) {
				posted++;
			}
		});

		await address.fill("bad local!");
		await dialog.getByRole("button", { name: "Create address" }).click();

		await expect(dialog.getByText(/Use only lower-case letters, numbers, dots/)).toBeVisible();
		await expect(address).toHaveAttribute("aria-invalid", "true");
		await expect(dialog).toBeVisible();
		expect(posted).toBe(0);
	});

	test("a duplicate local part shows the already-exists message", async ({ page }) => {
		const { dialog, address } = await openCreateDialog(page);
		const existing = (SEEDED_ALIASES[1] as string).split("@")[0] as string;

		await address.fill(existing);
		const [response] = await Promise.all([
			page.waitForResponse(
				(r) => r.request().method() === "POST" && r.url().endsWith("/api/aliases")
			),
			dialog.getByRole("button", { name: "Create address" }).click()
		]);
		expect(response.status()).toBe(409);
		await expect(
			dialog.getByText("That address already exists. Choose another or regenerate.")
		).toBeVisible();
		await expect(dialog).toBeVisible();
	});

	test("creates two suggested addresses in a row without reloading", async ({ page }) => {
		const created: string[] = [];
		const { dialog, address } = await openCreateDialog(page);
		const pattern = /^[a-z0-9._-]{3,64}$/;

		for (const label of ["E2E back-to-back 1", "E2E back-to-back 2"]) {
			if (created.length > 0) {
				// Reopen on the same page: the form must be fresh, with a new suggestion.
				await page.getByRole("button", { name: "Create new address" }).click();
				await expect(address).toHaveValue(pattern);
				await expect(address).not.toHaveValue(created[0] as string);
				await expect(dialog.getByRole("textbox", { name: "Label" })).toHaveValue("");
				await expect(dialog.getByRole("textbox", { name: "Note" })).toHaveValue("");
			}
			const localPart = await address.inputValue();
			await dialog.getByRole("textbox", { name: "Label" }).fill(label);
			const [response] = await Promise.all([
				page.waitForResponse(
					(r) => r.request().method() === "POST" && r.url().endsWith("/api/aliases")
				),
				dialog.getByRole("button", { name: "Create address" }).click()
			]);
			expect(response.status()).toBe(201);
			await expect(dialog).toBeHidden();
			await expect(snackbar(page, `Created ${localPart}@example.test`)).toBeVisible();
			created.push(localPart);
		}

		expect(created[1]).not.toBe(created[0]);
		const all = await listAliases(page.request);
		for (const localPart of created) {
			const alias = all.find((a) => a.address === `${localPart}@example.test`);
			expect(alias, `${localPart} should exist`).toBeDefined();
			const removed = await page.request.delete(`/api/aliases/${alias?.id}`, {
				headers: CSRF_HEADERS
			});
			expect(removed.status()).toBe(204);
		}
	});
});

test.describe.serial("alias lifecycle", () => {
	const localPart = uniqueLocalPart("e2e.life");
	const address = `${localPart}@example.test`;

	test("create appears in the list, and its details show it as Created", async ({ page }) => {
		const { dialog, address: field } = await openCreateDialog(page);
		await field.fill(localPart);
		await dialog.getByRole("textbox", { name: "Label" }).fill("E2E lifecycle");
		await dialog.getByRole("button", { name: "Create address" }).click();

		await expect(dialog).toBeHidden();
		await expect(snackbar(page, `Created ${address}`)).toBeVisible();
		const row = page.getByRole("table", { name: "Aliases" }).getByRole("row").filter({
			hasText: address
		});
		await expect(row).toHaveCount(1);
		await expect(row.getByText("E2E lifecycle")).toBeVisible();
		await expect(
			row.getByRole("switch", { name: `Forwarding enabled for ${address}` })
		).toBeChecked();

		await row.getByRole("button", { name: `Edit ${address}` }).click();
		const detail = page.getByRole("dialog", { name: address });
		await expect(detail.locator('dt:text-is("Source") + dd')).toHaveText("Created");
		await detail.getByRole("button", { name: "Cancel" }).click();
		await expect(detail).toBeHidden();
	});

	test("toggle disables forwarding and persists", async ({ page }) => {
		await page.goto("/");
		const toggle = page.getByRole("switch", { name: `Forwarding enabled for ${address}` });
		await expect(toggle).toBeChecked();
		await toggle.click();

		await expect(snackbar(page, `${address} disabled.`)).toBeVisible();
		await expect(toggle).not.toBeChecked();
		const alias = (await listAliases(page.request)).find((a) => a.address === address);
		expect(alias).toMatchObject({ isEnabled: false });

		await page.reload();
		await expect(
			page.getByRole("switch", { name: `Forwarding enabled for ${address}` })
		).not.toBeChecked();
	});

	test("edit label and note persists", async ({ page }) => {
		await page.goto("/");
		await page.getByRole("button", { name: `Edit ${address}` }).click();
		const dialog = page.getByRole("dialog", { name: address });
		await dialog.getByRole("textbox", { name: "Label" }).fill("Edited by e2e");
		await dialog.getByRole("textbox", { name: "Note" }).fill("Private note from e2e");
		await dialog.getByRole("button", { name: "Save" }).click();

		await expect(dialog).toBeHidden();
		await expect(snackbar(page, `Saved ${address}.`)).toBeVisible();
		await expect(
			page.getByRole("row").filter({ hasText: address }).getByText("Edited by e2e")
		).toBeVisible();

		await page.reload();
		await page.getByRole("button", { name: `Edit ${address}` }).click();
		const reopened = page.getByRole("dialog", { name: address });
		await expect(reopened.getByRole("textbox", { name: "Label" })).toHaveValue("Edited by e2e");
		await expect(reopened.getByRole("textbox", { name: "Note" })).toHaveValue(
			"Private note from e2e"
		);
	});

	test("copy button copies the address and confirms", async ({ page }) => {
		await stubClipboard(page);
		await page.goto("/");
		await page
			.getByRole("button", { name: `Copy ${address}` })
			.first()
			.click();

		await expect(snackbar(page, `Copied ${address} to the clipboard.`)).toBeVisible();
		expect(await page.evaluate(() => (window as unknown as { __copied?: string }).__copied)).toBe(
			address
		);
	});

	test("delete asks for confirmation, then removes the alias", async ({ page }) => {
		await page.goto("/");
		await page.getByRole("button", { name: `Edit ${address}` }).click();
		const dialog = page.getByRole("dialog", { name: address });
		await dialog.getByRole("button", { name: "Delete" }).click();

		const confirm = page.getByRole("dialog", { name: `Delete ${address}?` });
		await expect(confirm).toBeVisible();
		// Cancel first: nothing is deleted.
		await confirm.getByRole("button", { name: "Cancel" }).click();
		await expect(confirm).toBeHidden();
		expect((await listAliases(page.request)).some((a) => a.address === address)).toBe(true);

		await dialog.getByRole("button", { name: "Delete" }).click();
		await confirm.getByRole("button", { name: "Delete" }).click();
		await expect(snackbar(page, `Deleted ${address}.`)).toBeVisible();
		await expect(page.getByRole("row").filter({ hasText: address })).toHaveCount(0);
		expect((await listAliases(page.request)).some((a) => a.address === address)).toBe(false);
	});
});

test.describe("owner filter", () => {
	let createdId: number | undefined;

	// Through the API, so the alias is removed even when the test fails half-way.
	test.afterEach(async ({ request }) => {
		if (createdId !== undefined) {
			const removed = await request.delete(`/api/aliases/${createdId}`, {
				headers: CSRF_HEADERS
			});
			expect(removed.status()).toBe(204);
			createdId = undefined;
		}
	});

	test("an admin sees only their own aliases until choosing All owners", async ({ page }) => {
		const users = (await (await page.request.get("/api/users")).json()) as {
			id: string;
			email: string;
		}[];
		const owner = users.find((u) => u.email === USER.email);
		expect(owner).toBeDefined();
		const localPart = uniqueLocalPart("e2e.owner");
		const address = `${localPart}@example.test`;
		const created = await page.request.post("/api/aliases", {
			data: { localPart, domain: "example.test", forwardTo: USER.email, ownerId: owner?.id },
			headers: CSRF_HEADERS
		});
		expect(created.status()).toBe(201);
		createdId = ((await created.json()) as { id: number }).id;

		await page.goto("/");
		const ownerSelect = page.getByRole("combobox", { name: "Owner" });
		await expect(ownerSelect).toHaveText("Administrator");
		// Loaded, and the default doesn't count as a filter.
		await expect(page.getByRole("status").filter({ hasText: "alias" })).toHaveText(
			/^\d+ alias(es)?$/
		);
		const row = page.getByRole("table", { name: "Aliases" }).getByRole("row").filter({
			hasText: address
		});
		await expect(row).toHaveCount(0);

		await ownerSelect.click();
		await page.getByRole("option", { name: "All owners" }).click();
		await expect(page).toHaveURL(/ownerId=all/);
		await expect(row).toHaveCount(1);
		await expect(row).toContainText(USER.email);
	});
});
