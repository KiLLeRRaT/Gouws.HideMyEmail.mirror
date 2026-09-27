import { useId, useState } from "react";
import Alert from "@mui/material/Alert";
import Box from "@mui/material/Box";
import Button from "@mui/material/Button";
import CircularProgress from "@mui/material/CircularProgress";
import DialogActions from "@mui/material/DialogActions";
import DialogContent from "@mui/material/DialogContent";
import DialogTitle from "@mui/material/DialogTitle";
import IconButton from "@mui/material/IconButton";
import Stack from "@mui/material/Stack";
import Typography from "@mui/material/Typography";
import SyncIcon from "@mui/icons-material/Sync";
import { isApiError } from "../api/client";
import { syncApi } from "../api/endpoints";
import { errorMessage } from "../api/problem";
import { useRefreshAliases } from "../hooks/useApiData";
import { useCompactLayout } from "../hooks/useCompactLayout";
import type { SyncResultDto } from "../models/api";
import { ResponsiveDialog } from "./ResponsiveDialog";

type SyncState =
	| { status: "idle" }
	| { status: "running" }
	| { status: "done"; result: SyncResultDto }
	| { status: "failed"; message: string };

const summaryRows: { key: keyof Omit<SyncResultDto, "errors">; label: string }[] = [
	{ key: "imported", label: "Imported" },
	{ key: "updated", label: "Updated" },
	{ key: "unchanged", label: "Unchanged" },
	{ key: "skipped", label: "Skipped" },
	{ key: "missingAtProvider", label: "Missing at provider" }
];

/** Admin-only: pull rules from every enabled provider, then show what changed. */
export function SyncButton() {
	const titleId = useId();
	const compact = useCompactLayout();
	const refreshAliases = useRefreshAliases();
	const [state, setState] = useState<SyncState>({ status: "idle" });

	const run = async () => {
		setState({ status: "running" });
		try {
			const result = await syncApi.run();
			setState({ status: "done", result });
			void refreshAliases();
		} catch (error) {
			const message = isApiError(error, 502)
				? `Provider error: ${error.problem?.detail || error.problem?.title || "sync failed."}`
				: errorMessage(error, "Sync failed.");
			setState({ status: "failed", message });
		}
	};

	const running = state.status === "running";

	return (
		<>
			{compact ? (
				// Icon-only beside the page heading on phones; the label stays the accessible name.
				<IconButton
					color="primary"
					aria-label="Sync from provider"
					onClick={() => void run()}
					disabled={running}
				>
					<SyncIcon />
				</IconButton>
			) : (
				<Button
					variant="outlined"
					startIcon={<SyncIcon />}
					onClick={() => void run()}
					disabled={running}
				>
					Sync from provider
				</Button>
			)}
			<ResponsiveDialog
				open={state.status !== "idle"}
				onClose={running ? undefined : () => setState({ status: "idle" })}
				aria-labelledby={titleId}
				maxWidth="xs"
			>
				<DialogTitle id={titleId}>
					{running ? "Syncing…" : state.status === "failed" ? "Sync failed" : "Sync complete"}
				</DialogTitle>
				<DialogContent>
					<Box aria-live="polite">
						{state.status === "running" ? (
							<Stack direction="row" spacing={2} sx={{ alignItems: "center", py: 2 }}>
								<CircularProgress size={24} aria-label="Syncing" />
								<Typography>Fetching rules from the provider…</Typography>
							</Stack>
						) : undefined}
						{state.status === "failed" ? (
							<Alert severity="error" role="alert">
								{state.message}
							</Alert>
						) : undefined}
						{state.status === "done" ? <SyncSummary result={state.result} /> : undefined}
					</Box>
				</DialogContent>
				<DialogActions>
					{state.status === "failed" ? (
						<Button onClick={() => void run()}>Try again</Button>
					) : undefined}
					<Button
						onClick={() => setState({ status: "idle" })}
						disabled={running}
						variant="contained"
					>
						Close
					</Button>
				</DialogActions>
			</ResponsiveDialog>
		</>
	);
}

function SyncSummary({ result }: { result: SyncResultDto }) {
	return (
		<Stack spacing={2}>
			<Box
				component="dl"
				aria-label="Sync summary"
				data-testid="sync-summary"
				sx={{
					display: "grid",
					gridTemplateColumns: "1fr max-content",
					rowGap: 0.75,
					m: 0,
					"& dd": { m: 0, fontWeight: 600, textAlign: "right" }
				}}
			>
				{summaryRows.map((row) => (
					<Box key={row.key} sx={{ display: "contents" }}>
						<Typography component="dt">{row.label}</Typography>
						<Typography component="dd">{result[row.key]}</Typography>
					</Box>
				))}
			</Box>
			{result.errors.length > 0 ? (
				<Alert severity="warning">
					<Typography variant="subtitle2" component="p">
						{result.errors.length === 1 ? "1 error" : `${result.errors.length} errors`}
					</Typography>
					<ul style={{ margin: 0, paddingLeft: "1.25em" }}>
						{result.errors.map((message, i) => (
							<li key={i}>{message}</li>
						))}
					</ul>
				</Alert>
			) : undefined}
		</Stack>
	);
}
