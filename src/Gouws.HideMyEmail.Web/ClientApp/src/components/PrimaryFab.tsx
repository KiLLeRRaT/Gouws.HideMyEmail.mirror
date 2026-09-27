import type { ReactNode } from "react";
import Fab from "@mui/material/Fab";
import { safeInset } from "../utils/safeArea";

export interface PrimaryFabProps {
	/** Accessible name; the same words as the desktop button it replaces. */
	label: string;
	icon: ReactNode;
	onClick: () => void;
}

/**
 * The page's primary action on phones, bottom-right in thumb reach and clear of the home
 * indicator. Pages that use it add bottom padding so it never hides the last row's controls.
 */
export function PrimaryFab({ label, icon, onClick }: PrimaryFabProps) {
	return (
		<Fab
			color="primary"
			aria-label={label}
			onClick={onClick}
			sx={{
				position: "fixed",
				bottom: "calc(16px + env(safe-area-inset-bottom, 0px))",
				right: safeInset("right", 16)
			}}
		>
			{icon}
		</Fab>
	);
}

/** Bottom padding (theme spacing units) that keeps content scrollable past the FAB. */
export const FAB_CLEARANCE = 11;
