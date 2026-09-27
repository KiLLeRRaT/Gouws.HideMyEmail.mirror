import type { ReactElement } from "react";
import { Navigate, Route, Routes, useLocation } from "react-router-dom";
import { AppShell } from "./components/AppShell";
import { FullPageStatus } from "./components/FullPageStatus";
import { useAuth } from "./hooks/useAuth";
import { AliasesPage } from "./pages/AliasesPage";
import { LoginPage } from "./pages/LoginPage";
import { NotFoundPage } from "./pages/NotFoundPage";
import { UsersPage } from "./pages/UsersPage";

export interface LoginLocationState {
	from?: string;
}

function ProtectedLayout() {
	const { state } = useAuth();
	const location = useLocation();

	switch (state.status) {
		case "loading":
			return <FullPageStatus kind="loading" />;
		case "error":
			return <FullPageStatus kind="error" error={state.error} onRetry={state.retry} />;
		case "unauthenticated": {
			const from = `${location.pathname}${location.search}`;
			const loginState: LoginLocationState = { from };
			return <Navigate to="/login" replace state={loginState} />;
		}
		case "authenticated":
			return <AppShell />;
	}
}

function AdminOnly({ children }: { children: ReactElement }) {
	const { state } = useAuth();
	if (state.status === "authenticated" && !state.user.isAdmin) {
		return <Navigate to="/" replace />;
	}
	return children;
}

export function AppRoutes() {
	return (
		<Routes>
			<Route path="/login" element={<LoginPage />} />
			<Route element={<ProtectedLayout />}>
				<Route index element={<AliasesPage />} />
				<Route
					path="users"
					element={
						<AdminOnly>
							<UsersPage />
						</AdminOnly>
					}
				/>
				<Route path="*" element={<NotFoundPage />} />
			</Route>
		</Routes>
	);
}
