import { useEffect, useId, useState } from "react";
import Alert from "@mui/material/Alert";
import Button from "@mui/material/Button";
import CircularProgress from "@mui/material/CircularProgress";
import DialogActions from "@mui/material/DialogActions";
import DialogContent from "@mui/material/DialogContent";
import DialogTitle from "@mui/material/DialogTitle";
import IconButton from "@mui/material/IconButton";
import InputAdornment from "@mui/material/InputAdornment";
import ListItemText from "@mui/material/ListItemText";
import MenuItem from "@mui/material/MenuItem";
import Stack from "@mui/material/Stack";
import TextField from "@mui/material/TextField";
import Typography from "@mui/material/Typography";
import RefreshIcon from "@mui/icons-material/Refresh";
import { zodResolver } from "@hookform/resolvers/zod";
import { Controller, useForm, useWatch } from "react-hook-form";
import { isApiError } from "../api/client";
import { aliasApi } from "../api/endpoints";
import { applyServerErrors } from "../api/formErrors";
import { errorMessage } from "../api/problem";
import {
	useDestinations,
	useProviders,
	useRefreshAliases,
	useSuggestion,
	useUsers
} from "../hooks/useApiData";
import { useCurrentUser } from "../hooks/useAuth";
import { useNotify } from "../hooks/useNotify";
import type { AliasDto, CreateAliasRequest, ProviderDto } from "../models/api";
import { copyText } from "../utils/clipboard";
import { selectFieldProps, textFieldProps } from "../utils/fieldProps";
import { preselectForwardTo } from "../utils/forwardTo";
import { createAliasSchema, type CreateAliasForm } from "../validations/Schemas";
import { DestinationSelect } from "./DestinationSelect";
import { FormErrorAlert } from "./FormErrorAlert";
import { DialogForm, ResponsiveDialog } from "./ResponsiveDialog";

export interface CreateAliasDialogProps {
	open: boolean;
	onClose: () => void;
	onCreated?: (alias: AliasDto) => void;
}

interface Target {
	provider: string;
	domain: string;
}

const encodeTarget = (t: Target) => `${t.provider}|${t.domain}`;
function decodeTarget(value: string): Target | null {
	const index = value.indexOf("|");
	return index > 0 ? { provider: value.slice(0, index), domain: value.slice(index + 1) } : null;
}
function flattenTargets(providers: ProviderDto[]): Target[] {
	return providers.flatMap((p) => p.domains.map((d) => ({ provider: p.key, domain: d.domain })));
}

export function CreateAliasDialog({ open, onClose, onCreated }: CreateAliasDialogProps) {
	const titleId = useId();
	// Each open is a new session: the body remounts, so the form, the "edited" flag and the
	// suggestion all start fresh. Counted here rather than relying on MUI unmounting closed
	// content, which it doesn't do if the dialog reopens during its exit transition.
	const [opens, setOpens] = useState({ open, count: 0 });
	if (opens.open !== open) {
		setOpens({ open, count: open ? opens.count + 1 : opens.count });
	}
	return (
		<ResponsiveDialog open={open} onClose={onClose} aria-labelledby={titleId} maxWidth="sm">
			<DialogTitle id={titleId}>Create new address</DialogTitle>
			<CreateAliasBody key={opens.count} onClose={onClose} onCreated={onCreated} />
		</ResponsiveDialog>
	);
}

function CreateAliasBody({ onClose, onCreated }: Omit<CreateAliasDialogProps, "open">) {
	const providers = useProviders();

	if (providers.error) {
		return (
			<>
				<DialogContent>
					<Alert severity="error" role="alert">
						Couldn&apos;t load domains: {errorMessage(providers.error)}
					</Alert>
				</DialogContent>
				<DialogActions>
					<Button onClick={onClose}>Close</Button>
					<Button onClick={() => void providers.mutate()}>Retry</Button>
				</DialogActions>
			</>
		);
	}
	if (!providers.data) {
		return (
			<DialogContent sx={{ display: "grid", placeItems: "center", minHeight: 160 }}>
				<CircularProgress aria-label="Loading domains" />
			</DialogContent>
		);
	}
	const targets = flattenTargets(providers.data);
	if (targets.length === 0) {
		return (
			<>
				<DialogContent>
					<Alert severity="info">
						No domains are available. Enable an email-routing provider in the server configuration
						first.
					</Alert>
				</DialogContent>
				<DialogActions>
					<Button onClick={onClose}>Close</Button>
				</DialogActions>
			</>
		);
	}
	return <CreateAliasFormBody targets={targets} onClose={onClose} onCreated={onCreated} />;
}

function CreateAliasFormBody({
	targets,
	onClose,
	onCreated
}: {
	targets: Target[];
	onClose: () => void;
	onCreated?: (alias: AliasDto) => void;
}) {
	const user = useCurrentUser();
	const notify = useNotify();
	const refreshAliases = useRefreshAliases();
	const [formErrors, setFormErrors] = useState<string[]>([]);
	// Once the user types their own local part, stop overwriting it with suggestions.
	const [localPartEdited, setLocalPartEdited] = useState(false);
	// The "Forward to" chosen by hand, if any. It wins over the owner's default while it's valid.
	const [pickedForwardTo, setPickedForwardTo] = useState<string | null>(null);
	const multipleProviders = new Set(targets.map((t) => t.provider)).size > 1;

	const {
		control,
		handleSubmit,
		setValue,
		setError,
		formState: { isSubmitting }
	} = useForm<CreateAliasForm>({
		resolver: zodResolver(createAliasSchema),
		defaultValues: {
			target: encodeTarget(targets[0] as Target),
			localPart: "",
			forwardTo: "",
			label: "",
			note: "",
			ownerId: user.id
		}
	});

	const target = decodeTarget(useWatch({ control, name: "target" }));
	const forwardTo = useWatch({ control, name: "forwardTo" });
	const ownerId = useWatch({ control, name: "ownerId" });
	const suggestion = useSuggestion(target?.domain ?? null);
	const destinations = useDestinations(target?.provider ?? null);
	const users = useUsers(user.isAdmin);
	// `user` covers non-admins, and an admin's own default before (or without) the users list.
	const owner =
		users.data?.find((u) => u.id === ownerId) ?? (ownerId === user.id ? user : undefined);

	const suggestedLocalPart = suggestion.data?.localPart;
	useEffect(() => {
		if (!localPartEdited && suggestedLocalPart) {
			setValue("localPart", suggestedLocalPart, { shouldValidate: true });
		}
	}, [suggestedLocalPart, localPartEdited, setValue]);

	// Keep forwardTo on the manual pick while this provider still offers it, else on the owner's
	// default. Recomputed, not set once, so late data, a new owner or a new provider all land here.
	const list = destinations.data;
	const pickIsValid = !!list?.some((d) => d.verified && d.email === pickedForwardTo);
	const wantedForwardTo = pickIsValid ? pickedForwardTo : list && preselectForwardTo(list, owner);
	useEffect(() => {
		if (typeof wantedForwardTo === "string" && wantedForwardTo !== forwardTo) {
			// Validating clears an error left by the value being replaced.
			setValue("forwardTo", wantedForwardTo, { shouldValidate: wantedForwardTo !== "" });
		}
	}, [wantedForwardTo, forwardTo, setValue]);

	const regenerate = () => {
		setLocalPartEdited(false);
		void suggestion.mutate();
	};

	const onSubmit = handleSubmit(async (values, event) => {
		// The form, inside the dialog: the clipboard fallback's anchor (read before any await).
		const form = event?.target instanceof HTMLElement ? event.target : null;
		setFormErrors([]);
		const selected = decodeTarget(values.target);
		if (!selected) {
			setError("target", { message: "Choose a domain." });
			return;
		}
		const request: CreateAliasRequest = {
			provider: selected.provider,
			domain: selected.domain,
			localPart: values.localPart || undefined,
			forwardTo: values.forwardTo,
			label: values.label.trim() || undefined,
			note: values.note.trim() || undefined,
			ownerId: user.isAdmin && values.ownerId ? values.ownerId : undefined
		};
		try {
			const created = await aliasApi.create(request);
			// Copy first, while the click's user activation is still fresh. Anchored inside the dialog
			// so its focus trap doesn't steal the fallback's selection. A copy failure must never
			// surface as a create error below: the alias exists.
			const copied = await copyText(created.address, form).catch(() => false);
			await refreshAliases();
			notify(
				copied
					? `Created ${created.address} and copied it to the clipboard.`
					: `Created ${created.address}. Couldn't copy it to the clipboard.`
			);
			onCreated?.(created);
			onClose();
		} catch (error) {
			if (isApiError(error, 409)) {
				// A clash with an existing provider rule (not one of ours) carries a detail that says
				// so and suggests a Sync; the generic text would hide that. A local clash stays generic.
				const detail = error.problem?.detail;
				setError(
					"localPart",
					{
						type: "server",
						message:
							detail && /provider/i.test(detail)
								? detail
								: "That address already exists. Choose another or regenerate."
					},
					{ shouldFocus: true }
				);
			} else if (isApiError(error, 403)) {
				setError(
					"forwardTo",
					{ type: "server", message: "You can't forward to that address." },
					{ shouldFocus: true }
				);
			} else if (isApiError(error, 502)) {
				const p = error.problem;
				setFormErrors([
					`Provider error: ${p?.detail || p?.title || "the provider rejected the request."}`
				]);
			} else {
				setFormErrors(
					applyServerErrors(
						error,
						["localPart", "forwardTo", "label", "note", "ownerId"] as const,
						setError,
						{ domain: "target", provider: "target" }
					)
				);
			}
		}
	});

	const suggestionHint = suggestion.error
		? "Couldn't fetch a suggestion. Type your own, or leave blank to have one generated."
		: "Lower-case letters, numbers, dots, hyphens and underscores. Leave blank to have one generated.";

	return (
		<DialogForm onSubmit={onSubmit} noValidate>
			<DialogContent dividers>
				<Stack spacing={2.5}>
					<FormErrorAlert messages={formErrors} />
					<Controller
						name="target"
						control={control}
						render={({ field, fieldState }) => (
							<TextField
								{...textFieldProps(field, fieldState)}
								{...selectFieldProps(field.name)}
								select
								label="Domain"
								required
								fullWidth
							>
								{targets.map((t) => (
									<MenuItem key={encodeTarget(t)} value={encodeTarget(t)}>
										<ListItemText
											primary={`@${t.domain}`}
											secondary={multipleProviders ? t.provider : undefined}
										/>
									</MenuItem>
								))}
							</TextField>
						)}
					/>
					<Controller
						name="localPart"
						control={control}
						render={({ field, fieldState }) => (
							<TextField
								{...textFieldProps(field, fieldState, suggestionHint)}
								onChange={(event) => {
									setLocalPartEdited(true);
									field.onChange(event.target.value.toLowerCase().trim());
								}}
								label="Address"
								fullWidth
								autoComplete="off"
								slotProps={{
									// Email keyboard (has "." and "-"); no iOS auto-capitalise/correct.
									htmlInput: {
										spellCheck: false,
										autoCapitalize: "none",
										autoCorrect: "off",
										inputMode: "email"
									},
									input: {
										endAdornment: (
											<InputAdornment position="end">
												<Typography
													component="span"
													color="text.secondary"
													sx={{ mr: 0.5, whiteSpace: "nowrap" }}
												>
													@{target?.domain}
												</Typography>
												<IconButton
													aria-label="Suggest another address"
													onClick={regenerate}
													disabled={suggestion.isValidating}
													edge="end"
												>
													<RefreshIcon />
												</IconButton>
											</InputAdornment>
										)
									}
								}}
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
								onChange={(value) => {
									setPickedForwardTo(value);
									field.onChange(value);
								}}
								onBlur={field.onBlur}
								inputRef={field.ref}
								destinations={destinations.data}
								loading={destinations.isLoading}
								loadError={!!destinations.error}
								error={fieldState.error?.message}
							/>
						)}
					/>
					{user.isAdmin ? (
						<Controller
							name="ownerId"
							control={control}
							render={({ field, fieldState }) => (
								<TextField
									{...textFieldProps(
										field,
										fieldState,
										users.error ? "Couldn't load users; the alias will be yours." : undefined
									)}
									{...selectFieldProps(field.name)}
									select
									label="Owner"
									fullWidth
								>
									{(users.data ?? []).some((u) => u.id === user.id) ? undefined : (
										<MenuItem value={user.id}>{user.displayName || user.email} (you)</MenuItem>
									)}
									{(users.data ?? []).map((u) => (
										<MenuItem key={u.id} value={u.id}>
											{u.displayName ? `${u.displayName} (${u.email})` : u.email}
											{u.id === user.id ? " (you)" : ""}
										</MenuItem>
									))}
								</TextField>
							)}
						/>
					) : undefined}
					<Controller
						name="label"
						control={control}
						render={({ field, fieldState }) => (
							<TextField
								{...textFieldProps(
									field,
									fieldState,
									"Where you'll use it, e.g. “Newsletter sign-up”."
								)}
								label="Label"
								fullWidth
							/>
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
				</Stack>
			</DialogContent>
			<DialogActions>
				<Button onClick={onClose} disabled={isSubmitting}>
					Cancel
				</Button>
				<Button type="submit" variant="contained" disabled={isSubmitting}>
					{isSubmitting ? "Creating…" : "Create address"}
				</Button>
			</DialogActions>
		</DialogForm>
	);
}
