import { useId, useState } from "react";
import Button from "@mui/material/Button";
import DialogActions from "@mui/material/DialogActions";
import DialogContent from "@mui/material/DialogContent";
import DialogTitle from "@mui/material/DialogTitle";
import FormControlLabel from "@mui/material/FormControlLabel";
import FormHelperText from "@mui/material/FormHelperText";
import Stack from "@mui/material/Stack";
import Switch from "@mui/material/Switch";
import TextField from "@mui/material/TextField";
import { zodResolver } from "@hookform/resolvers/zod";
import { Controller, useForm } from "react-hook-form";
import { isApiError } from "../api/client";
import { userApi } from "../api/endpoints";
import { applyServerErrors } from "../api/formErrors";
import { useRefreshUsers, useUpdateCurrentUser, useUserDestinations } from "../hooks/useApiData";
import { useNotify } from "../hooks/useNotify";
import type { UpdateUserRequest, UserDto } from "../models/api";
import { emailHtmlInput, textFieldProps } from "../utils/fieldProps";
import {
	createUserSchema,
	editUserSchema,
	MIN_PASSWORD_LENGTH,
	type CreateUserForm,
	type EditUserForm
} from "../validations/Schemas";
import { DestinationSelect } from "./DestinationSelect";
import { FormErrorAlert } from "./FormErrorAlert";
import { EmailAddress } from "./EmailAddress";
import { PasswordField } from "./PasswordField";
import { DialogForm, ResponsiveDialog } from "./ResponsiveDialog";

export type UserFormDialogMode = { kind: "create" } | { kind: "edit"; user: UserDto };

export interface UserFormDialogProps {
	/** `null` = closed. */
	mode: UserFormDialogMode | null;
	onClose: () => void;
}

export function UserFormDialog({ mode, onClose }: UserFormDialogProps) {
	const titleId = useId();
	// Keep the last mode rendered while the close transition runs.
	const [shown, setShown] = useState<UserFormDialogMode | null>(mode);
	if (mode && mode !== shown) {
		setShown(mode);
	}
	const current = mode ?? shown;

	return (
		<ResponsiveDialog open={!!mode} onClose={onClose} aria-labelledby={titleId} maxWidth="xs">
			<DialogTitle id={titleId} sx={{ overflowWrap: "anywhere" }}>
				{current?.kind === "edit" ? (
					<>
						Edit <EmailAddress address={current.user.email} />
					</>
				) : (
					"Add user"
				)}
			</DialogTitle>
			{current?.kind === "create" ? <CreateUserBody onClose={onClose} /> : undefined}
			{current?.kind === "edit" ? (
				<EditUserBody key={current.user.id} user={current.user} onClose={onClose} />
			) : undefined}
		</ResponsiveDialog>
	);
}

function Actions({
	onClose,
	busy,
	submitLabel
}: {
	onClose: () => void;
	busy: boolean;
	submitLabel: string;
}) {
	return (
		<DialogActions>
			<Button onClick={onClose} disabled={busy}>
				Cancel
			</Button>
			<Button type="submit" variant="contained" disabled={busy}>
				{busy ? "Saving…" : submitLabel}
			</Button>
		</DialogActions>
	);
}

function AdminSwitch({
	checked,
	onChange,
	hint
}: {
	checked: boolean;
	onChange: (value: boolean) => void;
	hint: string;
}) {
	const hintId = useId();
	return (
		<div>
			<FormControlLabel
				control={
					<Switch
						checked={checked}
						onChange={(_e, value) => onChange(value)}
						slotProps={{ input: { "aria-describedby": hintId } }}
					/>
				}
				label="Administrator"
			/>
			<FormHelperText id={hintId} sx={{ mt: 0 }}>
				{hint}
			</FormHelperText>
		</div>
	);
}

const adminHint = "Admins can manage users, run sync and see every alias.";

function CreateUserBody({ onClose }: { onClose: () => void }) {
	const notify = useNotify();
	const refreshUsers = useRefreshUsers();
	const [formErrors, setFormErrors] = useState<string[]>([]);
	const {
		control,
		handleSubmit,
		setError,
		formState: { isSubmitting }
	} = useForm<CreateUserForm>({
		resolver: zodResolver(createUserSchema),
		defaultValues: { email: "", displayName: "", password: "", isAdmin: false }
	});

	const onSubmit = handleSubmit(async (values) => {
		setFormErrors([]);
		try {
			const created = await userApi.create({
				email: values.email,
				displayName: values.displayName.trim() || undefined,
				password: values.password,
				isAdmin: values.isAdmin
			});
			await refreshUsers();
			notify(`Added ${created.email}.`);
			onClose();
		} catch (error) {
			if (isApiError(error, 409)) {
				setError(
					"email",
					{
						type: "server",
						message: error.problem?.detail || "A user with that email already exists."
					},
					{ shouldFocus: true }
				);
				return;
			}
			setFormErrors(
				applyServerErrors(error, ["email", "displayName", "password", "isAdmin"] as const, setError)
			);
		}
	});

	return (
		<DialogForm onSubmit={onSubmit} noValidate>
			<DialogContent dividers>
				<Stack spacing={2.5}>
					<FormErrorAlert messages={formErrors} />
					<Controller
						name="email"
						control={control}
						render={({ field, fieldState }) => (
							<TextField
								{...textFieldProps(
									field,
									fieldState,
									"They sign in with this. Non-admins can only forward to it or its plus addresses."
								)}
								label="Email"
								type="email"
								autoComplete="off"
								required
								fullWidth
								autoFocus
								slotProps={{ htmlInput: emailHtmlInput }}
							/>
						)}
					/>
					<Controller
						name="displayName"
						control={control}
						render={({ field, fieldState }) => (
							<TextField {...textFieldProps(field, fieldState)} label="Display name" fullWidth />
						)}
					/>
					<Controller
						name="password"
						control={control}
						render={({ field, fieldState }) => (
							<PasswordField
								{...textFieldProps(
									field,
									fieldState,
									`At least ${MIN_PASSWORD_LENGTH} characters.`
								)}
								label="Password"
								autoComplete="new-password"
								required
								fullWidth
							/>
						)}
					/>
					<Controller
						name="isAdmin"
						control={control}
						render={({ field }) => (
							<AdminSwitch checked={field.value} onChange={field.onChange} hint={adminHint} />
						)}
					/>
				</Stack>
			</DialogContent>
			<Actions onClose={onClose} busy={isSubmitting} submitLabel="Add user" />
		</DialogForm>
	);
}

function EditUserBody({ user, onClose }: { user: UserDto; onClose: () => void }) {
	const notify = useNotify();
	const refreshUsers = useRefreshUsers();
	const updateCurrentUser = useUpdateCurrentUser();
	const destinations = useUserDestinations(user.id);
	const [formErrors, setFormErrors] = useState<string[]>([]);
	const {
		control,
		handleSubmit,
		setError,
		formState: { isSubmitting, dirtyFields }
	} = useForm<EditUserForm>({
		resolver: zodResolver(editUserSchema),
		defaultValues: {
			displayName: user.displayName ?? "",
			isAdmin: user.isAdmin,
			defaultForwardTo: user.defaultForwardTo ?? "",
			password: ""
		}
	});

	const onSubmit = handleSubmit(async (values) => {
		setFormErrors([]);
		const request: UpdateUserRequest = {};
		if (dirtyFields.displayName) {
			request.displayName = values.displayName.trim();
		}
		if (dirtyFields.isAdmin) {
			request.isAdmin = values.isAdmin;
		}
		if (dirtyFields.defaultForwardTo) {
			request.defaultForwardTo = values.defaultForwardTo;
		}
		if (values.password) {
			request.password = values.password;
		}
		if (Object.keys(request).length === 0) {
			onClose();
			return;
		}
		try {
			const updated = await userApi.update(user.id, request);
			await updateCurrentUser(updated);
			await refreshUsers();
			notify(`Saved ${updated.email}.`);
			onClose();
		} catch (error) {
			if (isApiError(error, 409)) {
				setFormErrors([
					error.problem?.detail || "You can't remove admin rights from the last administrator."
				]);
				return;
			}
			if (isApiError(error, 404)) {
				setFormErrors(["This user no longer exists."]);
				void refreshUsers();
				return;
			}
			setFormErrors(
				applyServerErrors(
					error,
					["displayName", "isAdmin", "defaultForwardTo", "password"] as const,
					setError
				)
			);
		}
	});

	return (
		<DialogForm onSubmit={onSubmit} noValidate>
			<DialogContent dividers>
				<Stack spacing={2.5}>
					<FormErrorAlert messages={formErrors} />
					<Controller
						name="displayName"
						control={control}
						render={({ field, fieldState }) => (
							<TextField
								{...textFieldProps(field, fieldState)}
								label="Display name"
								fullWidth
								autoFocus
							/>
						)}
					/>
					<Controller
						name="isAdmin"
						control={control}
						render={({ field }) => (
							<AdminSwitch checked={field.value} onChange={field.onChange} hint={adminHint} />
						)}
					/>
					<Controller
						name="defaultForwardTo"
						control={control}
						render={({ field, fieldState }) => (
							<DestinationSelect
								name={field.name}
								value={field.value}
								onChange={field.onChange}
								onBlur={field.onBlur}
								inputRef={field.ref}
								label="Default forward to"
								emptyLabel="None"
								helperText="Preselected when creating an address for this user."
								destinations={destinations.data}
								loading={destinations.isLoading}
								loadError={!!destinations.error}
								error={fieldState.error?.message}
								currentValue={user.defaultForwardTo ?? undefined}
							/>
						)}
					/>
					<Controller
						name="password"
						control={control}
						render={({ field, fieldState }) => (
							<PasswordField
								{...textFieldProps(
									field,
									fieldState,
									`Leave blank to keep the current password. At least ${MIN_PASSWORD_LENGTH} characters.`
								)}
								label="New password"
								autoComplete="new-password"
								fullWidth
							/>
						)}
					/>
				</Stack>
			</DialogContent>
			<Actions onClose={onClose} busy={isSubmitting} submitLabel="Save" />
		</DialogForm>
	);
}
