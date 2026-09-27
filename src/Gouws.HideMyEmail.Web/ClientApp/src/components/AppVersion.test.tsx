import { act, screen, waitFor, within } from "@testing-library/react";
import { devVersion } from "../testUtils/fixtures";
import { problem } from "../testUtils/mockApi";
import { emulatePhoneViewport } from "../testUtils/phoneViewport";
import { renderApp, setupApi } from "../testUtils/renderApp";

async function banner() {
	await screen.findByRole("heading", { name: "Aliases", level: 1 });
	return within(screen.getByRole("banner"));
}

/** Let a settled fetch reach SWR and re-render. */
async function flush() {
	await act(async () => {
		await new Promise((resolve) => setTimeout(resolve, 0));
	});
}

describe("app version in the header", () => {
	it("shows v{version} with the informational version as tooltip and accessible text", async () => {
		setupApi();
		renderApp("/");
		const header = await banner();

		const version = await header.findByText("v1.0.0");
		expect(version).toHaveAttribute("title", "1.0.0+Branch.master.Sha.abc");
		expect(header.getByText("Version 1.0.0+Branch.master.Sha.abc")).toBeInTheDocument();
	});

	it("renders nothing when /api/version fails", async () => {
		const api = setupApi();
		api.on("GET", "/api/version", problem(500, "Server error"));
		renderApp("/");
		const header = await banner();

		await waitFor(() => expect(api.calls("GET", "/api/version")).toHaveLength(1));
		await flush();
		expect(header.queryByText(/^v\d/)).not.toBeInTheDocument();
		expect(header.queryByText(/^Version /)).not.toBeInTheDocument();
		expect(header.queryByText(/Environment/)).not.toBeInTheDocument();
	});

	it("never calls /api/version on the login page", async () => {
		const api = setupApi({ user: null });
		renderApp("/login");

		expect(await screen.findByRole("button", { name: "Sign in" })).toBeInTheDocument();
		await flush();
		expect(api.calls("GET", "/api/version")).toHaveLength(0);
		expect(screen.queryByText(/^v\d/)).not.toBeInTheDocument();
	});
});

describe("environment chip", () => {
	it("shows the environment outside production", async () => {
		setupApi();
		renderApp("/");
		const header = await banner();

		const label = await header.findByText("Development");
		expect(label.closest(".MuiChip-root")).toHaveAttribute("title", "Development");
		expect(header.getByText("Environment: Development")).toBeInTheDocument();
	});

	it("is absent in production", async () => {
		setupApi({ version: { ...devVersion, environment: "Production", isProduction: true } });
		renderApp("/");
		const header = await banner();

		expect(await header.findByText("v1.0.0")).toBeInTheDocument();
		expect(header.queryByText(/Production|Environment/)).not.toBeInTheDocument();
	});

	it("abbreviates on a phone and keeps the full name for screen readers", async () => {
		const restore = emulatePhoneViewport();
		try {
			setupApi({ version: { ...devVersion, environment: "Staging" } });
			renderApp("/");
			const header = await banner();

			expect(await header.findByText("STG")).toBeInTheDocument();
			expect(header.getByText("Environment: Staging")).toBeInTheDocument();
			expect(header.getByText("STG").closest(".MuiChip-root")).toHaveAttribute("title", "Staging");
		} finally {
			restore();
		}
	});
});
