import { z } from "zod";

// The production CSP has no 'unsafe-eval'. Zod's JIT (and its `new Function` probe, which the
// browser reports as a CSP violation even though zod catches it) must stay off.
z.config({ jitless: true });

/** Server rule (overview.md): `[a-z0-9._-]`, 3–64 chars; also no leading/trailing/double dot. */
export const LOCAL_PART_PATTERN = /^[a-z0-9._-]+$/;
export const MIN_PASSWORD_LENGTH = 12;

/** Returns an error message, or null when valid. An empty string is valid (server generates). */
export function localPartError(value: string): string | null {
	if (value === "") {
		return null;
	}
	if (value.length < 3 || value.length > 64) {
		return "Must be between 3 and 64 characters.";
	}
	if (!LOCAL_PART_PATTERN.test(value)) {
		return "Use only lower-case letters, numbers, dots (.), hyphens (-) and underscores (_).";
	}
	if (value.startsWith(".") || value.endsWith(".")) {
		return "Can't start or end with a dot.";
	}
	if (value.includes("..")) {
		return "Can't contain two dots in a row.";
	}
	return null;
}

export const localPartSchema = z.string().superRefine((value, ctx) => {
	const message = localPartError(value);
	if (message) {
		ctx.addIssue({ code: "custom", message });
	}
});

export const createAliasSchema = z.object({
	target: z.string().min(1, "Choose a domain."),
	localPart: localPartSchema,
	forwardTo: z.string().min(1, "Choose where mail should be forwarded."),
	label: z.string(),
	note: z.string(),
	ownerId: z.string()
});
export type CreateAliasForm = z.infer<typeof createAliasSchema>;

export const editAliasSchema = z.object({
	label: z.string(),
	note: z.string(),
	forwardTo: z.string().min(1, "Choose where mail should be forwarded."),
	isEnabled: z.boolean()
});
export type EditAliasForm = z.infer<typeof editAliasSchema>;

const newPassword = z
	.string()
	.min(MIN_PASSWORD_LENGTH, `Use at least ${MIN_PASSWORD_LENGTH} characters.`);

export const loginSchema = z.object({
	email: z.string().trim().min(1, "Enter your email.").pipe(z.email("Enter a valid email.")),
	password: z.string().min(1, "Enter your password.")
});
export type LoginForm = z.infer<typeof loginSchema>;

export const changePasswordSchema = z
	.object({
		currentPassword: z.string().min(1, "Enter your current password."),
		newPassword,
		confirmPassword: z.string()
	})
	.refine((v) => v.newPassword === v.confirmPassword, {
		path: ["confirmPassword"],
		message: "Passwords don't match."
	});
export type ChangePasswordForm = z.infer<typeof changePasswordSchema>;

export const createUserSchema = z.object({
	email: z.string().trim().min(1, "Enter an email.").pipe(z.email("Enter a valid email.")),
	displayName: z.string(),
	password: newPassword,
	isAdmin: z.boolean()
});
export type CreateUserForm = z.infer<typeof createUserSchema>;

export const editUserSchema = z.object({
	displayName: z.string(),
	isAdmin: z.boolean(),
	/** Empty = no default. */
	defaultForwardTo: z.string(),
	/** Empty = leave the password unchanged. */
	password: z
		.string()
		.refine(
			(v) => v === "" || v.length >= MIN_PASSWORD_LENGTH,
			`Use at least ${MIN_PASSWORD_LENGTH} characters, or leave blank to keep the current password.`
		)
});
export type EditUserForm = z.infer<typeof editUserSchema>;
