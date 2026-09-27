import { useId, type ReactNode } from "react";
import Alert from "@mui/material/Alert";
import Button from "@mui/material/Button";
import DialogActions from "@mui/material/DialogActions";
import DialogContent from "@mui/material/DialogContent";
import DialogContentText from "@mui/material/DialogContentText";
import DialogTitle from "@mui/material/DialogTitle";
import { ResponsiveDialog } from "./ResponsiveDialog";

export interface ConfirmDialogProps {
	open: boolean;
	title: ReactNode;
	children: ReactNode;
	confirmLabel: string;
	onConfirm: () => void;
	onCancel: () => void;
	busy?: boolean;
	/** Shown above the actions, e.g. why the server refused. */
	error?: string | null;
	destructive?: boolean;
}

export function ConfirmDialog({
	open,
	title,
	children,
	confirmLabel,
	onConfirm,
	onCancel,
	busy = false,
	error,
	destructive = false
}: ConfirmDialogProps) {
	const titleId = useId();
	const descriptionId = useId();

	return (
		<ResponsiveDialog
			open={open}
			onClose={busy ? undefined : onCancel}
			aria-labelledby={titleId}
			aria-describedby={descriptionId}
			maxWidth="xs"
		>
			<DialogTitle id={titleId} sx={{ overflowWrap: "anywhere" }}>
				{title}
			</DialogTitle>
			<DialogContent>
				<DialogContentText id={descriptionId} component="div">
					{children}
				</DialogContentText>
				{error ? (
					<Alert severity="error" role="alert" sx={{ mt: 2 }}>
						{error}
					</Alert>
				) : undefined}
			</DialogContent>
			<DialogActions>
				<Button onClick={onCancel} disabled={busy} autoFocus>
					Cancel
				</Button>
				<Button
					onClick={onConfirm}
					disabled={busy}
					color={destructive ? "error" : "primary"}
					variant="contained"
				>
					{busy ? `${confirmLabel}…` : confirmLabel}
				</Button>
			</DialogActions>
		</ResponsiveDialog>
	);
}
