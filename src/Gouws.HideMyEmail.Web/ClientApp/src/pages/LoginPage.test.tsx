import { screen, waitFor } from "@testing-library/react";
import { adminUser, normalUser } from "../testUtils/fixtures";
import { problem } from "../testUtils/mockApi";
import { renderApp, setupApi } from "../testUtils/renderApp";

describe("login flow", () => {
	it("redirects a signed-out visitor to the login page", async () => {
		setupApi({ user: null });
		renderApp("/");
		expect(await screen.findByRole("heading", { name: "Hide My Email" })).toBeInTheDocument();
		expect(screen.getByTestId("location")).toHaveTextContent("/login");
	});

	it("posts email + password and lands on the aliases page", async () => {
		let signedIn = false;
		const api = setupApi({ user: null });
		api
			.on("GET", "/api/auth/me", () =>
				signedIn ? { body: normalUser } : problem(401, "Unauthorized")
			)
			.on("POST", "/api/auth/login", () => {
				signedIn = true;
				return { status: 204 };
			});
		const { user } = renderApp("/");

		await user.type(await screen.findByLabelText(/^email/i), "bob@example.test");
		await user.type(screen.getByLabelText(/^password/i), "correct horse battery");
		await user.click(screen.getByRole("button", { name: "Sign in" }));

		expect(await screen.findByRole("heading", { name: "Aliases" })).toBeInTheDocument();
		expect(api.calls("POST", "/api/auth/login")[0]?.body).toEqual({
			email: "bob@example.test",
			password: "correct horse battery"
		});
		expect(screen.getByRole("button", { name: /account menu for bob/i })).toBeInTheDocument();
	});

	it("shows a generic error on 401 and stays on the login page", async () => {
		const api = setupApi({ user: null });
		api.on("POST", "/api/auth/login", problem(401, "Unauthorized"));
		const { user } = renderApp("/login");

		await user.type(await screen.findByLabelText(/^email/i), "bob@example.test");
		await user.type(screen.getByLabelText(/^password/i), "wrong");
		await user.click(screen.getByRole("button", { name: "Sign in" }));

		expect(await screen.findByRole("alert")).toHaveTextContent(/incorrect email or password/i);
		expect(screen.getByTestId("location")).toHaveTextContent("/login");
	});

	it("validates the email and password before calling the API", async () => {
		const api = setupApi({ user: null });
		const { user } = renderApp("/login");

		await user.type(await screen.findByLabelText(/^email/i), "not-an-email");
		await user.click(screen.getByRole("button", { name: "Sign in" }));

		expect(await screen.findByText("Enter a valid email.")).toBeInTheDocument();
		expect(screen.getByText("Enter your password.")).toBeInTheDocument();
		expect(screen.getByLabelText(/^email/i)).toHaveAttribute("aria-invalid", "true");
		expect(api.calls("POST", "/api/auth/login")).toHaveLength(0);
	});

	it("drops back to login when any call returns 401 mid-session", async () => {
		const api = setupApi({ user: adminUser });
		api.on("GET", "/api/aliases", problem(401, "Unauthorized"));
		renderApp("/");

		expect(await screen.findByRole("button", { name: "Sign in" })).toBeInTheDocument();
		await waitFor(() => expect(screen.getByTestId("location")).toHaveTextContent("/login"));
	});

	it("signs out from the account menu", async () => {
		const api = setupApi({ user: adminUser });
		api.on("POST", "/api/auth/logout", { status: 204 });
		const { user } = renderApp("/");

		await user.click(await screen.findByRole("button", { name: /account menu for ada admin/i }));
		await user.click(screen.getByRole("menuitem", { name: "Sign out" }));

		expect(await screen.findByRole("button", { name: "Sign in" })).toBeInTheDocument();
		expect(api.calls("POST", "/api/auth/logout")).toHaveLength(1);
	});
});
