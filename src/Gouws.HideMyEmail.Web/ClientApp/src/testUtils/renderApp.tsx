import { render } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter, useLocation } from "react-router-dom";
import { AppProviders } from "../AppProviders";
import type { AliasDto, UserDto, VersionDto } from "../models/api";
import { AppRoutes } from "../Routes";
import { adminUser, destinations, devVersion, providers } from "./fixtures";
import { installMockApi, problem, type MockApi } from "./mockApi";

export interface SetupOptions {
	/** Signed-in user, or `null` for signed out (me → 401). */
	user?: UserDto | null;
	aliases?: AliasDto[];
	users?: UserDto[];
	version?: VersionDto;
}

/** Install a mock backend with sensible defaults. Override routes with `api.on(...)`. */
export function setupApi({
	user = adminUser,
	aliases = [],
	users,
	version = devVersion
}: SetupOptions = {}): MockApi {
	const api = installMockApi();
	api
		.on("GET", "/api/auth/me", () => (user ? { body: user } : problem(401, "Unauthorized")))
		.on("GET", "/api/version", { body: version })
		.on("GET", "/api/providers", { body: providers })
		.on("GET", "/api/destinations", { body: destinations })
		.on("GET", "/api/aliases", { body: aliases })
		.on("GET", "/api/users", { body: users ?? (user ? [user] : []) })
		.on("GET", /^\/api\/users\/[^/]+\/destinations$/, { body: destinations })
		.on("GET", "/api/aliases/suggestion", (req) => {
			const domain = req.url.searchParams.get("domain") ?? "";
			return { body: { localPart: "brave.otter.101", address: `brave.otter.101@${domain}` } };
		});
	return api;
}

function LocationProbe() {
	const location = useLocation();
	return (
		<div data-testid="location" hidden>
			{location.pathname}
			{location.search}
		</div>
	);
}

/** Render the whole app (providers + routes) at `route`, with an isolated SWR cache. */
export function renderApp(route = "/") {
	const user = userEvent.setup();
	const result = render(
		<AppProviders swrConfig={{ provider: () => new Map(), dedupingInterval: 0 }}>
			<MemoryRouter initialEntries={[route]}>
				<AppRoutes />
				<LocationProbe />
			</MemoryRouter>
		</AppProviders>
	);
	return { user, ...result };
}
