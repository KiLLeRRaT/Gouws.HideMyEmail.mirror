import { useCallback, useMemo, useState, type ReactNode } from "react";
import Alert, { type AlertColor } from "@mui/material/Alert";
import Snackbar from "@mui/material/Snackbar";
import { NotificationContext } from "../hooks/useNotify";
import { EmailAddress } from "./EmailAddress";

interface Notice {
	key: number;
	message: string;
	severity: AlertColor;
}

/**
 * One snackbar for the whole app. Outcomes ("Copied", "Saved", "Sync failed") go here; problems
 * the user must fix in a form stay inline next to the field instead.
 */
export function NotificationProvider({ children }: { children: ReactNode }) {
	const [notice, setNotice] = useState<Notice | null>(null);
	const [open, setOpen] = useState(false);

	const notify = useCallback((message: string, severity: AlertColor = "success") => {
		setNotice({ key: Date.now(), message, severity });
		setOpen(true);
	}, []);

	const value = useMemo(() => ({ notify }), [notify]);

	return (
		<NotificationContext.Provider value={value}>
			{children}
			<Snackbar
				key={notice?.key}
				open={open}
				autoHideDuration={notice?.severity === "error" ? 8000 : 4000}
				onClose={(_event, reason) => {
					if (reason !== "clickaway") {
						setOpen(false);
					}
				}}
				anchorOrigin={{ vertical: "bottom", horizontal: "center" }}
			>
				{notice ? (
					<Alert
						onClose={() => setOpen(false)}
						severity={notice.severity}
						variant="filled"
						// Messages often carry a long address; let it wrap instead of clipping.
						sx={{ width: "100%", "& .MuiAlert-message": { minWidth: 0, overflowWrap: "anywhere" } }}
					>
						{/* Messages often name an address; this lets it wrap at "." / "@". */}
						<EmailAddress address={notice.message} />
					</Alert>
				) : undefined}
			</Snackbar>
		</NotificationContext.Provider>
	);
}
