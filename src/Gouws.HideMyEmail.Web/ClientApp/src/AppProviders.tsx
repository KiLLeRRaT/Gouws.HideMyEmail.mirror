import type { ReactNode } from "react";
import CssBaseline from "@mui/material/CssBaseline";
import { ThemeProvider } from "@mui/material/styles";
import { SWRConfig, type SWRConfiguration } from "swr";
import { apiRequest } from "./api/client";
import { AuthProvider } from "./auth/AuthProvider";
import { NotificationProvider } from "./components/NotificationProvider";
import { theme } from "./theme";

const swrDefaults: SWRConfiguration = {
	fetcher: (key: string) => apiRequest(key),
	// A 4xx won't fix itself on retry; transient failures show a Retry button instead.
	shouldRetryOnError: false
};

export interface AppProvidersProps {
	children: ReactNode;
	/** Test seam: e.g. `{ provider: () => new Map(), dedupingInterval: 0 }` for cache isolation. */
	swrConfig?: SWRConfiguration;
}

export function AppProviders({ children, swrConfig }: AppProvidersProps) {
	return (
		<ThemeProvider theme={theme}>
			<CssBaseline enableColorScheme />
			<SWRConfig value={{ ...swrDefaults, ...swrConfig }}>
				<NotificationProvider>
					<AuthProvider>{children}</AuthProvider>
				</NotificationProvider>
			</SWRConfig>
		</ThemeProvider>
	);
}
