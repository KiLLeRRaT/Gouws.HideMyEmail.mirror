import { expect, test } from "@playwright/test";
import { SEEDED_ALIASES, adminState } from "./support/env";

test.use({ storageState: adminState() });

test.describe("375px phone viewport", () => {
	test.use({ viewport: { width: 375, height: 812 }, isMobile: true, hasTouch: true });

	test("aliases render as a list of cards with no horizontal scroll", async ({ page }) => {
		await page.goto("/");
		const list = page.getByRole("list", { name: "Aliases" });
		await expect(list).toBeVisible();
		await expect(page.getByRole("table", { name: "Aliases" })).toHaveCount(0);
		for (const address of SEEDED_ALIASES) {
			const card = list.getByRole("listitem").filter({ hasText: address });
			await expect(card.getByRole("button", { name: `Edit ${address}` })).toBeVisible();
			await expect(
				card.getByRole("switch", { name: `Forwarding enabled for ${address}` })
			).toBeVisible();
		}

		const widths = await page.evaluate(() => ({
			viewport: window.innerWidth,
			document: document.documentElement.scrollWidth
		}));
		expect(widths.document).toBeLessThanOrEqual(widths.viewport);
	});
});

test.describe("dark colour scheme", () => {
	test.use({ colorScheme: "dark" });

	test("follows prefers-color-scheme: dark", async ({ page }) => {
		await page.goto("/");
		await expect(page.getByRole("heading", { name: "Aliases", level: 1 })).toBeVisible();
		const colours = await page.evaluate(() => {
			const luminance = (css: string) => {
				const [r, g, b] = (css.match(/\d+(\.\d+)?/g) ?? []).map(Number);
				return (0.2126 * (r ?? 0) + 0.7152 * (g ?? 0) + 0.0722 * (b ?? 0)) / 255;
			};
			const heading = document.querySelector("h1") as HTMLElement;
			return {
				scheme: getComputedStyle(document.documentElement).colorScheme,
				background: luminance(getComputedStyle(document.body).backgroundColor),
				text: luminance(getComputedStyle(heading).color)
			};
		});
		expect(colours.scheme).toContain("dark");
		expect(colours.background).toBeLessThan(0.2);
		expect(colours.text).toBeGreaterThan(0.8);
	});
});
