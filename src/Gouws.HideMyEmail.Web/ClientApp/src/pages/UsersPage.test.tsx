import { screen, waitFor, within } from "@testing-library/react";
import type { UserDto } from "../models/api";
import { adminUser, normalUser } from "../testUtils/fixtures";
import { problem } from "../testUtils/mockApi";
import { renderApp, setupApi } from "../testUtils/renderApp";

function setupUsersApi(initial: UserDto[] = [adminUser, normalUser]) {
	let users = initial;
	const api = setupApi({ user: adminUser });
	api
		.on("GET", "/api/users", () => ({ body: users }))
		.on("POST", "/api/users", (req) => {
			const body = req.body as { email: string; displayName?: string; isAdmin: boolean };
			const created: UserDto = {
				id: "u-new",
				email: body.email,
				displayName: body.displayName ?? null,
				roles: [body.isAdmin ? "Admin" : "User"],
				isAdmin: body.isAdmin,
				createdUtc: "2026-09-27T00:00:00Z",
				aliasCount: 0
			};
			users = [...users, created];
			return { status: 201, body: created };
		})
		.on("PATCH", /^\/api\/users\/[^/]+$/, (req) => {
			const id = decodeURIComponent(req.path.split("/").pop() ?? "");
			const patch = req.body as Partial<UserDto>;
			users = users.map((u) => (u.id === id ? { ...u, ...patch } : u));
			return { body: users.find((u) => u.id === id) };
		})
		.on("DELETE", /^\/api\/users\/[^/]+$/, (req) => {
			const id = decodeURIComponent(req.path.split("/").pop() ?? "");
			users = users.filter((u) => u.id !== id);
			return { status: 204 };
		});
	return api;
}

describe("users page", () => {
	it("is reachable from the admin nav and lists users", async () => {
		setupUsersApi();
		const { user } = renderApp("/");

		await user.click(await screen.findByRole("link", { name: "Users" }));

		expect(await screen.findByRole("heading", { name: "Users" })).toBeInTheDocument();
		const bob = within(await screen.findByTestId(`user-row-${normalUser.id}`));
		expect(bob.getByText("bob@example.test")).toBeInTheDocument();
		expect(bob.getByText("User")).toBeInTheDocument();
		const me = within(screen.getByTestId(`user-row-${adminUser.id}`));
		expect(me.getByText("Admin")).toBeInTheDocument();
		expect(me.getByText("(you)")).toBeInTheDocument();
	});

	it("creates a user, enforcing the 12-character password minimum", async () => {
		const api = setupUsersApi();
		const { user } = renderApp("/users");

		await user.click(await screen.findByRole("button", { name: "Add user" }));
		const dialog = within(await screen.findByRole("dialog", { name: "Add user" }));
		await user.type(dialog.getByRole("textbox", { name: "Email" }), "carol@example.test");
		await user.type(dialog.getByRole("textbox", { name: "Display name" }), "Carol");
		await user.type(dialog.getByLabelText(/^password/i), "short");
		await user.click(dialog.getByRole("switch", { name: "Administrator" }));
		await user.click(dialog.getByRole("button", { name: "Add user" }));

		expect(await dialog.findByText("Use at least 12 characters.")).toBeInTheDocument();
		expect(api.calls("POST", "/api/users")).toHaveLength(0);

		await user.clear(dialog.getByLabelText(/^password/i));
		await user.type(dialog.getByLabelText(/^password/i), "a-long-enough-pw");
		await user.click(dialog.getByRole("button", { name: "Add user" }));

		expect(await screen.findByTestId("user-row-u-new")).toHaveTextContent("carol@example.test");
		expect(api.calls("POST", "/api/users")[0]?.body).toEqual({
			email: "carol@example.test",
			displayName: "Carol",
			password: "a-long-enough-pw",
			isAdmin: true
		});
	});

	it("shows a 409 on create against the email field", async () => {
		const api = setupUsersApi();
		api.on("POST", "/api/users", problem(409, "Conflict", "Email is already taken."));
		const { user } = renderApp("/users");

		await user.click(await screen.findByRole("button", { name: "Add user" }));
		const dialog = within(await screen.findByRole("dialog", { name: "Add user" }));
		await user.type(dialog.getByRole("textbox", { name: "Email" }), "bob@example.test");
		await user.type(dialog.getByLabelText(/^password/i), "a-long-enough-pw");
		await user.click(dialog.getByRole("button", { name: "Add user" }));

		expect(await dialog.findByText("Email is already taken.")).toBeInTheDocument();
		expect(dialog.getByRole("textbox", { name: "Email" })).toHaveAttribute("aria-invalid", "true");
	});

	it("edits display name, admin flag and resets the password", async () => {
		const api = setupUsersApi();
		const { user } = renderApp("/users");

		await user.click(await screen.findByRole("button", { name: "Edit user bob@example.test" }));
		const dialog = within(await screen.findByRole("dialog", { name: "Edit bob@example.test" }));
		const name = dialog.getByRole("textbox", { name: "Display name" });
		await user.clear(name);
		await user.type(name, "Robert");
		await user.click(dialog.getByRole("switch", { name: "Administrator" }));
		await user.type(dialog.getByLabelText(/^new password/i), "brand-new-password");
		await user.click(dialog.getByRole("button", { name: "Save" }));

		await waitFor(() => expect(api.calls("PATCH", `/api/users/${normalUser.id}`)).toHaveLength(1));
		expect(api.calls("PATCH", `/api/users/${normalUser.id}`)[0]?.body).toEqual({
			displayName: "Robert",
			isAdmin: true,
			password: "brand-new-password"
		});
		expect(
			await within(screen.getByTestId(`user-row-${normalUser.id}`)).findByText("Robert")
		).toBeInTheDocument();
	});

	it("shows the last-admin 409 when demoting", async () => {
		const api = setupUsersApi();
		api.on(
			"PATCH",
			`/api/users/${adminUser.id}`,
			problem(409, "Conflict", "The last administrator can't be demoted.")
		);
		const { user } = renderApp("/users");

		await user.click(await screen.findByRole("button", { name: "Edit user admin@example.test" }));
		const dialog = within(await screen.findByRole("dialog", { name: "Edit admin@example.test" }));
		await user.click(dialog.getByRole("switch", { name: "Administrator" }));
		await user.click(dialog.getByRole("button", { name: "Save" }));

		expect(await dialog.findByRole("alert")).toHaveTextContent(
			"The last administrator can't be demoted."
		);
	});

	it("deletes a user after confirmation", async () => {
		const api = setupUsersApi();
		const { user } = renderApp("/users");

		await user.click(await screen.findByRole("button", { name: "Delete user bob@example.test" }));
		const confirm = within(await screen.findByRole("dialog", { name: "Delete bob@example.test?" }));
		await user.click(confirm.getByRole("button", { name: "Delete" }));

		await waitFor(() =>
			expect(screen.queryByTestId(`user-row-${normalUser.id}`)).not.toBeInTheDocument()
		);
		expect(api.calls("DELETE", `/api/users/${normalUser.id}`)).toHaveLength(1);
	});

	it.each([
		["owns aliases", "User still owns 3 aliases."],
		["last admin", "Can't delete the last administrator."],
		["self", "You can't delete yourself."]
	])("keeps the confirm dialog open with the 409 (%s) message", async (_case, detail) => {
		const api = setupUsersApi();
		api.on("DELETE", `/api/users/${normalUser.id}`, problem(409, "Conflict", detail));
		const { user } = renderApp("/users");

		await user.click(await screen.findByRole("button", { name: "Delete user bob@example.test" }));
		const confirm = within(await screen.findByRole("dialog", { name: "Delete bob@example.test?" }));
		await user.click(confirm.getByRole("button", { name: "Delete" }));

		expect(await confirm.findByRole("alert")).toHaveTextContent(detail);
		expect(screen.getByTestId(`user-row-${normalUser.id}`)).toBeInTheDocument();
	});

	it("falls back to a helpful 409 message when the server sends no detail", async () => {
		const api = setupUsersApi([adminUser, { ...normalUser, aliasCount: 2 }]);
		api.on("DELETE", `/api/users/${normalUser.id}`, { status: 409 });
		const { user } = renderApp("/users");

		await user.click(await screen.findByRole("button", { name: "Delete user bob@example.test" }));
		const confirm = within(await screen.findByRole("dialog", { name: "Delete bob@example.test?" }));
		await user.click(confirm.getByRole("button", { name: "Delete" }));

		expect(await confirm.findByRole("alert")).toHaveTextContent(
			"bob@example.test still owns 2 aliases."
		);
	});
});
