import { StrictMode } from "react";
import { createRoot } from "react-dom/client";
import { BrowserRouter } from "react-router-dom";
import { AppProviders } from "./AppProviders";
import { AppRoutes } from "./Routes";

const container = document.getElementById("root");
if (!container) {
	throw new Error("Missing #root element in index.html.");
}

createRoot(container).render(
	<StrictMode>
		<AppProviders>
			<BrowserRouter>
				<AppRoutes />
			</BrowserRouter>
		</AppProviders>
	</StrictMode>
);
