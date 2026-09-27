import { expect, test, type Locator, type Page } from "@playwright/test";
import { ADMIN, adminState, uniqueLocalPart } from "./support/env";

// Runs only in the `mobile` project (iPhone 13 descriptor on Chromium; see playwright.config.ts),
// at two iPhone widths. The Fake provider's only domain is example.test.

const TOUCH_TARGET = 44;
const DOMAIN = "example.test";

const widths = [
	{ name: "iPhone SE (375px)", viewport: { width: 375, height: 667 } },
	{ name: "iPhone 13/14/15 (390px)", viewport: { width: 390, height: 664 } }
];

async function expectNoHorizontalOverflow(page: Page) {
	const { scrollWidth, innerWidth } = await page.evaluate(() => ({
		scrollWidth: document.documentElement.scrollWidth,
		innerWidth: window.innerWidth
	}));
	expect(scrollWidth, "document is wider than the viewport").toBeLessThanOrEqual(innerWidth);
}

async function expectFullScreen(page: Page, dialog: Locator) {
	await expect(dialog).toBeVisible();
	// Wait out the open transition before measuring.
	await expect
		.poll(async () => (await dialog.boundingBox())?.y, { message: "dialog settles at the top" })
		.toBeCloseTo(0, 0);
	const box = await dialog.boundingBox();
	const viewport = page.viewportSize();
	expect(box && viewport, "dialog and viewport have a size").toBeTruthy();
	if (box && viewport) {
		expect(box.x).toBeCloseTo(0, 0);
		expect(box.width).toBeCloseTo(viewport.width, 0);
		expect(box.height).toBeCloseTo(viewport.height, 0);
	}
	await expectNoHorizontalOverflow(page);
}

/** Polls, so a menu or dialog that is still scaling in (MUI Grow/Fade) isn't measured mid-way. */
async function expectTouchTarget(target: Locator) {
	await expect(target).toBeVisible();
	const label = (await target.getAttribute("aria-label")) ?? (await target.textContent()) ?? "";
	await expect
		.poll(async () => (await target.boundingBox())?.width ?? 0, { message: `${label} width` })
		.toBeGreaterThanOrEqual(TOUCH_TARGET);
	await expect
		.poll(async () => (await target.boundingBox())?.height ?? 0, { message: `${label} height` })
		.toBeGreaterThanOrEqual(TOUCH_TARGET);
}

/** iOS Safari zooms the page when an input under 16px is focused. */
async function expectInputsAtLeast16px(scope: Locator) {
	const sizes = await scope
		.locator("input:not([type=checkbox]):not([aria-hidden=true]), textarea:not([aria-hidden=true])")
		.evaluateAll((inputs) =>
			inputs
				.filter((input) => input.getClientRects().length > 0)
				.map((input) => ({
					name: input.getAttribute("name") ?? input.id,
					size: parseFloat(getComputedStyle(input).fontSize)
				}))
		);
	expect(sizes.length).toBeGreaterThan(0);
	for (const { name, size } of sizes) {
		expect(size, `font-size of ${name}`).toBeGreaterThanOrEqual(16);
	}
}

function snackbar(page: Page, text: string) {
	return page.getByRole("alert").filter({ hasText: text });
}

for (const { name, viewport } of widths) {
	test.describe(name, () => {
		test.use({ viewport });

		test.describe("signed out", () => {
			test.use({ storageState: { cookies: [], origins: [] } });

			test("login fits, and its fields won't zoom or autocorrect", async ({ page }) => {
				await page.goto("/login");
				const form = page.locator("form");
				await expect(page.getByRole("button", { name: "Sign in" })).toBeVisible();
				await expectNoHorizontalOverflow(page);
				await expectInputsAtLeast16px(form);
				const email = page.getByRole("textbox", { name: "Email" });
				await expect(email).toHaveAttribute("type", "email");
				await expect(email).toHaveAttribute("autocomplete", "username");
				await expect(email).toHaveAttribute("autocapitalize", "none");
				await expect(email).toHaveAttribute("autocorrect", "off");
				await expect(page.getByLabel(/^Password/)).toHaveAttribute(
					"autocomplete",
					"current-password"
				);
				await expectTouchTarget(page.getByRole("button", { name: "Show password" }));
			});
		});

		test.describe("admin", () => {
			test.use({ storageState: adminState() });

			test("aliases page: cards, a compact header and 44px touch targets", async ({ page }) => {
				await page.goto("/");
				const list = page.getByRole("list", { name: "Aliases" });
				await expect(list.getByRole("listitem").first()).toBeVisible();
				await expectNoHorizontalOverflow(page);

				// App bar.
				const banner = page.getByRole("banner");
				await expectTouchTarget(banner.getByRole("link", { name: "Aliases" }));
				await expectTouchTarget(banner.getByRole("link", { name: "Users" }));
				await expectTouchTarget(banner.getByRole("button", { name: /^Account menu/ }));

				// Version and (DEV run) environment chip fit beside them without pushing anything off.
				await expect(banner.getByText(/^v\d+\.\d+\.\d+$/)).toBeInViewport({ ratio: 1 });
				const environment = banner.locator(".MuiChip-root", { hasText: "DEV" });
				await expect(environment).toBeVisible();
				await expect(environment).toHaveAttribute("title", "Development");
				await expect(banner.getByText("Environment: Development")).toHaveCount(1);
				await expect(banner.getByRole("button", { name: /^Account menu/ })).toBeInViewport({
					ratio: 1
				});
				await expectNoHorizontalOverflow(page);

				// Page header: icon-only Sync keeps its name; Create is the floating button.
				const sync = page.getByRole("button", { name: "Sync from provider" });
				await expect(sync).toHaveText("");
				await expectTouchTarget(sync);
				await expectTouchTarget(page.getByRole("button", { name: "Create new address" }));

				// Every control on every card.
				const cards = list.getByRole("listitem");
				const count = await cards.count();
				expect(count).toBeGreaterThan(0);
				for (let i = 0; i < count; i++) {
					const card = cards.nth(i);
					await expectTouchTarget(card.getByRole("button", { name: /^Copy / }));
					await expectTouchTarget(card.getByRole("button", { name: /^Edit / }));
					await expectTouchTarget(card.locator(".MuiSwitch-root"));
				}

				// Filters fold away; opening them doesn't overflow either.
				const filters = page.getByRole("button", { name: /^Filters/ });
				await expectTouchTarget(filters);
				await filters.tap();
				await expect(filters).toHaveAttribute("aria-expanded", "true");
				await expect(page.getByRole("combobox", { name: "Status" })).toBeVisible();
				await expectNoHorizontalOverflow(page);
				await expectInputsAtLeast16px(page.getByRole("search", { name: "Filter aliases" }));
			});

			test("a long address wraps and keeps its Copy button on screen", async ({ page }) => {
				const long = "something.long.word.123@mail.example.org";
				await page.route("**/api/aliases*", async (route) => {
					if (route.request().method() !== "GET") {
						return route.fallback();
					}
					const response = await route.fetch();
					const list = (await response.json()) as { id: number; address: string }[];
					await route.fulfill({
						response,
						json: [{ ...list[0], id: 987654, address: long }, ...list]
					});
				});
				await page.goto("/");
				const card = page.getByTestId("alias-row-987654");
				await expect(card).toContainText(long);
				await expectNoHorizontalOverflow(page);
				const copy = card.getByRole("button", { name: `Copy ${long}` });
				await expect(copy).toBeInViewport({ ratio: 1 });

				await card.getByRole("button", { name: `Edit ${long}` }).tap();
				const dialog = page.getByRole("dialog", { name: long });
				await expectFullScreen(page, dialog);
				await expect(dialog.getByRole("button", { name: `Copy ${long}` })).toBeInViewport({
					ratio: 1
				});
			});

			test("create, edit and delete an alias by tapping", async ({ page }) => {
				const localPart = uniqueLocalPart("tap");
				const address = `${localPart}@${DOMAIN}`;
				await page.goto("/");

				// Create.
				await page.getByRole("button", { name: "Create new address" }).tap();
				const create = page.getByRole("dialog", { name: "Create new address" });
				await expectFullScreen(page, create);
				const addressField = create.getByRole("textbox", { name: "Address" });
				await expect(addressField).toHaveValue(/^[a-z0-9._-]{3,64}$/);
				await expect(addressField).toHaveAttribute("autocapitalize", "none");
				await expect(addressField).toHaveAttribute("autocorrect", "off");
				await expect(addressField).toHaveAttribute("inputmode", "email");
				await expectInputsAtLeast16px(create);
				await addressField.fill(localPart);
				const createButton = create.getByRole("button", { name: "Create address" });
				// Pinned actions: visible without scrolling the form.
				await expect(createButton).toBeInViewport({ ratio: 1 });
				await expectTouchTarget(createButton);
				await createButton.tap();
				await expect(snackbar(page, `Created ${address}.`)).toBeVisible();
				await expect(create).toBeHidden();

				// Edit.
				const card = page
					.getByRole("list", { name: "Aliases" })
					.getByRole("listitem")
					.filter({ hasText: address });
				await card.getByRole("button", { name: `Edit ${address}` }).tap();
				const edit = page.getByRole("dialog", { name: address });
				await expectFullScreen(page, edit);
				await expectInputsAtLeast16px(edit);
				await expectTouchTarget(edit.locator(".MuiSwitch-root"));
				await edit.getByRole("textbox", { name: "Label" }).fill("Tapped on a phone");
				const save = edit.getByRole("button", { name: "Save" });
				await expect(save).toBeInViewport({ ratio: 1 });
				await save.tap();
				await expect(snackbar(page, `Saved ${address}.`)).toBeVisible();
				await expect(card).toContainText("Tapped on a phone");

				// Delete, through the confirmation.
				await card.getByRole("button", { name: `Edit ${address}` }).tap();
				await expectFullScreen(page, edit);
				await edit.getByRole("button", { name: "Delete" }).tap();
				const confirm = page.getByRole("dialog", { name: `Delete ${address}?` });
				await expectFullScreen(page, confirm);
				await confirm.getByRole("button", { name: "Delete" }).tap();
				await expect(snackbar(page, `Deleted ${address}.`)).toBeVisible();
				await expect(card).toHaveCount(0);
			});

			test("sync summary, account menu and change password fit the phone", async ({ page }) => {
				await page.goto("/");
				await page.getByRole("button", { name: "Sync from provider" }).tap();
				const sync = page.getByRole("dialog", { name: "Sync complete" });
				await expectFullScreen(page, sync);
				await sync.getByRole("button", { name: "Close" }).tap();
				await expect(sync).toBeHidden();

				await page.getByRole("button", { name: /^Account menu/ }).tap();
				const menu = page.getByRole("menu");
				await expect(menu).toBeVisible();
				for (const item of await menu.getByRole("menuitem").all()) {
					await expectTouchTarget(item);
				}
				await expectNoHorizontalOverflow(page);
				await menu.getByRole("menuitem", { name: "Change password" }).tap();

				const dialog = page.getByRole("dialog", { name: "Change password" });
				await expectFullScreen(page, dialog);
				await expectInputsAtLeast16px(dialog);
				await expect(dialog.getByLabel(/^Current password/)).toHaveAttribute(
					"autocomplete",
					"current-password"
				);
				await expect(dialog.getByLabel(/^New password/)).toHaveAttribute(
					"autocomplete",
					"new-password"
				);
				await expectTouchTarget(dialog.getByRole("button", { name: "Show current password" }));
				await expect(dialog.getByRole("button", { name: "Change password" })).toBeInViewport({
					ratio: 1
				});
				await dialog.getByRole("button", { name: "Cancel" }).tap();
				await expect(dialog).toBeHidden();
			});

			test("users page is a list of cards with reachable actions", async ({ page }) => {
				await page.goto("/users");
				await expect(page.getByRole("heading", { name: "Users", level: 1 })).toBeVisible();
				await expect(page.getByRole("table", { name: "Users" })).toHaveCount(0);
				const me = page
					.getByRole("list", { name: "Users" })
					.getByRole("listitem")
					.filter({ hasText: ADMIN.email });
				await expect(me).toContainText("(you)");
				await expect(me).toContainText("Admin");
				await expectNoHorizontalOverflow(page);
				await expectTouchTarget(me.getByRole("button", { name: `Edit user ${ADMIN.email}` }));
				await expectTouchTarget(me.getByRole("button", { name: `Delete user ${ADMIN.email}` }));

				const add = page.getByRole("button", { name: "Add user" });
				await expectTouchTarget(add);
				await add.tap();
				const dialog = page.getByRole("dialog", { name: "Add user" });
				await expectFullScreen(page, dialog);
				await expectInputsAtLeast16px(dialog);
				const email = dialog.getByRole("textbox", { name: "Email" });
				await expect(email).toHaveAttribute("type", "email");
				await expect(email).toHaveAttribute("autocapitalize", "none");
				await expect(dialog.getByLabel(/^Password/)).toHaveAttribute(
					"autocomplete",
					"new-password"
				);
				await expectTouchTarget(dialog.locator(".MuiSwitch-root"));
				await dialog.getByRole("button", { name: "Cancel" }).tap();
				await expect(dialog).toBeHidden();

				await me.getByRole("button", { name: `Edit user ${ADMIN.email}` }).tap();
				await expectFullScreen(page, page.getByRole("dialog", { name: `Edit ${ADMIN.email}` }));
			});
		});
	});
}
