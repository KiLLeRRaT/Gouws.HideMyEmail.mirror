import { screen, waitFor, within } from "@testing-library/react";
import type { AliasDto } from "../models/api";
import { makeAlias } from "../testUtils/fixtures";
import { formFieldIssues } from "../testUtils/formFieldAudit";
import { problem } from "../testUtils/mockApi";
import { renderApp, setupApi } from "../testUtils/renderApp";

/** A mock backend whose alias list reflects PATCH/DELETE, like the real server. */
function setupMutableApi(initial: AliasDto[]) {
	let list = initial;
	const api = setupApi();
	api
		.on("GET", "/api/aliases", () => ({ body: list }))
		.on("PATCH", /^\/api\/aliases\/\d+$/, (req) => {
			const id = Number(req.path.split("/").pop());
			list = list.map((a) => (a.id === id ? { ...a, ...(req.body as Partial<AliasDto>) } : a));
			return { body: list.find((a) => a.id === id) };
		})
		.on("DELETE", /^\/api\/aliases\/\d+$/, (req) => {
			const id = Number(req.path.split("/").pop());
			list = list.filter((a) => a.id !== id);
			return { status: 204 };
		});
	return api;
}

describe("alias enable switch", () => {
	it("PATCHes isEnabled and reflects the refreshed list", async () => {
		const api = setupMutableApi([makeAlias({ id: 3, localPart: "toggle.me", isEnabled: true })]);
		const { user } = renderApp("/");

		const toggle = await screen.findByRole("switch", {
			name: "Forwarding enabled for toggle.me@example.test"
		});
		await user.click(toggle);

		await waitFor(() => expect(api.calls("PATCH", "/api/aliases/3")).toHaveLength(1));
		expect(api.calls("PATCH", "/api/aliases/3")[0]?.body).toEqual({ isEnabled: false });
		await waitFor(() => expect(toggle).not.toBeChecked());
		expect(toggle).toBeEnabled();
		expect(await screen.findByText("toggle.me@example.test disabled.")).toBeInTheDocument();
	});

	it("snaps back and reports the error when the provider refuses", async () => {
		const api = setupMutableApi([makeAlias({ id: 3, localPart: "toggle.me", isEnabled: true })]);
		api.on("PATCH", "/api/aliases/3", problem(502, "Provider error", "rate limited"));
		const { user } = renderApp("/");

		const toggle = await screen.findByRole("switch", { name: /toggle.me/ });
		await user.click(toggle);

		expect(await screen.findByText(/couldn't disable toggle.me@example.test/i)).toBeInTheDocument();
		expect(toggle).toBeChecked();
	});
});

describe("alias detail dialog", () => {
	it("edits label, note and forwardTo, sending only changed fields", async () => {
		const api = setupMutableApi([
			makeAlias({ id: 4, localPart: "edit.me", label: "Old", note: null })
		]);
		api.on("GET", "/api/destinations", {
			body: [
				{ email: "admin@example.test", verified: true },
				{ email: "work@example.test", verified: true }
			]
		});
		const { user } = renderApp("/");

		await user.click(await screen.findByRole("button", { name: "Edit edit.me@example.test" }));
		const dialog = within(await screen.findByRole("dialog", { name: "edit.me@example.test" }));
		expect(dialog.getByRole("button", { name: "Save" })).toBeDisabled();

		const label = dialog.getByRole("textbox", { name: "Label" });
		await user.clear(label);
		await user.type(label, "Newsletter");
		await user.type(dialog.getByRole("textbox", { name: "Note" }), "signed up 2026");
		await user.click(dialog.getByRole("combobox", { name: /forward to/i }));
		await user.click(await screen.findByRole("option", { name: "work@example.test" }));
		await user.click(dialog.getByRole("button", { name: "Save" }));

		await waitFor(() => expect(api.calls("PATCH", "/api/aliases/4")).toHaveLength(1));
		expect(api.calls("PATCH", "/api/aliases/4")[0]?.body).toEqual({
			label: "Newsletter",
			note: "signed up 2026",
			forwardTo: "work@example.test"
		});
		await waitFor(() =>
			expect(screen.queryByRole("dialog", { name: "edit.me@example.test" })).not.toBeInTheDocument()
		);
		const row = within(await screen.findByTestId("alias-row-4"));
		expect(await row.findByText("Newsletter")).toBeInTheDocument();
		expect(row.getByText("work@example.test")).toBeInTheDocument();
	});

	it.each([
		["a locally created alias (never synced)", null, "Never"],
		["a synced alias", "2026-03-04T05:06:00Z", /2026/]
	])("shows Last synced for %s", async (_name, lastSyncedUtc, expected) => {
		setupMutableApi([makeAlias({ id: 4, localPart: "edit.me", lastSyncedUtc })]);
		const { user } = renderApp("/");

		await user.click(await screen.findByRole("button", { name: "Edit edit.me@example.test" }));
		const dialogElement = await screen.findByRole("dialog", { name: "edit.me@example.test" });

		const value = within(dialogElement).getByText("Last synced").nextElementSibling;
		expect(value?.tagName).toBe("DD");
		expect(value).toHaveTextContent(expected);
		expect(value).not.toHaveTextContent("Invalid Date");
		// Chrome's form-field checks: the forward-to select has a name and no label-for a div.
		expect(formFieldIssues(dialogElement)).toEqual([]);
	});

	it("toggles enabled from the dialog", async () => {
		const api = setupMutableApi([makeAlias({ id: 4, localPart: "edit.me", isEnabled: true })]);
		const { user } = renderApp("/");

		await user.click(await screen.findByRole("button", { name: "Edit edit.me@example.test" }));
		const dialog = within(await screen.findByRole("dialog", { name: "edit.me@example.test" }));
		await user.click(dialog.getByRole("switch", { name: "Forwarding enabled" }));
		await user.click(dialog.getByRole("button", { name: "Save" }));

		await waitFor(() =>
			expect(api.calls("PATCH", "/api/aliases/4")[0]?.body).toEqual({ isEnabled: false })
		);
	});

	it("maps a 403 on update to the forward-to field", async () => {
		const api = setupMutableApi([makeAlias({ id: 4, localPart: "edit.me", isEnabled: true })]);
		api.on("PATCH", "/api/aliases/4", problem(403, "Forbidden"));
		const { user } = renderApp("/");

		await user.click(await screen.findByRole("button", { name: "Edit edit.me@example.test" }));
		const dialog = within(await screen.findByRole("dialog", { name: "edit.me@example.test" }));
		await user.click(dialog.getByRole("switch", { name: "Forwarding enabled" }));
		await user.click(dialog.getByRole("button", { name: "Save" }));

		expect(await dialog.findByText("You can't forward to that address.")).toBeInTheDocument();
	});

	it("deletes only after confirmation", async () => {
		const api = setupMutableApi([
			makeAlias({ id: 5, localPart: "bye.bye" }),
			makeAlias({ id: 6, localPart: "stay" })
		]);
		const { user } = renderApp("/");

		await user.click(await screen.findByRole("button", { name: "Edit bye.bye@example.test" }));
		const dialog = within(await screen.findByRole("dialog", { name: "bye.bye@example.test" }));
		await user.click(dialog.getByRole("button", { name: "Delete" }));

		const confirm = within(
			await screen.findByRole("dialog", { name: "Delete bye.bye@example.test?" })
		);
		// Cancel first: nothing is deleted.
		await user.click(confirm.getByRole("button", { name: "Cancel" }));
		await waitFor(() =>
			expect(
				screen.queryByRole("dialog", { name: "Delete bye.bye@example.test?" })
			).not.toBeInTheDocument()
		);
		expect(api.calls("DELETE", "/api/aliases/5")).toHaveLength(0);

		await user.click(dialog.getByRole("button", { name: "Delete" }));
		const confirmAgain = within(
			await screen.findByRole("dialog", { name: "Delete bye.bye@example.test?" })
		);
		await user.click(confirmAgain.getByRole("button", { name: "Delete" }));

		await waitFor(() => expect(screen.queryByTestId("alias-row-5")).not.toBeInTheDocument());
		expect(api.calls("DELETE", "/api/aliases/5")).toHaveLength(1);
		expect(screen.getByTestId("alias-row-6")).toBeInTheDocument();
		expect(await screen.findByText("Deleted bye.bye@example.test.")).toBeInTheDocument();
	});

	it("keeps the confirm dialog open with the provider error when delete fails", async () => {
		const api = setupMutableApi([makeAlias({ id: 5, localPart: "bye.bye" })]);
		api.on("DELETE", "/api/aliases/5", problem(502, "Provider error", "Cloudflare timeout"));
		const { user } = renderApp("/");

		await user.click(await screen.findByRole("button", { name: "Edit bye.bye@example.test" }));
		const dialog = within(await screen.findByRole("dialog", { name: "bye.bye@example.test" }));
		await user.click(dialog.getByRole("button", { name: "Delete" }));
		const confirm = within(
			await screen.findByRole("dialog", { name: "Delete bye.bye@example.test?" })
		);
		await user.click(confirm.getByRole("button", { name: "Delete" }));

		expect(await confirm.findByRole("alert")).toHaveTextContent(
			"Provider error: Cloudflare timeout"
		);
		expect(screen.getByTestId("alias-row-5")).toBeInTheDocument();
	});
});
