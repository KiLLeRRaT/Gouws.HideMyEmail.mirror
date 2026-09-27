import { useState } from "react";
import Alert from "@mui/material/Alert";
import Box from "@mui/material/Box";
import Button from "@mui/material/Button";
import Paper from "@mui/material/Paper";
import Stack from "@mui/material/Stack";
import TextField from "@mui/material/TextField";
import Typography from "@mui/material/Typography";
import AlternateEmailIcon from "@mui/icons-material/AlternateEmail";
import { zodResolver } from "@hookform/resolvers/zod";
import { Controller, useForm } from "react-hook-form";
import { Navigate, useLocation } from "react-router-dom";
import { isApiError } from "../api/client";
import { errorMessage } from "../api/problem";
import { PasswordField } from "../components/PasswordField";
import { useAuth } from "../hooks/useAuth";
import type { LoginLocationState } from "../Routes";
import { emailHtmlInput, textFieldProps } from "../utils/fieldProps";
import { safeGutters, safeInset } from "../utils/safeArea";
import { loginSchema, type LoginForm } from "../validations/Schemas";

function loginErrorMessage(error: unknown): string {
	if (isApiError(error, 401)) {
		// Deliberately generic: don't reveal whether the email exists or the account is locked.
		return "Incorrect email or password. After several failed attempts the account is locked for 15 minutes.";
	}
	if (isApiError(error, 429)) {
		return "Too many sign-in attempts. Wait a minute and try again.";
	}
	return errorMessage(error, "Couldn't sign in. Try again.");
}

export function LoginPage() {
	const { state, login } = useAuth();
	const location = useLocation();
	const from = (location.state as LoginLocationState | null)?.from;
	const [submitError, setSubmitError] = useState<string | null>(null);
	const {
		control,
		handleSubmit,
		formState: { isSubmitting }
	} = useForm<LoginForm>({
		resolver: zodResolver(loginSchema),
		defaultValues: { email: "", password: "" }
	});

	if (state.status === "authenticated") {
		const target = from && from !== "/login" ? from : "/";
		return <Navigate to={target} replace />;
	}

	const onSubmit = handleSubmit(async (values) => {
		setSubmitError(null);
		try {
			await login(values);
		} catch (error) {
			setSubmitError(loginErrorMessage(error));
		}
	});

	return (
		<Box
			component="main"
			sx={{
				minHeight: "100dvh",
				display: "grid",
				placeItems: "center",
				bgcolor: "background.default",
				...safeGutters(16),
				paddingTop: safeInset("top", 16),
				paddingBottom: safeInset("bottom", 16)
			}}
		>
			<Paper variant="outlined" sx={{ width: "100%", maxWidth: 400, p: { xs: 3, sm: 4 } }}>
				<Stack component="form" spacing={2.5} onSubmit={onSubmit} noValidate>
					<Stack spacing={1} sx={{ alignItems: "center", textAlign: "center" }}>
						<AlternateEmailIcon color="primary" sx={{ fontSize: 44 }} aria-hidden />
						<Typography variant="h5" component="h1" sx={{ fontWeight: 700 }}>
							Hide My Email
						</Typography>
						<Typography color="text.secondary">Sign in to manage your aliases.</Typography>
					</Stack>
					{submitError ? (
						<Alert severity="error" role="alert">
							{submitError}
						</Alert>
					) : undefined}
					<Controller
						name="email"
						control={control}
						render={({ field, fieldState }) => (
							<TextField
								{...textFieldProps(field, fieldState)}
								label="Email"
								type="email"
								autoComplete="username"
								required
								fullWidth
								autoFocus
								slotProps={{ htmlInput: emailHtmlInput }}
							/>
						)}
					/>
					<Controller
						name="password"
						control={control}
						render={({ field, fieldState }) => (
							<PasswordField
								{...textFieldProps(field, fieldState)}
								label="Password"
								autoComplete="current-password"
								required
								fullWidth
							/>
						)}
					/>
					<Button type="submit" variant="contained" size="large" disabled={isSubmitting} fullWidth>
						{isSubmitting ? "Signing in…" : "Sign in"}
					</Button>
				</Stack>
			</Paper>
		</Box>
	);
}
