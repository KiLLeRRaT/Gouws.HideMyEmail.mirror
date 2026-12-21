import { expect, test, type Page } from "@playwright/test";
import { SEEDED_ALIASES, adminState } from "./support/env";

// Runs in its own project, before every other alias spec, so the first sync of this server
// process is the one that imports the Fake provider's seeded rules.
test.use({ storageState: adminState() });

function summaryValue(page: Page, label: string) {
	return page.getByTestId("sync-summary").locator(`dt:text-is("${label}") + dd`);
}

async function runSync(page: Page) {
	await page.getByRole("button", { name: "Sync from provider" }).click();
	const dialog = page.getByRole("dialog", { name: "Sync complete" });
	await expect(dialog).toBeVisible();
	return dialog;
}

test.describe.serial("sync from provider", () => {
	test("first sync imports the two seeded rules and skips the drop rule", async ({ page }) => {
		await page.goto("/");
		await expect(page.getByRole("heading", { name: "Aliases", level: 1 })).toBeVisible();

		const dialog = await runSync(page);
		await expect(summaryValue(page, "Imported")).toHaveText("2");
		await expect(summaryValue(page, "Updated")).toHaveText("0");
		await expect(summaryValue(page, "Unchanged")).toHaveText("0");
		await expect(summaryValue(page, "Skipped")).toHaveText("1");
		await expect(summaryValue(page, "Missing at provider")).toHaveText("0");
		await dialog.getByRole("button", { name: "Close" }).click();
		await expect(dialog).toBeHidden();

		const table = page.getByRole("table", { name: "Aliases" });
		for (const address of SEEDED_ALIASES) {
			const row = table.getByRole("row").filter({ hasText: address });
			await expect(row).toHaveCount(1);
			await expect(row.getByText("admin@example.test", { exact: true })).toBeVisible();
			// Source isn't in the list; it's in the alias's detail dialog.
			await row.getByRole("button", { name: `Edit ${address}` }).click();
			const detail = page.getByRole("dialog", { name: address });
			await expect(detail.locator('dt:text-is("Source") + dd')).toHaveText("Imported");
			await detail.getByRole("button", { name: "Cancel" }).click();
			await expect(detail).toBeHidden();
		}
		await expect(page.getByRole("status").filter({ hasText: "aliases" })).toHaveText("2 aliases");
	});

	test("second sync reports everything unchanged", async ({ page }) => {
		await page.goto("/");
		await runSync(page);
		await expect(summaryValue(page, "Imported")).toHaveText("0");
		await expect(summaryValue(page, "Unchanged")).toHaveText("2");
		await expect(summaryValue(page, "Skipped")).toHaveText("1");
		await expect(summaryValue(page, "Missing at provider")).toHaveText("0");
	});
});
