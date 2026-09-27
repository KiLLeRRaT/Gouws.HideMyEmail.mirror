import { useId, useState } from "react";
import Button from "@mui/material/Button";
import DialogActions from "@mui/material/DialogActions";
import DialogContent from "@mui/material/DialogContent";
import DialogTitle from "@mui/material/DialogTitle";
import Stack from "@mui/material/Stack";
import { zodResolver } from "@hookform/resolvers/zod";
import { Controller, useForm } from "react-hook-form";
import { authApi } from "../api/endpoints";
import { applyServerErrors } from "../api/formErrors";
import { useNotify } from "../hooks/useNotify";
import { textFieldProps } from "../utils/fieldProps";
import {
	changePasswordSchema,
	MIN_PASSWORD_LENGTH,
	type ChangePasswordForm
} from "../validations/Schemas";
import { FormErrorAlert } from "./FormErrorAlert";
import { PasswordField } from "./PasswordField";
import { DialogForm, ResponsiveDialog } from "./ResponsiveDialog";

export interface ChangePasswordDialogProps {
	open: boolean;
	onClose: () => void;
}

export function ChangePasswordDialog({ open, onClose }: ChangePasswordDialogProps) {
	const titleId = useId();
	return (
		<ResponsiveDialog open={open} onClose={onClose} aria-labelledby={titleId} maxWidth="xs">
			<DialogTitle id={titleId}>Change password</DialogTitle>
			<ChangePasswordFormBody onClose={onClose} />
		</ResponsiveDialog>
	);
}

function ChangePasswordFormBody({ onClose }: { onClose: () => void }) {
	const notify = useNotify();
	const [formErrors, setFormErrors] = useState<string[]>([]);
	const {
		control,
		handleSubmit,
		setError,
		formState: { isSubmitting }
	} = useForm<ChangePasswordForm>({
		resolver: zodResolver(changePasswordSchema),
		defaultValues: { currentPassword: "", newPassword: "", confirmPassword: "" }
	});

	const onSubmit = handleSubmit(async (values) => {
		setFormErrors([]);
		try {
			await authApi.changePassword({
				currentPassword: values.currentPassword,
				newPassword: values.newPassword
			});
			notify("Password changed.");
			onClose();
		} catch (error) {
			setFormErrors(
				applyServerErrors(error, ["currentPassword", "newPassword"] as const, setError)
			);
		}
	});

	return (
		<DialogForm onSubmit={onSubmit} noValidate>
			<DialogContent>
				<Stack spacing={2}>
					<FormErrorAlert messages={formErrors} />
					<Controller
						name="currentPassword"
						control={control}
						render={({ field, fieldState }) => (
							<PasswordField
								{...textFieldProps(field, fieldState)}
								label="Current password"
								autoComplete="current-password"
								required
								fullWidth
								autoFocus
							/>
						)}
					/>
					<Controller
						name="newPassword"
						control={control}
						render={({ field, fieldState }) => (
							<PasswordField
								{...textFieldProps(
									field,
									fieldState,
									`At least ${MIN_PASSWORD_LENGTH} characters.`
								)}
								label="New password"
								autoComplete="new-password"
								required
								fullWidth
							/>
						)}
					/>
					<Controller
						name="confirmPassword"
						control={control}
						render={({ field, fieldState }) => (
							<PasswordField
								{...textFieldProps(field, fieldState)}
								label="Confirm new password"
								autoComplete="new-password"
								required
								fullWidth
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
					{isSubmitting ? "Saving…" : "Change password"}
				</Button>
			</DialogActions>
		</DialogForm>
	);
}
