import { screen, waitFor, within } from "@testing-library/react";
import { adminUser, makeAlias, normalUser } from "../testUtils/fixtures";
import { formFieldIssues } from "../testUtils/formFieldAudit";
import { problem } from "../testUtils/mockApi";
import { emulatePhoneViewport } from "../testUtils/phoneViewport";
import { renderApp, setupApi } from "../testUtils/renderApp";

const lastListQuery = (api: ReturnType<typeof setupApi>) =>
	api.calls("GET", "/api/aliases").at(-1)?.url.searchParams;

describe("aliases list", () => {
	it("renders each alias with its details, chips and controls", async () => {
		setupApi({
			aliases: [
				makeAlias({ id: 1, localPart: "shop.fox.1", label: "Shopping", source: "Created" }),
				makeAlias({
					id: 2,
					localPart: "old.news.2",
					source: "Imported",
					isMissingAtProvider: true,
					isEnabled: false,
					ownerEmail: "bob@example.test"
				})
			]
		});
		renderApp("/");

		const table = await screen.findByRole("table", { name: "Aliases" });
		const first = within(screen.getByTestId("alias-row-1"));
		expect(first.getByText("shop.fox.1@example.test")).toBeInTheDocument();
		expect(first.getByText("Shopping")).toBeInTheDocument();
		expect(first.getByRole("switch", { name: /forwarding enabled for shop.fox.1/i })).toBeChecked();

		const second = within(screen.getByTestId("alias-row-2"));
		expect(second.getByText("Missing at provider")).toBeInTheDocument();
		expect(second.getByText("bob@example.test")).toBeInTheDocument();
		expect(second.getByRole("switch")).not.toBeChecked();
		// Source only shows in the detail dialog.
		expect(second.queryByText("Imported")).not.toBeInTheDocument();
		expect(within(table).queryByRole("columnheader", { name: "Source" })).not.toBeInTheDocument();
		expect(within(table).getByRole("columnheader", { name: "Owner" })).toBeInTheDocument();
		expect(screen.getByRole("status")).toHaveTextContent(/^2 aliases$/);
	});

	it("copies an address to the clipboard and confirms with a snackbar", async () => {
		setupApi({ aliases: [makeAlias({ id: 1, localPart: "copy.me.1" })] });
		const { user } = renderApp("/");

		await user.click(await screen.findByRole("button", { name: "Copy copy.me.1@example.test" }));

		await expect(navigator.clipboard.readText()).resolves.toBe("copy.me.1@example.test");
		expect(
			await screen.findByText("Copied copy.me.1@example.test to the clipboard.")
		).toBeVisible();
	});

	it("sends the search, domain and status filters as API query params", async () => {
		const api = setupApi({ aliases: [makeAlias({ id: 1 })] });
		const { user } = renderApp("/");
		await screen.findByTestId("alias-row-1");

		await user.type(screen.getByRole("searchbox", { name: "Search" }), "news");
		await waitFor(() => expect(lastListQuery(api)?.get("search")).toBe("news"));

		await user.click(screen.getByRole("combobox", { name: /domain/i }));
		await user.click(await screen.findByRole("option", { name: "mail.test" }));
		await waitFor(() => expect(lastListQuery(api)?.get("domain")).toBe("mail.test"));

		await user.click(screen.getByRole("combobox", { name: /status/i }));
		await user.click(await screen.findByRole("option", { name: "Disabled" }));
		await waitFor(() => expect(lastListQuery(api)?.get("enabled")).toBe("false"));

		expect(screen.getByTestId("location")).toHaveTextContent("domain=mail.test&enabled=false");
		expect(lastListQuery(api)?.get("search")).toBe("news");
	});

	it("has no Chrome form-field issues in the filters (name on each select, no label-for a div)", async () => {
		setupApi({ users: [adminUser, normalUser], aliases: [makeAlias({ id: 1 })] });
		renderApp("/");
		await screen.findByTestId("alias-row-1");
		const filters = screen.getByRole("search", { name: "Filter aliases" });

		expect(formFieldIssues(filters)).toEqual([]);
		// Dropping `for` must not cost the comboboxes their accessible names.
		expect(within(filters).getByRole("combobox", { name: "Domain" })).toBeInTheDocument();
		expect(within(filters).getByRole("combobox", { name: "Status" })).toBeInTheDocument();
		expect(within(filters).getByRole("combobox", { name: "Owner" })).toBeInTheDocument();
	});

	it("shows an admin their own aliases by default, before the user list loads", async () => {
		const warn = jest.spyOn(console, "warn");
		try {
			const api = setupApi({ users: [adminUser, normalUser] });
			api.on("GET", "/api/users", () => new Promise(() => undefined));
			renderApp("/");

			const owner = await screen.findByRole("combobox", { name: "Owner" });
			expect(owner).toHaveTextContent("Ada Admin");
			await waitFor(() => expect(api.calls("GET", "/api/aliases")).not.toHaveLength(0));
			expect(api.calls("GET", "/api/aliases")[0]?.url.searchParams.get("ownerId")).toBe(
				adminUser.id
			);
			expect(screen.getByTestId("location")).toHaveTextContent(/^\/$/);
			expect(warn).not.toHaveBeenCalledWith(expect.stringMatching(/out-of-range/));
		} finally {
			warn.mockRestore();
		}
	});

	it("shows every owner's aliases when an admin picks All owners", async () => {
		const api = setupApi({ users: [adminUser, normalUser], aliases: [makeAlias({ id: 1 })] });
		const { user } = renderApp("/");
		await screen.findByTestId("alias-row-1");

		await user.click(screen.getByRole("combobox", { name: "Owner" }));
		await user.click(await screen.findByRole("option", { name: "All owners" }));

		await waitFor(() => expect(lastListQuery(api)?.has("ownerId")).toBe(false));
		expect(screen.getByTestId("location")).toHaveTextContent("ownerId=all");
		expect(screen.getByRole("combobox", { name: "Owner" })).toHaveTextContent("All owners");
		expect(screen.getByRole("status")).toHaveTextContent(/^1 alias$/);
	});

	it("sends no owner for an All owners link", async () => {
		const api = setupApi({ users: [adminUser, normalUser], aliases: [makeAlias({ id: 1 })] });
		renderApp("/?ownerId=all");
		await screen.findByTestId("alias-row-1");

		const lists = api.calls("GET", "/api/aliases");
		expect(lists.length).toBeGreaterThan(0);
		expect(lists.every((r) => !r.url.searchParams.has("ownerId"))).toBe(true);
	});

	it("filters by owner for admins", async () => {
		const api = setupApi({ users: [adminUser, normalUser], aliases: [makeAlias({ id: 1 })] });
		const { user } = renderApp("/");

		await user.click(await screen.findByRole("combobox", { name: /owner/i }));
		await user.click(await screen.findByRole("option", { name: "Bob" }));

		await waitFor(() => expect(lastListQuery(api)?.get("ownerId")).toBe(normalUser.id));
		expect(screen.getByTestId("location")).toHaveTextContent(`ownerId=${normalUser.id}`);
		// Another owner is a real filter, unlike the default.
		await waitFor(() => expect(screen.getByRole("status")).toHaveTextContent(/^1 alias match$/));

		// Picking yourself again returns to the default, with no param.
		await user.click(screen.getByRole("combobox", { name: /owner/i }));
		await user.click(await screen.findByRole("option", { name: "Ada Admin" }));
		await waitFor(() => expect(lastListQuery(api)?.get("ownerId")).toBe(adminUser.id));
		expect(screen.getByTestId("location")).toHaveTextContent(/^\/$/);
	});

	it("shows an empty state with a call to action when there are no aliases", async () => {
		setupApi({ aliases: [] });
		const { user } = renderApp("/");

		expect(await screen.findByRole("heading", { name: "No addresses yet" })).toBeInTheDocument();
		await user.click(screen.getByRole("button", { name: "Create your first address" }));
		expect(await screen.findByRole("dialog", { name: "Create new address" })).toBeInTheDocument();
	});

	it("offers to clear filters when nothing matches", async () => {
		const api = setupApi({ aliases: [] });
		const { user } = renderApp("/?enabled=true");

		await user.click(await screen.findByRole("button", { name: "Clear filters" }));

		await screen.findByRole("heading", { name: "No addresses yet" });
		expect(lastListQuery(api)?.get("enabled")).toBeNull();
	});

	it("shows a retryable error when the list fails to load", async () => {
		const api = setupApi();
		api.on("GET", "/api/aliases", problem(500, "Server error", "Database is locked"));
		const { user } = renderApp("/");

		expect(
			await screen.findByText(/couldn't load aliases: server error: database is locked/i)
		).toBeInTheDocument();
		api.on("GET", "/api/aliases", { body: [makeAlias({ id: 5 })] });
		await user.click(screen.getByRole("button", { name: "Retry" }));
		expect(await screen.findByTestId("alias-row-5")).toBeInTheDocument();
	});

	it("uses stacked cards instead of a table on narrow screens", async () => {
		const original = window.matchMedia;
		window.matchMedia = ((query: string) => ({
			...original(query),
			matches: query.includes("max-width")
		})) as typeof window.matchMedia;
		try {
			setupApi({ aliases: [makeAlias({ id: 1, localPart: "phone.1", source: "Imported" })] });
			renderApp("/");
			const list = await screen.findByRole("list", { name: "Aliases" });
			expect(within(list).getByText("phone.1@example.test")).toBeInTheDocument();
			expect(within(list).queryByText("Imported")).not.toBeInTheDocument();
			expect(screen.queryByRole("table")).not.toBeInTheDocument();
			expect(within(list).getByRole("button", { name: "Edit phone.1@example.test" })).toBeVisible();
		} finally {
			window.matchMedia = original;
		}
	});
});

describe("phone layout", () => {
	it("creates from a floating button into a full-screen dialog", async () => {
		const restore = emulatePhoneViewport();
		try {
			setupApi({ aliases: [makeAlias({ id: 1 })] });
			const { user } = renderApp("/");
			await screen.findByTestId("alias-row-1");

			// One Create control, and it's the FAB.
			const create = screen.getByRole("button", { name: "Create new address" });
			expect(create).toHaveClass("MuiFab-root");
			await user.click(create);
			const dialog = await screen.findByRole("dialog", { name: "Create new address" });
			expect(dialog).toHaveClass("MuiDialog-paperFullScreen");
		} finally {
			restore();
		}
	});

	it("folds the select filters behind a toggle that counts the active ones", async () => {
		const restore = emulatePhoneViewport();
		try {
			setupApi({ aliases: [makeAlias({ id: 1 })] });
			const { user } = renderApp("/?enabled=true&domain=example.test");
			await screen.findByTestId("alias-row-1");

			const search = screen.getByRole("search", { name: "Filter aliases" });
			expect(within(search).getByRole("searchbox", { name: "Search" })).toBeInTheDocument();
			const toggle = within(search).getByRole("button", { name: "Filters (2)" });
			expect(toggle).toHaveAttribute("aria-expanded", "false");
			await user.click(toggle);
			expect(toggle).toHaveAttribute("aria-expanded", "true");
			expect(document.getElementById(toggle.getAttribute("aria-controls") ?? "")).toContainElement(
				within(search).getByRole("combobox", { name: "Status" })
			);
		} finally {
			restore();
		}
	});

	it("counts another owner as a filter, but not the default of your own", async () => {
		const restore = emulatePhoneViewport();
		try {
			setupApi({ users: [adminUser, normalUser], aliases: [makeAlias({ id: 1 })] });
			renderApp("/");
			await screen.findByTestId("alias-row-1");
			const search = screen.getByRole("search", { name: "Filter aliases" });
			expect(within(search).getByRole("button", { name: "Filters" })).toBeInTheDocument();
		} finally {
			restore();
		}
	});

	it("counts a specific other owner in the filter toggle", async () => {
		const restore = emulatePhoneViewport();
		try {
			setupApi({ users: [adminUser, normalUser], aliases: [makeAlias({ id: 1 })] });
			renderApp(`/?ownerId=${normalUser.id}`);
			await screen.findByTestId("alias-row-1");
			const search = screen.getByRole("search", { name: "Filter aliases" });
			expect(within(search).getByRole("button", { name: "Filters (1)" })).toBeInTheDocument();
		} finally {
			restore();
		}
	});
});

describe("admin gating", () => {
	it("hides Users nav, Sync, the Owner column and the owner filter from non-admins", async () => {
		const api = setupApi({
			user: normalUser,
			aliases: [makeAlias({ id: 1, ownerId: normalUser.id, ownerEmail: normalUser.email })]
		});
		renderApp("/");

		await screen.findByTestId("alias-row-1");
		expect(screen.getByRole("link", { name: "Aliases" })).toBeInTheDocument();
		expect(screen.queryByRole("link", { name: "Users" })).not.toBeInTheDocument();
		expect(screen.queryByRole("button", { name: "Sync from provider" })).not.toBeInTheDocument();
		expect(screen.queryByRole("columnheader", { name: "Owner" })).not.toBeInTheDocument();
		expect(screen.queryByRole("combobox", { name: /owner/i })).not.toBeInTheDocument();
		expect(api.calls("GET", "/api/users")).toHaveLength(0);
		expect(lastListQuery(api)?.has("ownerId")).toBe(false);
	});

	it("redirects a non-admin who opens /users directly", async () => {
		const api = setupApi({ user: normalUser });
		renderApp("/users");

		expect(await screen.findByRole("heading", { name: "Aliases" })).toBeInTheDocument();
		expect(screen.getByTestId("location")).toHaveTextContent(/^\/$/);
		expect(api.calls("GET", "/api/users")).toHaveLength(0);
	});

	it("shows the admin-only controls to admins", async () => {
		setupApi({ user: adminUser });
		renderApp("/");

		expect(await screen.findByRole("link", { name: "Users" })).toBeInTheDocument();
		expect(screen.getByRole("button", { name: "Sync from provider" })).toBeInTheDocument();
		expect(screen.getByRole("combobox", { name: /owner/i })).toBeInTheDocument();
	});
});
