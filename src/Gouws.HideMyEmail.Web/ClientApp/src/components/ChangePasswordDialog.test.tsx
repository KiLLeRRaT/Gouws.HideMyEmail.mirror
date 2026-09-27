import { screen, waitFor, within } from "@testing-library/react";
import { normalUser } from "../testUtils/fixtures";
import { problem } from "../testUtils/mockApi";
import { renderApp, setupApi } from "../testUtils/renderApp";

async function openDialog(user: ReturnType<typeof renderApp>["user"]) {
	await user.click(await screen.findByRole("button", { name: /account menu for bob/i }));
	await user.click(screen.getByRole("menuitem", { name: "Change password" }));
	return within(await screen.findByRole("dialog", { name: "Change password" }));
}

describe("change password", () => {
	it("validates length and confirmation before posting", async () => {
		const api = setupApi({ user: normalUser });
		const { user } = renderApp("/");
		const dialog = await openDialog(user);

		await user.type(dialog.getByLabelText(/^current password/i), "old-password-1");
		await user.type(dialog.getByLabelText(/^new password/i), "short");
		await user.type(dialog.getByLabelText(/^confirm new password/i), "different");
		await user.click(dialog.getByRole("button", { name: "Change password" }));

		expect(await dialog.findByText("Use at least 12 characters.")).toBeInTheDocument();
		expect(dialog.getByText("Passwords don't match.")).toBeInTheDocument();
		expect(api.calls("POST", "/api/auth/change-password")).toHaveLength(0);
	});

	it("posts current + new password and confirms", async () => {
		const api = setupApi({ user: normalUser });
		api.on("POST", "/api/auth/change-password", { status: 204 });
		const { user } = renderApp("/");
		const dialog = await openDialog(user);

		await user.type(dialog.getByLabelText(/^current password/i), "old-password-1");
		await user.type(dialog.getByLabelText(/^new password/i), "new-password-12");
		await user.type(dialog.getByLabelText(/^confirm new password/i), "new-password-12");
		await user.click(dialog.getByRole("button", { name: "Change password" }));

		expect(await screen.findByText("Password changed.")).toBeInTheDocument();
		expect(api.calls("POST", "/api/auth/change-password")[0]?.body).toEqual({
			currentPassword: "old-password-1",
			newPassword: "new-password-12"
		});
		await waitFor(() =>
			expect(screen.queryByRole("dialog", { name: "Change password" })).not.toBeInTheDocument()
		);
	});

	it("shows the server's 400 errors", async () => {
		const api = setupApi({ user: normalUser });
		api.on(
			"POST",
			"/api/auth/change-password",
			problem(400, "One or more validation errors occurred.", undefined, {
				PasswordMismatch: ["Incorrect password."]
			})
		);
		const { user } = renderApp("/");
		const dialog = await openDialog(user);

		await user.type(dialog.getByLabelText(/^current password/i), "wrong-password");
		await user.type(dialog.getByLabelText(/^new password/i), "new-password-12");
		await user.type(dialog.getByLabelText(/^confirm new password/i), "new-password-12");
		await user.click(dialog.getByRole("button", { name: "Change password" }));

		expect(await dialog.findByRole("alert")).toHaveTextContent("Incorrect password.");
		expect(screen.getByRole("dialog", { name: "Change password" })).toBeInTheDocument();
	});
});
