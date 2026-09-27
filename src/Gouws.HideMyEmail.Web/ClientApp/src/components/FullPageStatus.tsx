import Alert from "@mui/material/Alert";
import Box from "@mui/material/Box";
import Button from "@mui/material/Button";
import CircularProgress from "@mui/material/CircularProgress";
import { errorMessage } from "../api/problem";

export type FullPageStatusProps =
	{ kind: "loading" } | { kind: "error"; error: unknown; onRetry: () => void };

export function FullPageStatus(props: FullPageStatusProps) {
	return (
		<Box component="main" sx={{ minHeight: "100dvh", display: "grid", placeItems: "center", p: 2 }}>
			{props.kind === "loading" ? (
				<CircularProgress aria-label="Loading" />
			) : (
				<Alert
					severity="error"
					action={
						<Button color="inherit" size="small" onClick={props.onRetry}>
							Retry
						</Button>
					}
				>
					{errorMessage(props.error, "Couldn't reach the server.")}
				</Alert>
			)}
		</Box>
	);
}
