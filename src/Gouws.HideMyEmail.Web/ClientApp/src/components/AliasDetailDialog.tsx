import { useId, useState } from "react";
import Alert from "@mui/material/Alert";
import Box from "@mui/material/Box";
import Button from "@mui/material/Button";
import DialogActions from "@mui/material/DialogActions";
import DialogContent from "@mui/material/DialogContent";
import DialogTitle from "@mui/material/DialogTitle";
import FormControlLabel from "@mui/material/FormControlLabel";
import Stack from "@mui/material/Stack";
import Switch from "@mui/material/Switch";
import TextField from "@mui/material/TextField";
import Typography from "@mui/material/Typography";
import DeleteOutlineIcon from "@mui/icons-material/DeleteOutline";
import { zodResolver } from "@hookform/resolvers/zod";
import { Controller, useForm } from "react-hook-form";
import { isApiError } from "../api/client";
import { aliasApi } from "../api/endpoints";
import { applyServerErrors } from "../api/formErrors";
import { errorMessage } from "../api/problem";
import { useDestinations, useRefreshAliases } from "../hooks/useApiData";
import { useCurrentUser } from "../hooks/useAuth";
import { useNotify } from "../hooks/useNotify";
import type { AliasDto, UpdateAliasRequest } from "../models/api";
import { textFieldProps } from "../utils/fieldProps";
import { formatDateTime } from "../utils/format";
import { editAliasSchema, type EditAliasForm } from "../validations/Schemas";
import { MissingAtProviderChip, SourceChip } from "./AliasChips";
import { ConfirmDialog } from "./ConfirmDialog";
import { CopyAddressButton } from "./CopyAddressButton";
import { DestinationSelect } from "./DestinationSelect";
import { EmailAddress } from "./EmailAddress";
import { FormErrorAlert } from "./FormErrorAlert";
import { DialogForm, ResponsiveDialog } from "./ResponsiveDialog";

export interface AliasDetailDialogProps {
	/** The alias to edit; `null` closes the dialog. */
	alias: AliasDto | null;
	onClose: () => void;
}

export function AliasDetailDialog({ alias, onClose }: AliasDetailDialogProps) {
	const titleId = useId();
	// Keep the last alias rendered while the close transition runs.
	const [shown, setShown] = useState<AliasDto | null>(alias);
	if (alias && alias !== shown) {
		setShown(alias);
	}
	const current = alias ?? shown;

	return (
		<ResponsiveDialog open={!!alias} onClose={onClose} aria-labelledby={titleId} maxWidth="sm">
			{current ? (
				<AliasDetailBody key={current.id} alias={current} titleId={titleId} onClose={onClose} />
			) : undefined}
		</ResponsiveDialog>
	);
}

function AliasDetailBody({
	alias,
	titleId,
	onClose
}: {
	alias: AliasDto;
	titleId: string;
	onClose: () => void;
}) {
	const user = useCurrentUser();
	const notify = useNotify();
	const refreshAliases = useRefreshAliases();
	const destinations = useDestinations(alias.provider);
	const [formErrors, setFormErrors] = useState<string[]>([]);
	const [confirmOpen, setConfirmOpen] = useState(false);
	const [deleting, setDeleting] = useState(false);
	const [deleteError, setDeleteError] = useState<string | null>(null);

	const {
		control,
		handleSubmit,
		setError,
		reset,
		formState: { isSubmitting, isDirty, dirtyFields }
	} = useForm<EditAliasForm>({
		resolver: zodResolver(editAliasSchema),
		defaultValues: {
			label: alias.label ?? "",
			note: alias.note ?? "",
			forwardTo: alias.forwardTo,
			isEnabled: alias.isEnabled
		}
	});

	const onSubmit = handleSubmit(async (values) => {
		setFormErrors([]);
		const request: UpdateAliasRequest = {};
		if (dirtyFields.label) {
			request.label = values.label.trim();
		}
		if (dirtyFields.note) {
			request.note = values.note.trim();
		}
		if (dirtyFields.forwardTo) {
			request.forwardTo = values.forwardTo;
		}
		if (dirtyFields.isEnabled) {
			request.isEnabled = values.isEnabled;
		}
		try {
			const updated = await aliasApi.update(alias.id, request);
			reset({
				label: updated.label ?? "",
				note: updated.note ?? "",
				forwardTo: updated.forwardTo,
				isEnabled: updated.isEnabled
			});
			await refreshAliases();
			notify(`Saved ${updated.address}.`);
			onClose();
		} catch (error) {
			if (isApiError(error, 403)) {
				setError(
					"forwardTo",
					{ type: "server", message: "You can't forward to that address." },
					{ shouldFocus: true }
				);
			} else if (isApiError(error, 404)) {
				setFormErrors(["This alias no longer exists. Close this dialog to refresh the list."]);
				void refreshAliases();
			} else if (isApiError(error, 502)) {
				const p = error.problem;
				setFormErrors([`Provider error: ${p?.detail || p?.title || "the change was rejected."}`]);
			} else {
				setFormErrors(
					applyServerErrors(error, ["label", "note", "forwardTo", "isEnabled"] as const, setError)
				);
			}
		}
	});

	const confirmDelete = async () => {
		setDeleting(true);
		setDeleteError(null);
		try {
			await aliasApi.remove(alias.id);
			await refreshAliases();
			notify(`Deleted ${alias.address}.`);
			setConfirmOpen(false);
			onClose();
		} catch (error) {
			if (isApiError(error, 404)) {
				// Already gone: that's the outcome the user wanted.
				await refreshAliases();
				setConfirmOpen(false);
				onClose();
				return;
			}
			setDeleteError(
				isApiError(error, 502)
					? `Provider error: ${error.problem?.detail || error.problem?.title || "delete was rejected."}`
					: errorMessage(error)
			);
		} finally {
			setDeleting(false);
		}
	};

	return (
		<>
			{/* Copy sits beside the heading, not inside it, so the heading and the dialog's
			    accessible name are just the address. */}
			{/* DialogTitle defaults to `flex: 0 0 auto`; it must shrink or a long address pushes
			    the Copy button out of the dialog. */}
			<Stack direction="row" sx={{ alignItems: "center", pr: 2 }}>
				<DialogTitle
					id={titleId}
					sx={{ overflowWrap: "anywhere", pr: 0.5, minWidth: 0, flex: "1 1 auto" }}
				>
					<EmailAddress address={alias.address} />
				</DialogTitle>
				<CopyAddressButton address={alias.address} />
			</Stack>
			<DialogForm onSubmit={onSubmit} noValidate>
				<DialogContent dividers>
					<Stack spacing={2.5}>
						{alias.isMissingAtProvider ? (
							<Alert severity="warning" icon={false}>
								<Stack spacing={1}>
									<MissingAtProviderChip />
									<span>
										The forwarding rule for this address was not found at {alias.provider} during
										the last sync, so mail to it may not be delivered.
									</span>
								</Stack>
							</Alert>
						) : undefined}
						<FormErrorAlert messages={formErrors} />
						<Controller
							name="isEnabled"
							control={control}
							render={({ field }) => (
								<FormControlLabel
									control={
										<Switch
											checked={field.value}
											onChange={(_e, checked) => field.onChange(checked)}
											onBlur={field.onBlur}
											inputRef={field.ref}
											name={field.name}
										/>
									}
									label="Forwarding enabled"
								/>
							)}
						/>
						<Controller
							name="forwardTo"
							control={control}
							render={({ field, fieldState }) => (
								<DestinationSelect
									name={field.name}
									value={field.value}
									onChange={field.onChange}
									onBlur={field.onBlur}
									inputRef={field.ref}
									destinations={destinations.data}
									loading={destinations.isLoading}
									loadError={!!destinations.error}
									error={fieldState.error?.message}
									currentValue={alias.forwardTo}
								/>
							)}
						/>
						<Controller
							name="label"
							control={control}
							render={({ field, fieldState }) => (
								<TextField {...textFieldProps(field, fieldState)} label="Label" fullWidth />
							)}
						/>
						<Controller
							name="note"
							control={control}
							render={({ field, fieldState }) => (
								<TextField
									{...textFieldProps(
										field,
										fieldState,
										"Only stored here, never sent to the provider."
									)}
									label="Note"
									fullWidth
									multiline
									minRows={2}
								/>
							)}
						/>
						<Box
							component="dl"
							sx={{
								display: "grid",
								gridTemplateColumns: "max-content 1fr",
								columnGap: 2,
								rowGap: 0.5,
								m: 0,
								"& dt": { color: "text.secondary" },
								"& dd": { m: 0, overflowWrap: "anywhere" }
							}}
						>
							<Typography component="dt" variant="body2">
								Provider
							</Typography>
							<Typography component="dd" variant="body2">
								{alias.provider}
							</Typography>
							<Typography component="dt" variant="body2">
								Source
							</Typography>
							<Typography component="dd" variant="body2">
								<SourceChip source={alias.source} />
							</Typography>
							{user.isAdmin ? (
								<>
									<Typography component="dt" variant="body2">
										Owner
									</Typography>
									<Typography component="dd" variant="body2">
										{alias.ownerEmail}
									</Typography>
								</>
							) : undefined}
							<Typography component="dt" variant="body2">
								Created
							</Typography>
							<Typography component="dd" variant="body2">
								{formatDateTime(alias.createdUtc)}
							</Typography>
							<Typography component="dt" variant="body2">
								Updated
							</Typography>
							<Typography component="dd" variant="body2">
								{formatDateTime(alias.updatedUtc)}
							</Typography>
							<Typography component="dt" variant="body2">
								Last synced
							</Typography>
							<Typography component="dd" variant="body2">
								{formatDateTime(alias.lastSyncedUtc)}
							</Typography>
						</Box>
					</Stack>
				</DialogContent>
				<DialogActions sx={{ justifyContent: "space-between", flexWrap: "wrap", gap: 1 }}>
					<Button
						color="error"
						startIcon={<DeleteOutlineIcon />}
						onClick={() => {
							setDeleteError(null);
							setConfirmOpen(true);
						}}
						disabled={isSubmitting}
					>
						Delete
					</Button>
					<Stack direction="row" spacing={1}>
						<Button onClick={onClose} disabled={isSubmitting}>
							Cancel
						</Button>
						<Button type="submit" variant="contained" disabled={isSubmitting || !isDirty}>
							{isSubmitting ? "Saving…" : "Save"}
						</Button>
					</Stack>
				</DialogActions>
			</DialogForm>
			<ConfirmDialog
				open={confirmOpen}
				title={
					<>
						Delete <EmailAddress address={alias.address} />?
					</>
				}
				confirmLabel="Delete"
				destructive
				busy={deleting}
				error={deleteError}
				onCancel={() => setConfirmOpen(false)}
				onConfirm={() => void confirmDelete()}
			>
				This removes the forwarding rule at {alias.provider}. Mail sent to this address will no
				longer reach you. This can&apos;t be undone.
			</ConfirmDialog>
		</>
	);
}
