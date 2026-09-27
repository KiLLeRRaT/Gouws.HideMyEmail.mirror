import { createContext, useContext } from "react";
import type { AlertColor } from "@mui/material/Alert";

export interface NotificationContextValue {
	notify: (message: string, severity?: AlertColor) => void;
}

export const NotificationContext = createContext<NotificationContextValue | null>(null);

export function useNotify(): NotificationContextValue["notify"] {
	const value = useContext(NotificationContext);
	if (!value) {
		throw new Error("useNotify must be used inside <NotificationProvider>.");
	}
	return value.notify;
}
