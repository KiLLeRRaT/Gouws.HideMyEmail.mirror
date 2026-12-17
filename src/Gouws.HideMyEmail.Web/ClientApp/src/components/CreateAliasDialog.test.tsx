import { fireEvent, screen, waitFor, within } from "@testing-library/react";
import type { DestinationDto, UserDto } from "../models/api";
import { adminUser, makeAlias, normalUser } from "../testUtils/fixtures";
import { formFieldIssues } from "../testUtils/formFieldAudit";
import { problem } from "../testUtils/mockApi";
import { renderApp, setupApi } from "../testUtils/renderApp";

async function openCreateDialog(user: ReturnType<typeof renderApp>["user"]) {
	await user.click(await screen.findByRole("button", { name: "Create new address" }));
	const dialog = await screen.findByRole("dialog", { name: "Create new address" });
	const address = await within(dialog).findByRole("textbox", { name: "Address" });
	await waitFor(() => expect(address).toHaveValue("brave.otter.101"));
	return { dialog: within(dialog), address };
}

describe("create alias dialog", () => {
	it("prefills the local part from the suggestion endpoint for the selected domain", async () => {
		const api = setupApi();
		const { user } = renderApp("/");
		const { dialog } = await openCreateDialog(user);

		expect(api.calls("GET", "/api/aliases/suggestion")[0]?.url.searchParams.get("domain")).toBe(
			"example.test"
		);
		expect(dialog.getByRole("combobox", { name: /domain/i })).toHaveTextContent("@example.test");
		// First verified destination is preselected; the unverified one is shown but disabled.
		const forwardTo = dialog.getByRole("combobox", { name: /forward to/i });
		await waitFor(() => expect(forwardTo).toHaveTextContent("admin@example.test"));
		await user.click(forwardTo);
		const pending = await screen.findByRole("option", { name: /pending@example.test/ });
		expect(pending).toHaveAttribute("aria-disabled", "true");
		expect(within(pending).getByText("Not verified")).toBeInTheDocument();
	});

	it("regenerates the suggestion, replacing even a typed value", async () => {
		const api = setupApi();
		let n = 0;
		api.on("GET", "/api/aliases/suggestion", () => {
			n += 1;
			return { body: { localPart: n === 1 ? "brave.otter.101" : "calm.heron.202", address: "" } };
		});
		const { user } = renderApp("/");
		const { dialog, address } = await openCreateDialog(user);

		await user.clear(address);
		await user.type(address, "mine");
		await user.click(dialog.getByRole("button", { name: "Suggest another address" }));

		await waitFor(() => expect(address).toHaveValue("calm.heron.202"));
	});

	it("keeps a typed local part (lower-cased) and posts the full request", async () => {
		const api = setupApi();
		api.on("POST", "/api/aliases", () => ({
			status: 201,
			body: makeAlias({ id: 42, localPart: "my.shop" })
		}));
		const { user } = renderApp("/");
		const { dialog, address } = await openCreateDialog(user);

		await user.clear(address);
		await user.type(address, "My.Shop");
		expect(address).toHaveValue("my.shop");
		await user.type(dialog.getByRole("textbox", { name: "Label" }), "Shopping");
		await user.click(dialog.getByRole("button", { name: "Create address" }));

		await waitFor(() => expect(api.calls("POST", "/api/aliases")).toHaveLength(1));
		expect(api.calls("POST", "/api/aliases")[0]?.body).toEqual({
			provider: "Fake",
			domain: "example.test",
			localPart: "my.shop",
			forwardTo: "admin@example.test",
			label: "Shopping",
			ownerId: adminUser.id
		});
	});

	it.each([
		["ab", "Must be between 3 and 64 characters."],
		[".abc", "Can't start or end with a dot."],
		["abc.", "Can't start or end with a dot."],
		["a..bc", "Can't contain two dots in a row."],
		["a+b@c", "Use only lower-case letters, numbers, dots (.), hyphens (-) and underscores (_)."]
	])("rejects the local part %p without calling the API", async (value, message) => {
		const api = setupApi();
		const { user } = renderApp("/");
		const { dialog, address } = await openCreateDialog(user);

		await user.clear(address);
		await user.type(address, value);
		await user.click(dialog.getByRole("button", { name: "Create address" }));

		expect(await dialog.findByText(message)).toBeInTheDocument();
		expect(address).toHaveAttribute("aria-invalid", "true");
		expect(api.calls("POST", "/api/aliases")).toHaveLength(0);
	});

	it("shows 'already exists' on the address field for a 409", async () => {
		const api = setupApi();
		api.on("POST", "/api/aliases", problem(409, "Conflict", "Alias exists"));
		const { user } = renderApp("/");
		const { dialog, address } = await openCreateDialog(user);

		await user.click(dialog.getByRole("button", { name: "Create address" }));

		expect(
			await dialog.findByText("That address already exists. Choose another or regenerate.")
		).toBeInTheDocument();
		expect(address).toHaveAttribute("aria-invalid", "true");
		expect(screen.getByRole("dialog", { name: "Create new address" })).toBeInTheDocument();
	});

	it("shows the server's detail on the address field for a 409 from an existing provider rule", async () => {
		const detail =
			"A rule for 'brave.otter.101@example.test' already exists at provider 'Fake'. Run Sync to import it.";
		const api = setupApi();
		api.on("POST", "/api/aliases", problem(409, "Conflict", detail));
		const { user } = renderApp("/");
		const { dialog, address } = await openCreateDialog(user);

		await user.click(dialog.getByRole("button", { name: "Create address" }));

		expect(await dialog.findByText(detail)).toBeInTheDocument();
		expect(dialog.queryByText(/choose another or regenerate/i)).not.toBeInTheDocument();
		expect(address).toHaveAttribute("aria-invalid", "true");
		expect(address).toHaveAccessibleDescription(detail);
	});

	it("puts a reserved-name 400 on the address field (non-admin)", async () => {
		const api = setupApi({ user: normalUser });
		api.on("GET", "/api/destinations", { body: [{ email: normalUser.email, verified: true }] });
		api.on(
			"POST",
			"/api/aliases",
			problem(400, "One or more validation errors occurred.", undefined, {
				localPart: ["'postmaster' is a reserved name; only admins can create it."]
			})
		);
		const { user } = renderApp("/");
		const { dialog, address } = await openCreateDialog(user);

		await user.clear(address);
		await user.type(address, "postmaster");
		await user.click(dialog.getByRole("button", { name: "Create address" }));

		const message = "'postmaster' is a reserved name; only admins can create it.";
		await waitFor(() => expect(address).toHaveAccessibleDescription(message));
		expect(address).toHaveAttribute("aria-invalid", "true");
		expect(address).toHaveFocus();
		// Fully mapped to the field, so no form-level alert.
		expect(dialog.queryByRole("alert")).not.toBeInTheDocument();
	});

	it("has no Chrome form-field issues (selects named, no label-for a div)", async () => {
		setupApi({ users: [adminUser, normalUser] });
		const { user } = renderApp("/");
		await openCreateDialog(user);

		expect(formFieldIssues(screen.getByRole("dialog", { name: "Create new address" }))).toEqual([]);
	});

	it("shows 'provider error: <detail>' for a 502", async () => {
		const api = setupApi();
		api.on(
			"POST",
			"/api/aliases",
			problem(502, "Email routing provider error", "Cloudflare: zone not found")
		);
		const { user } = renderApp("/");
		const { dialog } = await openCreateDialog(user);

		await user.click(dialog.getByRole("button", { name: "Create address" }));

		expect(await dialog.findByRole("alert")).toHaveTextContent(
			"Provider error: Cloudflare: zone not found"
		);
	});

	it("maps a 403 to the forward-to field", async () => {
		const api = setupApi({ user: normalUser });
		api.on("GET", "/api/destinations", { body: [{ email: normalUser.email, verified: true }] });
		api.on("POST", "/api/aliases", problem(403, "Forbidden"));
		const { user } = renderApp("/");
		const { dialog } = await openCreateDialog(user);

		expect(dialog.queryByRole("combobox", { name: /owner/i })).not.toBeInTheDocument();
		await user.click(dialog.getByRole("button", { name: "Create address" }));

		expect(await dialog.findByText("You can't forward to that address.")).toBeInTheDocument();
		// Non-admins never send ownerId.
		expect(api.calls("POST", "/api/aliases")[0]?.body).not.toHaveProperty("ownerId");
	});

	it("shows server validation errors inline and the title for the rest", async () => {
		const api = setupApi();
		api.on(
			"POST",
			"/api/aliases",
			problem(400, "One or more validation errors occurred.", undefined, {
				LocalPart: ["Local part is reserved."],
				"": ["Something else is off."]
			})
		);
		const { user } = renderApp("/");
		const { dialog } = await openCreateDialog(user);

		await user.click(dialog.getByRole("button", { name: "Create address" }));

		expect(await dialog.findByText("Local part is reserved.")).toBeInTheDocument();
		const alert = dialog.getByRole("alert");
		expect(alert).toHaveTextContent("One or more validation errors occurred.");
		expect(alert).toHaveTextContent("Something else is off.");
	});

	it("lets an admin pick the owner, defaulting to self", async () => {
		const api = setupApi({ users: [adminUser, normalUser] });
		api.on("POST", "/api/aliases", { status: 201, body: makeAlias({ id: 9 }) });
		const { user } = renderApp("/");
		const { dialog } = await openCreateDialog(user);

		const owner = dialog.getByRole("combobox", { name: /owner/i });
		await waitFor(() => expect(owner).toHaveTextContent("(you)"));
		await user.click(owner);
		await user.click(await screen.findByRole("option", { name: /bob@example.test/ }));
		await user.click(dialog.getByRole("button", { name: "Create address" }));

		await waitFor(() =>
			expect(api.calls("POST", "/api/aliases")[0]?.body).toMatchObject({ ownerId: normalUser.id })
		);
	});

	describe("preselected forward to", () => {
		const first = { email: "first@example.test", verified: true };
		const adminPlus = { email: "admin+cf@example.test", verified: true };
		const adminOwn = { email: adminUser.email, verified: true };
		const bobPlus = { email: "bob+cf@example.test", verified: true };
		const bobOwn = { email: normalUser.email, verified: true };
		const everything = [first, adminPlus, adminOwn, bobPlus, bobOwn];
		const admin: UserDto = { ...adminUser, defaultForwardTo: adminPlus.email };
		const bob: UserDto = { ...normalUser, defaultForwardTo: bobPlus.email };

		type User = ReturnType<typeof renderApp>["user"];
		type Dialog = Awaited<ReturnType<typeof openCreateDialog>>["dialog"];
		const forwardToOf = (dialog: Dialog) => dialog.getByRole("combobox", { name: /forward to/i });

		async function choose(user: User, dialog: Dialog, field: RegExp, option: RegExp) {
			await user.click(dialog.getByRole("combobox", { name: field }));
			await user.click(await screen.findByRole("option", { name: option }));
			await waitFor(() => expect(screen.queryByRole("listbox")).not.toBeInTheDocument());
		}

		it.each<[string, Partial<UserDto>, DestinationDto[], string]>([
			[
				"the saved default",
				{ defaultForwardTo: bobPlus.email },
				[first, bobOwn, bobPlus],
				bobPlus.email
			],
			[
				"the saved default in the list's spelling",
				{ defaultForwardTo: "BOB+CF@example.test" },
				[first, bobOwn, bobPlus],
				bobPlus.email
			],
			[
				"their email when the default is unverified",
				{ defaultForwardTo: bobPlus.email },
				[first, { ...bobPlus, verified: false }, bobOwn],
				bobOwn.email
			],
			[
				"their email when the default is no longer listed",
				{ defaultForwardTo: "bob+gone@example.test" },
				[first, bobOwn],
				bobOwn.email
			],
			["their email when there is no default", {}, [first, bobOwn], bobOwn.email],
			[
				"their email in the list's spelling",
				{ email: "Bob@Example.test" },
				[first, bobOwn],
				bobOwn.email
			],
			[
				"the first verified address otherwise",
				{},
				[{ ...bobOwn, verified: false }, first, bobPlus],
				first.email
			]
		])("is %s", async (_case, overrides, list, expected) => {
			const api = setupApi({ user: { ...normalUser, ...overrides } });
			api.on("GET", "/api/destinations", { body: list });
			const { user } = renderApp("/");
			const { dialog } = await openCreateDialog(user);

			await waitFor(() => expect(forwardToOf(dialog)).toHaveTextContent(expected));
		});

		it("follows the owner an admin selects, and sends it", async () => {
			const api = setupApi({ user: admin, users: [admin, bob] });
			api.on("GET", "/api/destinations", { body: everything });
			api.on("POST", "/api/aliases", { status: 201, body: makeAlias({ id: 9 }) });
			const { user } = renderApp("/");
			const { dialog } = await openCreateDialog(user);
			await waitFor(() => expect(forwardToOf(dialog)).toHaveTextContent(adminPlus.email));

			await choose(user, dialog, /owner/i, /bob@example.test/);
			await waitFor(() => expect(forwardToOf(dialog)).toHaveTextContent(bobPlus.email));
			await user.click(dialog.getByRole("button", { name: "Create address" }));

			await waitFor(() =>
				expect(api.calls("POST", "/api/aliases")[0]?.body).toMatchObject({
					ownerId: bob.id,
					forwardTo: bobPlus.email
				})
			);
		});

		it("keeps a manual pick when the owner changes", async () => {
			const api = setupApi({ user: admin, users: [admin, bob] });
			api.on("GET", "/api/destinations", { body: everything });
			api.on("POST", "/api/aliases", { status: 201, body: makeAlias({ id: 9 }) });
			const { user } = renderApp("/");
			const { dialog } = await openCreateDialog(user);
			await waitFor(() => expect(forwardToOf(dialog)).toHaveTextContent(adminPlus.email));

			await choose(user, dialog, /forward to/i, /first@example.test/);
			await choose(user, dialog, /owner/i, /bob@example.test/);
			await user.click(dialog.getByRole("button", { name: "Create address" }));

			await waitFor(() =>
				expect(api.calls("POST", "/api/aliases")[0]?.body).toMatchObject({
					ownerId: bob.id,
					forwardTo: first.email
				})
			);
		});

		it("replaces a manual pick the new domain's provider doesn't offer", async () => {
			const api = setupApi({ user: admin, users: [admin, bob] });
			api.on("GET", "/api/providers", {
				body: [
					{ key: "Fake", domains: [{ domain: "example.test" }] },
					{ key: "Other", domains: [{ domain: "other.test" }] }
				]
			});
			api.on("GET", "/api/destinations", (req) => ({
				body: req.url.searchParams.get("provider") === "Other" ? [adminOwn, adminPlus] : everything
			}));
			const { user } = renderApp("/");
			const { dialog } = await openCreateDialog(user);
			await waitFor(() => expect(forwardToOf(dialog)).toHaveTextContent(adminPlus.email));

			await choose(user, dialog, /forward to/i, /first@example.test/);
			await choose(user, dialog, /domain/i, /other.test/);

			await waitFor(() => expect(forwardToOf(dialog)).toHaveTextContent(adminPlus.email));
		});

		it("stays empty until late destinations arrive, then uses the default", async () => {
			const api = setupApi({ user: bob });
			let release: () => void = () => undefined;
			const gate = new Promise<void>((resolve) => {
				release = resolve;
			});
			api.on("GET", "/api/destinations", async () => {
				await gate;
				return { body: [first, bobOwn, bobPlus] };
			});
			const { user } = renderApp("/");
			const { dialog } = await openCreateDialog(user);
			expect(forwardToOf(dialog)).not.toHaveTextContent("@");

			release();
			await waitFor(() => expect(forwardToOf(dialog)).toHaveTextContent(bobPlus.email));
		});

		it("uses the admin's own default before the users list arrives, and a newer one after", async () => {
			const api = setupApi({ user: admin });
			let release: () => void = () => undefined;
			const gate = new Promise<void>((resolve) => {
				release = resolve;
			});
			api.on("GET", "/api/destinations", { body: everything });
			api.on("GET", "/api/users", async () => {
				await gate;
				return { body: [{ ...admin, defaultForwardTo: first.email }, bob] };
			});
			const { user } = renderApp("/");
			const { dialog } = await openCreateDialog(user);
			await waitFor(() => expect(forwardToOf(dialog)).toHaveTextContent(adminPlus.email));

			release();
			await waitFor(() => expect(forwardToOf(dialog)).toHaveTextContent(first.email));
		});
	});

	it("closes and refreshes the list after a successful create", async () => {
		const created = makeAlias({ id: 77, localPart: "brave.otter.101" });
		let list = [makeAlias({ id: 1 })];
		const api = setupApi();
		api
			.on("GET", "/api/aliases", () => ({ body: list }))
			.on("POST", "/api/aliases", () => {
				list = [created, ...list];
				return { status: 201, body: created };
			});
		const { user } = renderApp("/");
		const { dialog } = await openCreateDialog(user);
		const listCallsBefore = api.calls("GET", "/api/aliases").length;

		await user.click(dialog.getByRole("button", { name: "Create address" }));

		expect(await screen.findByTestId("alias-row-77")).toBeInTheDocument();
		expect(api.calls("GET", "/api/aliases").length).toBeGreaterThan(listCallsBefore);
		await waitFor(() =>
			expect(screen.queryByRole("dialog", { name: "Create new address" })).not.toBeInTheDocument()
		);
		expect(
			await screen.findByText(
				"Created brave.otter.101@example.test and copied it to the clipboard."
			)
		).toBeInTheDocument();
	});

	describe("copying the new address", () => {
		function setClipboard(value: Partial<Clipboard> | undefined) {
			Object.defineProperty(navigator, "clipboard", { value, configurable: true, writable: true });
		}

		afterEach(() => {
			Reflect.deleteProperty(document, "execCommand");
		});

		function setupCreate() {
			const created = makeAlias({ id: 77, localPart: "brave.otter.101" });
			const api = setupApi();
			api.on("POST", "/api/aliases", { status: 201, body: created });
			return { api, created };
		}

		it("copies the address before refreshing the list", async () => {
			const { api, created } = setupCreate();
			const { user } = renderApp("/");
			const { dialog } = await openCreateDialog(user);
			const listCallsBefore = api.calls("GET", "/api/aliases").length;
			let listCallsAtCopy = -1;
			const writeText = jest.fn(() => {
				listCallsAtCopy = api.calls("GET", "/api/aliases").length;
				return Promise.resolve();
			});
			setClipboard({ writeText });

			await user.click(dialog.getByRole("button", { name: "Create address" }));

			expect(
				await screen.findByText(`Created ${created.address} and copied it to the clipboard.`)
			).toBeInTheDocument();
			expect(writeText).toHaveBeenCalledWith(created.address);
			expect(listCallsAtCopy).toBe(listCallsBefore);
		});

		it("still creates and closes, with a success toast, when the copy fails", async () => {
			const { api, created } = setupCreate();
			const { user } = renderApp("/");
			const { dialog } = await openCreateDialog(user);
			setClipboard({ writeText: jest.fn().mockRejectedValue(new Error("NotAllowedError")) });
			// Records whether the fallback's textarea was inside the dialog (its focus trap) when it ran.
			const insideDialog: boolean[] = [];
			const execCommand = jest.fn(() => {
				insideDialog.push(!!document.activeElement?.closest('[role="dialog"]'));
				return false;
			});
			Object.defineProperty(document, "execCommand", {
				value: execCommand,
				configurable: true,
				writable: true
			});

			await user.click(dialog.getByRole("button", { name: "Create address" }));

			const message = `Created ${created.address}. Couldn't copy it to the clipboard.`;
			const toast = await screen.findByText(message);
			expect(toast.closest(".MuiAlert-colorSuccess")).not.toBeNull();
			expect(execCommand).toHaveBeenCalledWith("copy");
			expect(insideDialog).toEqual([true]);
			expect(api.calls("POST", "/api/aliases")).toHaveLength(1);
			await waitFor(() =>
				expect(screen.queryByRole("dialog", { name: "Create new address" })).not.toBeInTheDocument()
			);
			expect(screen.queryByText(/provider error/i)).not.toBeInTheDocument();
		});
	});

	describe("reopening", () => {
		/** A suggestion endpoint that returns a different local part on every call. */
		function setupSequencedSuggestions() {
			const api = setupApi({ users: [adminUser, normalUser] });
			let n = 0;
			api.on("GET", "/api/aliases/suggestion", () => {
				n += 1;
				return { body: { localPart: `fresh.pick.${n}`, address: "" } };
			});
			return api;
		}

		async function openFresh(user: ReturnType<typeof renderApp>["user"], expected: string) {
			await user.click(await screen.findByRole("button", { name: "Create new address" }));
			const element = await screen.findByRole("dialog", { name: "Create new address" });
			const dialog = within(element);
			const address = await dialog.findByRole("textbox", { name: "Address" });
			await waitFor(() => expect(address).toHaveValue(expected));
			return { dialog, element, address };
		}

		async function dirtyTheForm(
			user: ReturnType<typeof renderApp>["user"],
			dialog: ReturnType<typeof within>,
			address: HTMLElement
		) {
			await user.clear(address);
			await user.type(address, "typed.by.me");
			await user.type(dialog.getByRole("textbox", { name: "Label" }), "Old label");
			await user.type(dialog.getByRole("textbox", { name: "Note" }), "Old note");
			await user.click(dialog.getByRole("combobox", { name: /owner/i }));
			await user.click(await screen.findByRole("option", { name: /bob@example.test/ }));
		}

		async function expectFreshForm(dialog: ReturnType<typeof within>) {
			expect(dialog.getByRole("textbox", { name: "Label" })).toHaveValue("");
			expect(dialog.getByRole("textbox", { name: "Note" })).toHaveValue("");
			expect(dialog.getByRole("combobox", { name: /owner/i })).toHaveTextContent("(you)");
			await waitFor(() =>
				expect(dialog.getByRole("combobox", { name: /forward to/i })).toHaveTextContent(
					"admin@example.test"
				)
			);
		}

		it("opens a fresh form with a new suggestion after a successful create", async () => {
			const api = setupSequencedSuggestions();
			api.on("POST", "/api/aliases", { status: 201, body: makeAlias({ id: 5 }) });
			const { user } = renderApp("/");

			const first = await openFresh(user, "fresh.pick.1");
			await dirtyTheForm(user, first.dialog, first.address);
			await user.click(first.dialog.getByRole("button", { name: "Create address" }));
			await waitFor(() => expect(first.element).not.toBeInTheDocument());

			const second = await openFresh(user, "fresh.pick.2");
			await expectFreshForm(second.dialog);
			expect(api.calls("GET", "/api/aliases/suggestion")).toHaveLength(2);

			// The edited flag is cleared too: a later suggestion still replaces the local part.
			await user.click(second.dialog.getByRole("button", { name: "Suggest another address" }));
			await waitFor(() => expect(second.address).toHaveValue("fresh.pick.3"));
		});

		it("opens a fresh form with a new suggestion after Cancel", async () => {
			const api = setupSequencedSuggestions();
			const { user } = renderApp("/");

			const first = await openFresh(user, "fresh.pick.1");
			await dirtyTheForm(user, first.dialog, first.address);
			await user.click(first.dialog.getByRole("button", { name: "Cancel" }));
			await waitFor(() => expect(first.element).not.toBeInTheDocument());

			const second = await openFresh(user, "fresh.pick.2");
			await expectFreshForm(second.dialog);
			expect(api.calls("GET", "/api/aliases/suggestion")).toHaveLength(2);
			expect(api.calls("POST", "/api/aliases")).toHaveLength(0);
		});

		it("is fresh even when reopened during the closing transition", async () => {
			const api = setupSequencedSuggestions();
			const { user } = renderApp("/");

			const first = await openFresh(user, "fresh.pick.1");
			await dirtyTheForm(user, first.dialog, first.address);
			await user.keyboard("{Escape}");
			// MUI keeps closed content mounted until the exit transition ends; reopen before then.
			// The page behind is still aria-hidden, and user-event would wait out the transition.
			fireEvent.click(screen.getByRole("button", { name: "Create new address", hidden: true }));

			const dialog = within(await screen.findByRole("dialog", { name: "Create new address" }));
			await waitFor(() =>
				expect(dialog.getByRole("textbox", { name: "Address" })).toHaveValue("fresh.pick.2")
			);
			await expectFreshForm(dialog);
			expect(api.calls("GET", "/api/aliases/suggestion")).toHaveLength(2);
		});
	});
});
