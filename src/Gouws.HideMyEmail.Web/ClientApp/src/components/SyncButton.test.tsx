import { screen, waitFor, within } from "@testing-library/react";
import { makeAlias } from "../testUtils/fixtures";
import { problem } from "../testUtils/mockApi";
import { emulatePhoneViewport } from "../testUtils/phoneViewport";
import { renderApp, setupApi } from "../testUtils/renderApp";

describe("sync from provider", () => {
	it("posts to /api/sync, shows every summary count and the errors, then refreshes the list", async () => {
		let list = [makeAlias({ id: 1 })];
		const api = setupApi();
		api
			.on("GET", "/api/aliases", () => ({ body: list }))
			.on("POST", "/api/sync", () => {
				list = [makeAlias({ id: 2, source: "Imported" }), ...list];
				return {
					body: {
						imported: 1,
						updated: 2,
						unchanged: 3,
						skipped: 4,
						missingAtProvider: 5,
						errors: ["mail.test: rule r9 has two matchers"]
					}
				};
			});
		const { user } = renderApp("/");
		await screen.findByTestId("alias-row-1");

		await user.click(screen.getByRole("button", { name: "Sync from provider" }));

		const dialog = within(await screen.findByRole("dialog", { name: "Sync complete" }));
		const summary = within(dialog.getByTestId("sync-summary"));
		const pairs = summary
			.getAllByRole("term")
			.map((term) => [term.textContent, term.nextElementSibling?.textContent]);
		expect(pairs).toEqual([
			["Imported", "1"],
			["Updated", "2"],
			["Unchanged", "3"],
			["Skipped", "4"],
			["Missing at provider", "5"]
		]);
		expect(dialog.getByText("1 error")).toBeInTheDocument();
		expect(dialog.getByText("mail.test: rule r9 has two matchers")).toBeInTheDocument();
		expect(api.calls("POST", "/api/sync")[0]?.body).toEqual({});
		expect(await screen.findByTestId("alias-row-2")).toBeInTheDocument();

		await user.click(dialog.getByRole("button", { name: "Close" }));
		await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
	});

	it("is icon-only on a phone but keeps its accessible name, and still runs the sync", async () => {
		const restore = emulatePhoneViewport();
		try {
			const api = setupApi({ aliases: [makeAlias({ id: 1 })] });
			api.on("POST", "/api/sync", {
				body: {
					imported: 0,
					updated: 0,
					unchanged: 1,
					skipped: 0,
					missingAtProvider: 0,
					errors: []
				}
			});
			const { user } = renderApp("/");
			await screen.findByTestId("alias-row-1");

			const sync = screen.getByRole("button", { name: "Sync from provider" });
			expect(sync).not.toHaveTextContent(/\S/);
			await user.click(sync);
			expect(await screen.findByRole("dialog", { name: "Sync complete" })).toBeInTheDocument();
			expect(api.calls("POST", "/api/sync")).toHaveLength(1);
		} finally {
			restore();
		}
	});

	it("shows the provider error for a 502 and lets the admin retry", async () => {
		const api = setupApi();
		api.on("POST", "/api/sync", problem(502, "Provider error", "Invalid API token"));
		const { user } = renderApp("/");

		await user.click(await screen.findByRole("button", { name: "Sync from provider" }));

		const dialog = within(await screen.findByRole("dialog", { name: "Sync failed" }));
		expect(dialog.getByRole("alert")).toHaveTextContent("Provider error: Invalid API token");

		api.on("POST", "/api/sync", {
			body: { imported: 0, updated: 0, unchanged: 0, skipped: 0, missingAtProvider: 0, errors: [] }
		});
		await user.click(dialog.getByRole("button", { name: "Try again" }));
		expect(await screen.findByRole("dialog", { name: "Sync complete" })).toBeInTheDocument();
		expect(api.calls("POST", "/api/sync")).toHaveLength(2);
	});
});
